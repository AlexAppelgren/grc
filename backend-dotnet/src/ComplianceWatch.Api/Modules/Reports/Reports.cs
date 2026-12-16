using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using P = ComplianceWatch.Platform.Auth.Permissions;

namespace ComplianceWatch.Modules.Reports;

[Description("What an export covers, by key. Every field is optional.")]
public sealed record ExportFilters(
    [property: Description("Only this entity's records, or null.")] Guid? EntityId = null,
    [property: Description("From this date, inclusive, or null.")] DateOnly? From = null,
    [property: Description("Up to this date, inclusive, or null.")] DateOnly? To = null,
    [property: Description("Only this instrument, by stable key of at most 128 characters, or null.")] string? InstrumentKey = null,
    [property: Description("Only this standard's edition, at most 128 characters, or null.")] string? StandardEdition = null,
    [property: Description("Only these status keys, at most 20, or null.")] IReadOnlyList<string>? StatusKeys = null);

[Description("An export to build: its kind, its format, and for a case file the case.")]
public sealed record ExportInput(
    [property: Description("case_file, cases, committee_pack, inventory, changes, audit_log, configuration or tenant_export."), AllowedValues("case_file", "cases", "committee_pack", "inventory", "changes", "audit_log", "configuration", "tenant_export")] string Kind,
    [property: Description("pdf, txt, json, xlsx or csv; each kind offers some of them."), AllowedValues("pdf", "txt", "json", "xlsx", "csv")] string Format,
    [property: Description("The case a case file is about; null for every other kind.")] Guid? SubjectId = null,
    [property: Description("What the export covers, or null for everything.")] ExportFilters? Filters = null);

[Description("An export job and where it stands.")]
public sealed record ExportJobOut(
    [property: Description("The job's id.")] Guid Id,
    [property: Description("The kind of export."), AllowedValues("case_file", "cases", "committee_pack", "inventory", "changes", "audit_log", "configuration", "tenant_export")] string Kind,
    [property: Description("The case a case file is about, or null.")] Guid? SubjectId,
    [property: Description("The file's format."), AllowedValues("pdf", "txt", "json", "xlsx", "csv")] string Format,
    [property: Description("queued, running, succeeded or failed."), AllowedValues("queued", "running", "succeeded", "failed")] string Status,
    [property: Description("When it was asked for.")] DateTime CreatedAt,
    [property: Description("When it finished, or null.")] DateTime? CompletedAt,
    [property: Description("When the file stops being downloadable, EXPORT_RETENTION_DAYS after it was built, or null.")] DateTime? ExpiresAt,
    [property: Description("The file's SHA-256 in hex, or null until built.")] string? ContentHash,
    [property: Description("When it was first downloaded, or null.")] DateTime? DownloadedAt,
    [property: Description("Why it could not be built, or null.")] string? Error);

[Description("One page of export jobs, newest first.")]
public sealed record ExportJobPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<ExportJobOut> Items,
    [property: Description("How many rows match in all.")] int Total);

/// <summary>
/// The builder of one export kind, registered by the module whose records it exports. A kind
/// nobody registered answers 501 not_built. <see cref="Check"/> runs on create and on every
/// download; <see cref="Build"/> runs in the worker, where there is no caller, and throws a
/// ProblemException with user-facing text when it cannot build, which fails the job with that text.
/// </summary>
public interface IExporter
{
    string Kind { get; }
    IReadOnlySet<string> Formats { get; }
    Task Check(Caller caller, Guid? subjectId, CancellationToken ct);
    Task<byte[]> Build(ExportJob job, CancellationToken ct);
}

public sealed record ExportSettings(int RetentionDays)
{
    public static ExportSettings Load(IConfiguration config) =>
        new(Organisation.Env.Int(config, "EXPORT_RETENTION_DAYS", 7, 1, 365));
}

/// <summary>Export jobs (REP-02, CAS-07): a request never builds a file; the worker does, and the download is audited.</summary>
public sealed class ExportLogic(AppDb db, Caller caller, Auditor auditor, IEnumerable<IExporter> exporters, IObjectStorage storage, TimeProvider clock)
{
    public const string Topic = "export.requested";
    private static readonly JsonSerializerOptions FilterJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
    public static readonly string[] Kinds = ["case_file", "cases", "committee_pack", "inventory", "changes", "audit_log", "configuration", "tenant_export"];
    public static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>
    {
        ["pdf"] = "application/pdf",
        ["txt"] = "text/plain; charset=utf-8",
        ["json"] = "application/json",
        ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ["csv"] = "text/csv; charset=utf-8",
    };

