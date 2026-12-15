using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// Statement of Applicability units (REG-08, D-41): the clauses or controls of a standard a
/// legal entity follows, in the bank's own words, listed only under a standard's conformance
/// obligation and only for an entity whose conformance row applies. A unit with a decision, a
/// status or a gap keeps its reference and title; a removed unit is stamped, never deleted.
/// </summary>
public sealed class UnitsLogic(
    AppDb db, Caller caller, Auditor auditor, RegisterReading reading, EntryLogic entries, ApplicabilityLogic applicability,
    RegisterSettings settings, TimeProvider clock)
{
    public const string UnitCreated = "register.unit_created";
    public const string UnitRenamed = "register.unit_renamed";
    public const string UnitRemoved = "register.unit_removed";
    public const int ReferenceMax = 64;
    public const int TitleMax = 300;
    private const int PastedMax = 1000;

    private sealed record Row(SoaUnit Unit, Guid ObligationId, Guid OrgUnitId, AppUser? DecidedBy, string StatusKind, bool HasGap);

    private IQueryable<SoaUnit> Live() => db.SoaUnits.Where(u => u.RemovedAt == null);

    private async Task<List<Row>> Load(IQueryable<SoaUnit> units, CancellationToken ct) =>
        [.. (await units.OrderBy(u => u.Reference).ThenBy(u => u.Id).Select(u => new
            {
                Unit = u, u.Scope.TenantObligation.ObligationId, u.Scope.OrgUnitId, DecidedBy = u.ApplicabilityDecidedBy, u.ComplianceStatus.Kind,
                HasGap = db.Gaps.Any(g => g.UnitId == u.Id),
            }).ToListAsync(ct))
            .Select(r => new Row(r.Unit, r.ObligationId, r.OrgUnitId, r.DecidedBy, r.Kind ?? "", r.HasGap))];

    private static bool HasHistory(Row row) =>
        row.Unit.ApplicabilityDecidedAt is not null || row.StatusKind != RegisterReading.NotAssessed || row.HasGap;

    private static RegisterUnit Out(Row row, Dictionary<Guid, VocabRef> statuses) => new(
        row.Unit.Id, row.ObligationId, row.OrgUnitId, row.Unit.Reference, row.Unit.Title,
        RegisterReading.WordOf[row.Unit.Applicability], EntryLogic.NullIfEmpty(row.Unit.ApplicabilityReason), row.Unit.ApplicabilityDecidedAt,
        RegisterReading.Person(row.DecidedBy), statuses[row.Unit.ComplianceStatusId], HasHistory(row), row.Unit.Version);

    private async Task<RegisterUnit> One(Guid unitId, CancellationToken ct)
    {
        var rows = await Load(Live().Where(u => u.Id == unitId), ct);
        return Out(rows[0], await reading.Vocab("compliance_status", [rows[0].Unit.ComplianceStatusId], ct));
    }

    /// <summary>The entity's conformance row under a standard; it must apply before units are listed.</summary>
    public async Task<TenantObligationScope> ConformanceScope(Guid obligationId, Guid orgUnitId, CancellationToken ct)
    {
        await Standard(obligationId, ct);
        if (!await db.OrgUnits.AnyAsync(u => u.Id == orgUnitId && u.Kind == "legal_entity" && u.Active, ct))
            throw Problems.NotFound("That legal entity is not here.");
        var scope = await db.TenantObligationScopes.FirstOrDefaultAsync(s =>
            s.TenantObligation.ObligationId == obligationId && s.OrgUnitId == orgUnitId && s.ProductId == null, ct);
        if (scope is null || scope.Applicability != RegisterReading.Applies)
            throw Problems.Of("scope_not_applicable",
                "Units are listed only for a legal entity that follows the standard. Set its conformance to applies first.");
        return scope;
    }

    private async Task Standard(Guid obligationId, CancellationToken ct)
    {
        if (!(await reading.Heading(obligationId, ct)).UnderStandard)
            throw Problems.Of("units_only_under_standards", "Units are listed only under a standard's conformance obligation.");
    }

    public async Task<RegisterUnitPage> List(Guid obligationId, Guid? entity, (int, int) page, CancellationToken ct)
    {
        await reading.Heading(obligationId, ct);
        return await Page(obligationId, entity, page, ct);
    }

    public async Task<RegisterUnitPage> Page(Guid obligationId, Guid? entity, (int Limit, int Offset) page, CancellationToken ct)
    {
        var units = Live().Where(u => u.Scope.TenantObligation.ObligationId == obligationId);
        if (entity is { } id) units = units.Where(u => u.Scope.OrgUnitId == id);
        var rows = await Load(units.OrderBy(u => u.Reference).ThenBy(u => u.Id).Skip(page.Offset).Take(page.Limit), ct);
        var statuses = await reading.Vocab("compliance_status", rows.Select(r => r.Unit.ComplianceStatusId), ct);
        return new RegisterUnitPage([.. rows.Select(r => Out(r, statuses))], await units.CountAsync(ct));
    }

    private static string Cleaned(string? value, string field, int max)
    {
        var cleaned = (value ?? "").Trim();
        if (cleaned.Length == 0) throw Problems.Of("validation_error", "Write a reference and a title in your own words.");
        if (value!.Length > max) throw Problems.Invalid(field, "too_long", $"Keep {field} to {max} characters.");
        return cleaned;
    }

    public async Task<RegisterUnit> Create(Guid obligationId, RegisterUnitBody body, CancellationToken ct)
    {
        var scope = await ConformanceScope(obligationId, body.OrgUnitId, ct);
        var reference = Cleaned(body.Reference, "reference", ReferenceMax);
        var title = Cleaned(body.Title, "title", TitleMax);
        var created = await Insert(scope, [(reference, title)], ct);
        return await One(created[0].Id, ct);
    }

    private async Task<List<SoaUnit>> Insert(TenantObligationScope scope, IReadOnlyList<(string Reference, string Title)> lines, CancellationToken ct)
    {
        var status = await entries.DefaultStatus(ct);
        var created = lines.Select(l => new SoaUnit
        {
            Id = Guid.CreateVersion7(), ScopeId = scope.Id, Reference = l.Reference, Title = l.Title, Applicability = RegisterReading.NotAssessed,
            ApplicabilityReason = "", StatusNote = "", ComplianceStatusId = status.Id, Version = 0,
        }).ToList();
        db.SoaUnits.AddRange(created);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            var listed = lines.Count == 1 ? lines[0].Reference : "one of these references";
            throw Problems.Of("duplicate_key", $"This entity already lists {listed}.");
        }
        foreach (var unit in created)
            await auditor.Record(new AuditEntry(UnitCreated, "soa_unit", unit.Id, unit.Reference, "Unit added.",
                After: new { scopeId = scope.Id, orgUnitId = scope.OrgUnitId, reference = unit.Reference, title = unit.Title }), ct);
        return created;
    }

    private async Task<SoaUnit> ForWrite(Guid unitId, int? expected, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM soa_unit WHERE id = {unitId} FOR UPDATE", ct);
        var rows = await Load(Live().Where(u => u.Id == unitId), ct);
        if (rows.Count == 0) throw Problems.NotFound("That unit is not here.");
        if (expected is null || expected != rows[0].Unit.Version) throw Problems.Of("stale_write", "Someone changed this first. Reload and try again.");
        if (HasHistory(rows[0]))
            throw new ProblemException(409, "unit_has_history",
                "This unit has a decision, a status or a gap, so it stays as it is. Add a new unit instead.");
        return await db.SoaUnits.AsTracking().FirstAsync(u => u.Id == unitId, ct);
    }

    public async Task<RegisterUnit> Update(Guid unitId, RegisterUnitPatch body, int? expected, CancellationToken ct)
    {
        var unit = await ForWrite(unitId, expected, ct);
        var before = new { reference = unit.Reference, title = unit.Title };
        if (body.Reference is not null) unit.Reference = Cleaned(body.Reference, "reference", ReferenceMax);
        if (body.Title is not null) unit.Title = Cleaned(body.Title, "title", TitleMax);
        unit.Version += 1;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw Problems.Of("duplicate_key", $"This entity already lists {unit.Reference}.");
        }
        await auditor.Record(new AuditEntry(UnitRenamed, "soa_unit", unit.Id, unit.Reference, "Unit renamed.",
            Before: before, After: new { reference = unit.Reference, title = unit.Title }), ct);
        return await One(unit.Id, ct);
    }

    public async Task Remove(Guid unitId, int? expected, CancellationToken ct)
    {
        var unit = await ForWrite(unitId, expected, ct);
        unit.RemovedAt = clock.GetUtcNow().UtcDateTime;
        unit.RemovedById = caller.UserId;
        unit.Version += 1;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(UnitRemoved, "soa_unit", unit.Id, unit.Reference, "Unit removed.",
            Before: new { removedAt = (DateTime?)null }, After: new { removedAt = unit.RemovedAt }), ct);
    }

    /// <summary>
    /// Many units for one entity from pasted lines: a dry run says what each line would do; a
    /// commit stores every line, with its answer where one was given, or none when any is refused.
    /// </summary>
    public async Task<RegisterUnitPaste> Paste(Guid obligationId, RegisterUnitPasteBody body, CancellationToken ct)
    {
        var lines = body.Lines ?? [];
        if (lines.Count == 0) throw Problems.Invalid("lines", "too_short", "Paste at least one line.");
        foreach (var line in lines)
        {
            if (line.Reference is null || line.Title is null || line.Reference.Length > PastedMax || line.Title.Length > PastedMax)
                throw Problems.Invalid("lines", "length", $"Each pasted reference and title is at most {PastedMax} characters.");
            if (line.Applicability is not (null or "applies" or "not_applicable"))
                throw Problems.Invalid("lines.applicability", "invalid", "applicability is applies or not_applicable.");
            if (line.Reason?.Length > ApplicabilityLogic.ReasonMax)
                throw Problems.Invalid("lines.reason", "too_long", $"Keep a reason to {ApplicabilityLogic.ReasonMax} characters.");
        }
        var scope = await ConformanceScope(obligationId, body.OrgUnitId, ct);
        if (lines.Count > settings.BulkMax) throw Problems.Of("validation_error", $"Paste at most {settings.BulkMax} lines in one call.");
        if (!caller.Has(Permissions.ApplicabilityApprove) && lines.Any(l => l.Applicability is not null))
            throw new ProblemException(403, "permission_denied", "You do not have access to this.") { RequiredPermission = Permissions.ApplicabilityApprove };
        var existing = (await db.SoaUnits.Where(u => u.ScopeId == scope.Id && u.RemovedAt == null).Select(u => u.Reference).ToListAsync(ct)).ToHashSet();
        var seen = new HashSet<string>();
        var rows = new List<RegisterUnitPasteRow>();
        foreach (var (pasted, index) in lines.Select((l, i) => (l, i + 1)))
        {
            var (reference, title) = (pasted.Reference.Trim(), pasted.Title.Trim());
            var problem = Problem(reference, title, seen, existing) ?? HalfDecided(pasted);
            seen.Add(reference);
            rows.Add(new RegisterUnitPasteRow(index, reference, title, problem is null ? "will_create" : "refused", problem, null));
        }
        if (body.DryRun || rows.Any(r => r.Problem is not null)) return new RegisterUnitPaste(true, 0, rows);
        var created = await Insert(scope, [.. rows.Select(r => (r.Reference, r.Title))], ct);
        var answers = created.Zip(lines).Where(p => p.Second.Applicability is not null)
            .Select(p => new ApplicabilityAnswer(obligationId, null, p.First.Id, p.Second.Applicability!, (p.Second.Reason ?? "").Trim())).ToList();
        if (answers.Count > 0) await applicability.Store(answers, null, caller.Actor, ct);
        return new RegisterUnitPaste(false, created.Count, [.. rows.Zip(created, (r, u) => r with { Outcome = "created", UnitId = u.Id })]);
    }

    private static string? HalfDecided(RegisterUnitPasteLine pasted) =>
        (pasted.Applicability is not null) != !string.IsNullOrWhiteSpace(pasted.Reason) ? "reason_missing" : null;

    private static string? Problem(string reference, string title, HashSet<string> seen, HashSet<string> existing) =>
        reference.Length == 0 || title.Length == 0 ? "empty_line"
        : reference.Length > ReferenceMax ? "reference_too_long"
        : title.Length > TitleMax ? "title_too_long"
        : seen.Contains(reference) ? "duplicate_reference"
        : existing.Contains(reference) ? "reference_exists"
        : null;

    /// <summary>The register filtered by a standard and an entity: its conformance row and its units, each with every answer it was given.</summary>
    public async Task<RegisterStatementOfApplicability> Statement(Guid obligationId, Guid entity, (int, int) page, CancellationToken ct)
    {
        await ConformanceScope(obligationId, entity, ct);
        if (!(await reading.InFootprint([obligationId], ct)).Contains(obligationId))
            throw Problems.NotFound("That standard is not in your regulatory scope.");
        var register = await entries.Read(obligationId, ct);
        var conformance = register.Entities.First(e => e.OrgUnitId == entity);
        var units = await Page(obligationId, entity, page, ct);
        var ids = units.Items.Select(u => u.Id).ToList();
        var events = await db.AuditEvents
            .Where(e => e.Action == ApplicabilityLogic.ApplicabilitySet && e.SubjectType == "soa_unit" && e.SubjectId != null && ids.Contains(e.SubjectId.Value))
            .OrderBy(e => e.Created).ThenBy(e => e.Id).Select(e => new { e.SubjectId, e.ActorId, e.ActorLabel, e.Created, e.After }).ToListAsync(ct);
        var history = events.GroupBy(e => e.SubjectId!.Value).ToDictionary(g => g.Key, g => g.Select(e =>
        {
            using var after = System.Text.Json.JsonDocument.Parse(e.After);
            return new RegisterUnitDecision(after.RootElement.GetProperty("applicability").GetString()!, after.RootElement.GetProperty("reason").GetString()!,
                new NamedRef(e.ActorId ?? Guid.Empty, e.ActorLabel), e.Created);
        }).ToList());
        return new RegisterStatementOfApplicability(obligationId, conformance,
            [.. units.Items.Select(u => new RegisterStatementUnit(u.Id, u.ObligationId, u.OrgUnitId, u.Reference, u.Title, u.Applicability,
                u.ApplicabilityReason, u.ApplicabilityDecidedAt, u.ApplicabilityDecidedBy, u.ComplianceStatus, u.HasHistory, u.Version,
                history.GetValueOrDefault(u.Id) ?? []))],
            units.Total);
    }
}
