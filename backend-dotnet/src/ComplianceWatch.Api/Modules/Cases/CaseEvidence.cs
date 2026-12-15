using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// Evidence: attached, scanned, hashed and streamed (CAS-05; D-11, D-101). A file is untrusted
/// from its first byte: header, extension and bytes must agree on one type of
/// EVIDENCE_ALLOWED_TYPES, the size is the bytes received, the SHA-256 is computed here, and
/// anything else or over EVIDENCE_MAX_BYTES is refused before storage. The key is the case and
/// a random part, never the name. A file starts pending; <see cref="EvidenceScan"/> decides,
/// and a download serves only clean bytes, with one audit row per download. A link is stored
/// and never fetched. Removal sets removed_at only. A name is content: never in a log, an audit
/// value or a storage key.
/// </summary>
public sealed class CaseEvidence(AppDb db, Caller caller, Auditor auditor, CaseCore core, CasesSettings settings, IObjectStorage storage)
{
    public const string SubjectType = "evidence";
    public const string Attached = "case.evidence_attached";
    private const string Ooxml = "application/vnd.openxmlformats-officedocument.";

    /// <summary>Each type the server can recognise: the extensions a name may carry and the test the bytes must pass. A type in the setting but not here is refused.</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Extensions, Func<byte[], bool> LooksLike)> Recognised =
        new Dictionary<string, (string[], Func<byte[], bool>)>
        {
            ["application/pdf"] = ([".pdf"], b => StartsWith(b, "%PDF-"u8)),
            [Ooxml + "wordprocessingml.document"] = ([".docx"], b => IsOoxml(b, "word/")),
            [Ooxml + "spreadsheetml.sheet"] = ([".xlsx"], b => IsOoxml(b, "xl/")),
            [Ooxml + "presentationml.presentation"] = ([".pptx"], b => IsOoxml(b, "ppt/")),
            ["image/png"] = ([".png"], b => StartsWith(b, [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A])),
            ["image/jpeg"] = ([".jpg", ".jpeg"], b => StartsWith(b, [0xFF, 0xD8, 0xFF])),
            ["text/plain"] = ([".txt"], IsText),
            ["text/csv"] = ([".csv"], IsText),
        };

    private static bool StartsWith(byte[] content, ReadOnlySpan<byte> prefix) => content.AsSpan().StartsWith(prefix);