    public async Task<ExportJobOut> Create(ExportInput body, Guid stepUpEventId, CancellationToken ct)
    {
        if (!Kinds.Contains(body.Kind)) throw Problems.Invalid("kind", "unknown_key", $"Ask for one of {string.Join(", ", Kinds)}.");
        if (!ContentTypes.ContainsKey(body.Format)) throw Problems.Invalid("format", "unknown_key", "Ask for pdf, txt, json, xlsx or csv.");
        if (body.Filters?.StatusKeys is { Count: > 20 }) throw Problems.Invalid("filters.statusKeys", "length", "Name at most 20 statuses.");
        var exporter = exporters.FirstOrDefault(e => e.Kind == body.Kind)
            ?? throw new ProblemException(501, "not_built", "Exports of this kind are not built yet.");
        if (!exporter.Formats.Contains(body.Format))
            throw new ProblemException(422, "format_not_offered", $"This export comes as {string.Join(", ", exporter.Formats.Order(StringComparer.Ordinal))}.");
        if ((body.Kind == "case_file") != (body.SubjectId is not null))
            throw new ProblemException(422, "validation_error", "A case file names its case in subjectId, and no other export names one.");
        await exporter.Check(caller, body.SubjectId, ct);
        var job = new ExportJob
        {
            Id = Guid.CreateVersion7(), Kind = body.Kind, SubjectId = body.SubjectId, Format = body.Format,
            Filters = JsonSerializer.Serialize(body.Filters ?? new ExportFilters(), FilterJson), Status = "queued",
            CreatedAt = clock.GetUtcNow().UtcDateTime, Error = "", RequestedById = caller.RequireUserId(),
        };
        db.ExportJobs.Add(job);
        await db.SaveChangesAsync(ct);
        // The outbox row is the queue: it commits with the job and the audit row, so the worker builds only what was asked for.
        await auditor.Record(new AuditEntry("export.requested", "export_job", job.Id, Title(job), $"{caller.Label} asked for a {Title(job)}.",
            After: new { kind = job.Kind, format = job.Format, subjectId = job.SubjectId?.ToString() }, Topic: Topic,
            Payload: new { jobId = job.Id.ToString() }, StepUpEventId: stepUpEventId), ct);
        return Out(job);
    }

    public async Task<ExportJobPage> List((int Limit, int Offset) page, CancellationToken ct)
    {
        var jobs = await db.ExportJobs.OrderByDescending(j => j.CreatedAt).ThenBy(j => j.Id)
            .Select(j => new ExportJobOut(j.Id, j.Kind, j.SubjectId, j.Format, j.Status, j.CreatedAt, j.CompletedAt, j.ExpiresAt,
                j.ContentHash, j.DownloadedAt, j.Error == "" ? null : j.Error))
            .ToPage(page, ct);
        return new ExportJobPage(jobs.Items, jobs.Total);
    }

    public async Task<ExportJobOut> Get(Guid id, CancellationToken ct) =>
        Out(await db.ExportJobs.FirstOrDefaultAsync(j => j.Id == id, ct) ?? throw Problems.NotFound());

    /// <summary>The file, after the exporter's check, with one audit row per download; the first is stamped on the job.</summary>
    public Task<(ExportJob Job, Stream File)> Download(Guid id, CancellationToken ct) => db.InTransaction(async () =>
    {
        var job = await db.ExportJobs.FromSql($"SELECT * FROM export_job WHERE id = {id} FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct)
            ?? throw Problems.NotFound();
        if (exporters.FirstOrDefault(e => e.Kind == job.Kind) is { } exporter) await exporter.Check(caller, job.SubjectId, ct);
        if (job.Status != "succeeded" || job.StorageKey is null)
            throw new ProblemException(409, "export_not_ready", "This export has no file yet. Check its status and try again.");
        var now = clock.GetUtcNow().UtcDateTime;
        if (job.ExpiresAt <= now) throw new ProblemException(409, "export_expired", "This export's file has expired. Ask for a new export.");
        var first = job.DownloadedAt is null;
        if (first) job.DownloadedAt = now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("export.downloaded", "export_job", job.Id, Title(job), $"{caller.Label} downloaded a {Title(job)}.",
            After: new { kind = job.Kind, format = job.Format, contentHash = job.ContentHash, firstDownload = first }), ct);
        return (job, await storage.Get(job.StorageKey, ct));
    }, ct);

    /// <summary>What the audit log calls a job: its kind and format, never anything from the file.</summary>
    public static string Title(ExportJob job) => $"{job.Kind} export ({job.Format})";