    /// <summary>An Office Open XML package with its content types and a part in the folder. Only the zip's directory is read.</summary>
    private static bool IsOoxml(byte[] content, string folder)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            var names = zip.Entries.Select(e => e.FullName).ToList();
            return names.Contains("[Content_Types].xml") && names.Any(n => n.StartsWith(folder, StringComparison.Ordinal));
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
        {
            return false;
        }
    }

    /// <summary>UTF-8 text without a NUL and not starting as markup, so no page, SVG or XML passes as plain text.</summary>
    private static bool IsText(byte[] content)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(content).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
        return !text.Contains('\0', StringComparison.Ordinal) && !text.TrimStart().StartsWith('<');
    }

    /// <summary>The one allowed type the header, the extension and the bytes agree on, or null.</summary>
    public string? Identify(string fileName, string declared, byte[] content)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var type = declared.Split(';')[0].Trim().ToLowerInvariant();
        foreach (var (mime, (extensions, looksLike)) in Recognised)
            if (settings.EvidenceAllowedTypes.Contains(mime) && (type == mime || type is "" or "application/octet-stream")
                && extensions.Contains(extension) && looksLike(content))
                return mime;
        return null;
    }

    private ProblemException RefusedFile() => Problems.Invalid("file", "refused_file",
        "This file cannot be attached. Attach a PDF, Word, Excel, PowerPoint, PNG, JPEG, text or CSV file of at most "
        + (settings.EvidenceMaxBytes / (1024.0 * 1024.0)).ToString("0.##", CultureInfo.InvariantCulture) + " MB whose name ends in its type.");

    private static ProblemException Invalid(string detail) => new(422, "validation_error", detail);

    /// <summary>A closed or dismissed case's evidence stays as it was; while the case waits for sign-off it is locked, as its actions are.</summary>
    private static void RefuseWhenClosed(ChangeCase c)
    {
        if (c.Status is Category.Closed or Category.Dismissed)
            throw new ProblemException(409, "case_closed", "This case is closed, so its evidence cannot change.");
        if (c.Status == Category.Signoff)
            throw new ProblemException(409, "evidence_locked", "The evidence is locked while the case waits for sign-off. Send it back to change it.");
    }

    /// <summary>One page of the case's live evidence, newest first, each with its scan state.</summary>
    public async Task<CasesEvidencePage> List(Guid changeId, (int Limit, int Offset) page, CancellationToken ct)
    {
        var c = await core.Load(changeId, forUpdate: false, ct);
        var live = db.Evidences.Where(e => e.CaseId == c.Id && e.RemovedAt == null);
        var rows = await Project(live.OrderByDescending(e => e.UploadedAt).ThenBy(e => e.Id).Skip(page.Offset).Take(page.Limit)).ToListAsync(ct);
        return new CasesEvidencePage(rows, await live.CountAsync(ct));
    }

    /// <summary>A file, a link or a reference on the case. A file is checked, hashed and stored before this answers, and scanned after it commits.</summary>
    public async Task<CasesEvidenceCreated> Add(Guid changeId, string? kind, string? name, string? url, IFormFile? file, CancellationToken ct)
    {
        if (kind is not ("file" or "link" or "reference")) throw Problems.Invalid("kind", "enum", "Choose file, link or reference.");
        var shownName = Field.Text("name", name, 1, 500);
        var address = Field.Text("url", url, 0, 2000);
        var c = await core.Load(changeId, forUpdate: true, ct);
        RefuseWhenClosed(c);
        if (kind == "file" != (file is not null)) throw Invalid("Send the file part with a file, and only with a file.");
        if (kind == "link")
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var parsed) || parsed.Scheme != "https" || parsed.Host.Length == 0
                || address.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch) || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.Format))
                throw Invalid("A link must be a full https address.");
        }
        else if (address.Length > 0) throw Invalid("Only a link has an address.");
        if (await db.Evidences.CountAsync(e => e.CaseId == c.Id && e.RemovedAt == null, ct) >= settings.EvidenceMax)
            throw new ProblemException(409, "evidence_limit_reached",
                $"A case holds at most {settings.EvidenceMax} pieces of evidence. Remove one to add another.");
        var row = new Evidence
        {
            Id = Guid.CreateVersion7(), CaseId = c.Id, Kind = kind, Name = shownName, UploadedById = caller.RequireUserId(), UploadedAt = core.Now,
            StorageKey = "", Url = "", ContentHash = "", MimeType = "", ScanState = "pending",
        };
        if (file is null)
        {
            // Nothing to scan: a link's address is never fetched and a reference is a name.
            row.Url = address;
            (row.ScanState, row.ScannedAt) = ("clean", core.Now);
        }
        else await Store(row, file, ct);
        db.Evidences.Add(row);
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, object?> { ["evidenceId"] = row.Id.ToString(), ["caseId"] = c.Id.ToString(), ["kind"] = kind };
        if (file is not null)
        {
            after["contentHash"] = row.ContentHash;
            after["sizeBytes"] = row.SizeBytes;
            after["mimeType"] = row.MimeType;
        }
        await auditor.Record(new AuditEntry(Attached, SubjectType, row.Id, c.Change.Title,
            $"{caller.Label} attached a {kind} to a case as evidence.", After: after,
            Payload: new { evidenceId = row.Id, caseId = c.Id, kind }), ct);
        return new CasesEvidenceCreated(await Read(row.Id, ct));
    }

    /// <summary>
    /// Refuse the file, or measure it, identify it and write it to storage. The cap is checked
    /// before the bytes are read. The API holds no scanner: the worker scans the stored file on
    /// the attachment's outbox event, and the file stays pending until it has.
    /// </summary>
    private async Task Store(Evidence row, IFormFile file, CancellationToken ct)
    {
        if (file.Length == 0 || file.Length > settings.EvidenceMaxBytes) throw RefusedFile();
        var content = new byte[file.Length];
        await using (var stream = file.OpenReadStream()) await stream.ReadExactlyAsync(content, ct);
        var mime = Identify(file.FileName, file.ContentType ?? "", content) ?? throw RefusedFile();
        row.StorageKey = $"cases/{row.CaseId}/evidence/{Guid.NewGuid():N}";
        row.ContentHash = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(content));
        row.SizeBytes = content.Length;
        row.MimeType = mime;
        await storage.Put(row.StorageKey, new MemoryStream(content), mime, ct);
    }

    /// <summary>The bytes of a clean file, with one audit row per download. Never served as a type the allow-list does not know.</summary>
    public async Task<IResult> Download(Guid evidenceId, HttpResponse response, CancellationToken ct)
    {
        var row = await db.Evidences.Include(e => e.Case).ThenInclude(c => c.Change)
            .FirstOrDefaultAsync(e => e.Id == evidenceId && e.RemovedAt == null, ct) ?? throw Problems.NotFound();
        if (row.Kind != "file") throw Problems.NotFound();
        if (row.ScanState == "pending")
            throw new ProblemException(409, "scan_pending", "This file is still being checked for malware. Try again shortly.");
        if (row.ScanState != "clean")
            throw new ProblemException(422, "scan_failed", "This file did not pass the malware check and cannot be downloaded.");
        // Opened before the audit row, so a file that is not in storage is never audited as downloaded.
        var content = await storage.Get(row.StorageKey, ct);
        try
        {
            await db.InTransaction(() => auditor.Record(new AuditEntry("case.evidence_downloaded", SubjectType, row.Id, row.Case.Change.Title,
                $"{caller.Label} downloaded a file attached to a case as evidence.",
                After: new { evidenceId = row.Id.ToString(), caseId = row.CaseId.ToString(), contentHash = row.ContentHash }), ct), ct);
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }
        var mime = Recognised.ContainsKey(row.MimeType) ? row.MimeType : "application/octet-stream";
        response.Headers.CacheControl = "no-store";
        response.Headers.XContentTypeOptions = "nosniff";
        // Streamed, not copied: the response closes the stream when it has written it.
        return Results.File(content, mime, DownloadName(row.Name, mime));
    }

    /// <summary>
    /// The name a download is saved under: the evidence's name without control or
    /// direction-changing characters, ending in its checked type's extension, so a name typed
    /// as controls.ps1 never lands on a disk as something to run.
    /// </summary>
    public static string DownloadName(string name, string mime)
    {
        var visible = new string(name.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) is not (UnicodeCategory.Control or UnicodeCategory.Format)).ToArray()).Trim();
        if (visible.Length == 0) visible = "evidence";
        var extensions = Recognised.TryGetValue(mime, out var known) ? known.Extensions : [".bin"];
        return extensions.Contains(Path.GetExtension(visible).ToLowerInvariant()) ? visible : visible + extensions[0];
    }

    /// <summary>
    /// Remove a piece of evidence: removed_at is set, and the row and its hash stay. The case's
    /// row is locked first and the evidence read again under it, so a removal queues behind a
    /// sign-off request and a second removal finds nothing live.
    /// </summary>
    public async Task Remove(Guid evidenceId, CancellationToken ct)
    {
        var changeId = await db.Evidences.Where(e => e.Id == evidenceId && e.RemovedAt == null).Select(e => (Guid?)e.Case.ChangeId).FirstOrDefaultAsync(ct)
                       ?? throw Problems.NotFound();
        var c = await core.Load(changeId, forUpdate: true, ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM evidence WHERE id = {evidenceId} FOR UPDATE", ct);
        var row = await db.Evidences.AsTracking().FirstOrDefaultAsync(e => e.Id == evidenceId && e.RemovedAt == null, ct) ?? throw Problems.NotFound();
        RefuseWhenClosed(c);
        row.RemovedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("case.evidence_removed", SubjectType, row.Id, c.Change.Title,
            $"{caller.Label} removed a piece of evidence from a case.",
            After: new { evidenceId = row.Id.ToString(), caseId = row.CaseId.ToString(), removedAt = row.RemovedAt }), ct);
    }

    private async Task<CasesEvidence> Read(Guid id, CancellationToken ct) => await Project(db.Evidences.Where(e => e.Id == id)).SingleAsync(ct);

    private static IQueryable<CasesEvidence> Project(IQueryable<Evidence> query) => query.Select(e => new CasesEvidence(
        e.Id, e.Kind, e.Name,
        e.Kind == "link" ? e.Url : null,
        e.Kind == "file" ? e.SizeBytes : null,
        e.Kind == "file" ? e.MimeType : null,
        e.Kind == "file" ? e.ContentHash : null,
        e.ScanState, new NamedRef(e.UploadedBy.Id, e.UploadedBy.Name), e.UploadedAt));
}

/// <summary>
/// The malware scan of a file (CAS-05, D-101), on the outbox event its attachment wrote, so
/// it runs only once the attachment committed. Only the scanner's verdict decides: a scan
/// that fails (no answer, a late answer, an answer that is neither clean nor found) is tried
/// again EVIDENCE_SCAN_RETRIES times at once and then thrown, so the outbox delivers the
/// event again after its wait. The file stays pending meanwhile. On the outbox's last
/// delivery a failing scan ends the file as error. The first decision wins; a decided or
/// removed file is left alone. An infected file's bytes are deleted by <see cref="InfectedBytes"/>
/// once the verdict committed; its row and hash stay. Nothing logs a name or a byte.
/// </summary>
public sealed class EvidenceScan(AppDb db, Auditor auditor, IObjectStorage storage, IVirusScanner scanner, CasesSettings settings, Settings platform,
    TimeProvider clock) : IOutboxHandler
{
    public const string Scanned = "case.evidence_scanned";

    public IReadOnlyCollection<string> Topics { get; } = [CaseEvidence.Attached];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var id = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.SubjectId).SingleAsync(ct);
        var pending = await db.Evidences.Where(e => e.Id == id && e.Kind == "file" && e.ScanState == "pending")
            .Select(e => new { e.StorageKey }).FirstOrDefaultAsync(ct);
        if (pending is null) return;
        // The scan runs before the row is locked, so a removal never waits on the scanner.
        ScanResult? result = null;
        for (var attempt = 0; result is null; attempt++)
        {
            try
            {
                await using var content = await storage.Get(pending.StorageKey, ct);
                result = await scanner.Scan(content, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested && attempt < settings.EvidenceScanRetries)
            {
                // Tried again at once.
            }
            catch (Exception) when (!ct.IsCancellationRequested && evt.Attempts + 1 >= platform.OutboxMaxAttempts)
            {
                break; // the outbox does not deliver this event again: the file ends as error
            }
        }
        var state = result is null ? "error" : result.Verdict == ScanVerdict.Clean ? "clean" : "infected";
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM evidence WHERE id = {id} FOR UPDATE", ct);
        var row = await db.Evidences.AsTracking().Include(e => e.Case).ThenInclude(c => c.Change)
            .FirstOrDefaultAsync(e => e.Id == id && e.ScanState == "pending", ct);
        if (row is null) return;
        (row.ScanState, row.ScannedAt) = (state, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(Scanned, CaseEvidence.SubjectType, row.Id, row.Case.Change.Title,
            $"The malware scan of a file attached to a case answered {state}.",
            After: new { evidenceId = row.Id.ToString(), scanState = state, signature = result?.Signature },
            Payload: new { evidenceId = row.Id, scanState = state }, Actor: Actor.System("malware scan")), ct);
    }
}

/// <summary>Deletes an infected file's bytes once its verdict committed, so a rolled-back verdict never leaves a pending row without its bytes.</summary>
public sealed class InfectedBytes(AppDb db, IObjectStorage storage) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [EvidenceScan.Scanned];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var id = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.SubjectId).SingleAsync(ct);
        var key = await db.Evidences.Where(e => e.Id == id && e.ScanState == "infected").Select(e => e.StorageKey).FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(key)) return;
        try
        {
            await storage.Delete(key, ct);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException
                                      or Google.GoogleApiException { HttpStatusCode: System.Net.HttpStatusCode.NotFound })
        {
            // Already gone, on disk or in the bucket: a redelivery after the bytes were deleted.
        }
    }
}