    private static ExportJobOut Out(ExportJob j) => new(j.Id, j.Kind, j.SubjectId, j.Format, j.Status, j.CreatedAt, j.CompletedAt, j.ExpiresAt,
        j.ContentHash, j.DownloadedAt, j.Error == "" ? null : j.Error);
}

/// <summary>
/// The export runner: builds a queued job in one transaction, so the file's key, hash and audit
/// row land together. Only a queued job is built, under a row lock. Whatever stops the build
/// fails the job with a reason the asker reads: a builder's ProblemException with its own text,
/// anything else with a plain sentence, and the log names the error's type only. A job never
/// stays queued, so the screen that polls it always gets an answer. A worker that is stopping
/// leaves the job queued for the redelivery.
/// </summary>
public sealed class ExportRunner(AppDb db, Auditor auditor, IEnumerable<IExporter> exporters, IObjectStorage storage, ExportSettings settings,
    TimeProvider clock, ILogger<ExportRunner> log) : IOutboxHandler
{
    public const string Unbuilt = "The export could not be built. Ask for it again.";
    private static readonly Actor Runner = Actor.System("export runner");

    public IReadOnlyCollection<string> Topics { get; } = [ExportLogic.Topic];

    public Task Handle(OutboxEvent evt, CancellationToken ct) => db.InTransaction(async () =>
    {
        var id = JsonElement.Parse(evt.Payload).GetProperty("jobId").GetGuid();
        var job = await db.ExportJobs.FromSql($"SELECT * FROM export_job WHERE id = {id} FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct);
        if (job is null || job.Status != "queued") return;
        var now = clock.GetUtcNow().UtcDateTime;
        string action, summary;
        // A read that fails aborts the transaction; the savepoint lets the failure be written all the same.
        var tx = db.Database.CurrentTransaction!;
        await tx.CreateSavepointAsync("export_build", ct);
        try
        {
            var exporter = exporters.FirstOrDefault(e => e.Kind == job.Kind)
                ?? throw new ProblemException(501, "not_built", "Exports of this kind are not built yet.");
            var data = await exporter.Build(job, ct);
            var key = $"export/{job.Id}.{job.Format}";
            using (var content = new MemoryStream(data)) await storage.Put(key, content, ExportLogic.ContentTypes[job.Format], ct);
            job.Status = "succeeded";
            job.StorageKey = key;
            job.ContentHash = Convert.ToHexStringLower(SHA256.HashData(data));
            job.CompletedAt = now;
            job.ExpiresAt = now.AddDays(settings.RetentionDays);
            (action, summary) = ("export.succeeded", $"A {ExportLogic.Title(job)} was built, {data.Length} bytes.");
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            await tx.RollbackToSavepointAsync("export_build", ct);
            if (e is not ProblemException)
                log.LogError("Export job {Job} of kind {Kind} failed with {Error}", job.Id, job.Kind, e.GetType().Name);
            job.Status = "failed";
            job.Error = e is ProblemException problem ? problem.Detail : Unbuilt;
            job.CompletedAt = now;
            (action, summary) = ("export.failed", $"A {ExportLogic.Title(job)} could not be built.");
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(action, "export_job", job.Id, ExportLogic.Title(job), summary,
            After: new { status = job.Status, contentHash = job.ContentHash }, Actor: Runner), ct);
    }, ct);
}

/// <summary>
/// Deletes the file of every export whose time is up (EXPORT_RETENTION_DAYS after it was
/// built), so nothing a person exported stays in storage once it can no longer be downloaded.
/// The job row and its checksum stay. The `export.file_deleted` audit row is the once key, as
/// the reminders use theirs: an export with that row is never visited again. Each file goes in
/// its own transaction, and a file that is already gone counts as deleted. A file that cannot be
/// deleted is logged as an error and tried again at the next run; the files after it go on.
/// </summary>
public sealed class ExpiredExports(AppDb db, Auditor auditor, IObjectStorage storage, TimeProvider clock, ILogger<ExpiredExports> log) : IScheduledJob
{
    public const string Deleted = "export.file_deleted";
    private static readonly Actor Sweep = Actor.System("export expiry");

    public string Name => "reports.expired_exports";
    public TimeSpan Every => TimeSpan.FromHours(1);

    public async Task Run(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var gone = db.AuditEvents.Where(a => a.Action == Deleted && a.SubjectType == "export_job" && a.SubjectId != null).Select(a => a.SubjectId!.Value);
        var due = await db.ExportJobs.Where(j => j.StorageKey != null && j.ExpiresAt <= now && !gone.Contains(j.Id))
            .OrderBy(j => j.ExpiresAt).ThenBy(j => j.Id).ToListAsync(ct);
        foreach (var job in due)
        {
            try
            {
                await Delete(job, gone, ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                // Its transaction is rolled back, so no audit row says it is gone. Only the kind of failure: its message may name the file.
                db.ChangeTracker.Clear();
                log.LogError("The file of expired export {ExportId} could not be deleted: {Error}. It is tried again at the next run", job.Id, e.GetType().Name);
            }
        }
    }

    private Task Delete(ExportJob job, IQueryable<Guid> gone, CancellationToken ct) =>
        db.InTransaction(async () =>
        {
            // The lock makes two workers take turns; the second finds the audit row and stops.
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM export_job WHERE id = {job.Id} FOR UPDATE", ct);
            if (await gone.ContainsAsync(job.Id, ct)) return;
            try
            {
                await storage.Delete(job.StorageKey!, ct);
            }
            catch (Google.GoogleApiException e) when (e.HttpStatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // Already gone: an earlier run deleted the file and stopped before its audit row was kept.
            }
            await auditor.Record(new AuditEntry(Deleted, "export_job", job.Id, ExportLogic.Title(job),
                $"The file of an expired {ExportLogic.Title(job)} was deleted.",
                After: new { expiresAt = job.ExpiresAt, contentHash = job.ContentHash }, Actor: Sweep), ct);
        }, ct);
}

public sealed class ReportsModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => ExportSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<ExportLogic>();
        services.AddScoped<IOutboxHandler, ExportRunner>();
        services.AddScoped<IScheduledJob, ExpiredExports>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var exports = api.MapGroup("/exports");

        exports.MapPost("", async (ExportInput body, HttpContext http, ExportLogic logic, CancellationToken ct) =>
                TypedResults.Accepted((string?)null, await logic.Create(body, Gates.EnforceStepUp(http), ct)))
            .RequirePermission(P.ExportsCreate)
            .RequireStepUp()
            .WithTags("Reports")
            .WithName("createExport")
            .WithSummary("Ask for an export, built in the background")
            .WithDescription("Writes the job and queues it; the worker builds the file. Answers 202 with the job; poll `GET /exports/{exportId}`. Needs a fresh step-up. Audited as `export.requested`, naming kind and format. Errors: `not_built` (501) for a kind not built yet; `format_not_offered` (422) for a format the kind does not offer; `validation_error` (422) when a case file names no case or another kind names one; `step_up_required` (403); `permission_denied` (403) without `exports.create`.");

        exports.MapGet("", (int? limit, int? offset, ExportLogic logic, Settings settings, CancellationToken ct) =>
                logic.List(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.ExportsCreate)
            .WithTags("Reports")
            .WithName("listExports")
            .WithSummary("See the bank's exports, newest first")
            .WithDescription("Every export job with its status, checksum and expiry. It changes nothing. Errors: `permission_denied` (403) without `exports.create`.");

        exports.MapGet("/{exportId:guid}", (Guid exportId, ExportLogic logic, CancellationToken ct) => logic.Get(exportId, ct))
            .RequirePermission(P.ExportsCreate)
            .WithTags("Reports")
            .WithName("getExport")
            .WithSummary("Check whether an export is ready")
            .WithDescription("One job as it stands: queued or running while the worker builds it, succeeded with its checksum and expiry, failed with the reason. It changes nothing. Errors: `not_found` (404); `permission_denied` (403) without `exports.create`.");

        exports.MapGet("/{exportId:guid}/download", async (Guid exportId, HttpContext http, ExportLogic logic, CancellationToken ct) =>
            {
                var (job, file) = await logic.Download(exportId, ct);
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.File(file, ExportLogic.ContentTypes[job.Format], $"{job.Kind}-{job.CompletedAt:yyyy-MM-dd}.{job.Format}");
            })
            .RequirePermission(P.ExportsCreate)
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .WithTags("Reports")
            .WithName("downloadExport")
            .WithSummary("Download an export's file")
            .WithDescription("Streams the built file as an attachment, marked no-store. Its SHA-256 is the job's `contentHash`. No step-up: the export was confirmed when it was asked for. Every download is audited as `export.downloaded`; the first is stamped as `downloadedAt`. Errors: `not_found` (404); `export_not_ready` (409) while queued, running or failed; `export_expired` (409) once `expiresAt` has passed; `permission_denied` (403) without `exports.create`, or without the kind's own read permission.");
    }
}
