using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// The register entry of one obligation (REG-01, REG-02, REG-04): created on the first write
/// and never on a read, its status and details for the whole and per legal entity, the
/// append-only assessments a status change writes, and the bank's reading of the rule.
/// Applicability is not written here: it has its own route (D-75).
/// </summary>
public sealed class EntryLogic(AppDb db, Caller caller, Auditor auditor, RegisterReading reading, TimeProvider clock)
{
    public const string EntryCreated = "register.entry_created";
    public const string EntryUpdated = "register.status_updated";
    public const string EntityUpdated = "register.entity_status_updated";
    public const string InterpretationSaved = "register.interpretation_saved";

    public Task<ComplianceStatus> DefaultStatus(CancellationToken ct) =>
        db.ComplianceStatuses.FirstAsync(s => s.IsDefault && s.Active, ct);

    /// <summary>Locks rows of a register table for this transaction. The table and column are constants of this module.</summary>
    public async Task Lock(string table, string column, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return;
#pragma warning disable EF1002 // table and column are module constants; the ids are a parameter
        await db.Database.ExecuteSqlRawAsync($"SELECT 1 FROM {table} WHERE {column} = ANY(@p0) FOR UPDATE",
            [new Npgsql.NpgsqlParameter("p0", ids.ToArray())], ct);
#pragma warning restore EF1002
    }

    /// <summary>
    /// The entries of these obligations, created where missing with the bank's default status,
    /// each new one audited; every entry locked for the rest of the transaction.
    /// </summary>
    public async Task<Dictionary<Guid, TenantObligation>> EnsureEntries(IReadOnlyDictionary<Guid, Heading> headings, CancellationToken ct, Actor? actor = null)
    {
        var ids = headings.Keys.Order().ToArray();
        var status = await DefaultStatus(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var obligationId in ids)
        {
            var id = Guid.CreateVersion7();
            var created = await db.Database.SqlQuery<Guid>($"""
                INSERT INTO tenant_obligation (id, applicability, applicability_reason, status_note, process, system, evidence_location,
                    version, updated_at, compliance_status_id, obligation_id)
                VALUES ({id}, 'not_assessed', '', '', '', '', '', 1, {now}, {status.Id}, {obligationId})
                ON CONFLICT (obligation_id) DO NOTHING RETURNING id AS "Value"
                """).ToListAsync(ct);
            if (created.Count == 0) continue;
            await auditor.Record(new AuditEntry(EntryCreated, "tenant_obligation", id, headings[obligationId].Subject, "Register entry created.",
                After: new { obligationId, applicability = RegisterReading.NotAssessed }, Actor: actor), ct);
        }
        await Lock("tenant_obligation", "obligation_id", ids, ct);
        return await db.TenantObligations.AsTracking().Where(e => ids.Contains(e.ObligationId)).ToDictionaryAsync(e => e.ObligationId, ct);
    }

    public async Task<TenantObligation> EnsureEntry(Guid obligationId, CancellationToken ct) =>
        (await EnsureEntries(new Dictionary<Guid, Heading> { [obligationId] = await reading.Heading(obligationId, ct) }, ct))[obligationId];

    // ---- Reading the entry ----

    public async Task<RegisterEntry> Read(Guid obligationId, CancellationToken ct)
    {
        await reading.Heading(obligationId, ct);
        var entry = await db.TenantObligations.Include(e => e.ApplicabilityDecidedBy).Include(e => e.FirstLineOwner).Include(e => e.ComplianceContact)
            .FirstOrDefaultAsync(e => e.ObligationId == obligationId, ct);
        if (entry is null)
        {
            var status = await DefaultStatus(ct);
            var statusRef = (await reading.Vocab("compliance_status", [status.Id], ct))[status.Id];
            return new RegisterEntry(obligationId, "under_assessment", null, null, null, statusRef, null, null, null, null, null, null, null, null, null,
                [], 0, null, new RegisterInterpretation(obligationId, null, []));
        }
        var scopes = await db.TenantObligationScopes.Include(s => s.OrgUnit).Include(s => s.Owner).Include(s => s.ApplicabilityDecidedBy)
            .Where(s => s.TenantObligationId == entry.Id && s.ProductId == null)
            .OrderBy(s => s.OrgUnit.Name).ThenBy(s => s.Id).ToListAsync(ct);
        var refs = await Refs([entry.ComplianceStatusId, .. scopes.Select(s => s.ComplianceStatusId)],
            [entry.RiskRatingId, .. scopes.Select(s => s.RiskRatingId)], [entry.OwnerTeamId, .. scopes.Select(s => s.OwnerTeamId)], ct);
        var applying = scopes.Where(s => s.Applicability == RegisterReading.Applies).Select(s => refs.Status[s.ComplianceStatusId]).ToList();
        var shown = applying.Count > 0 ? applying.MinBy(s => RegisterReading.Rank(s.Kind))! : refs.Status[entry.ComplianceStatusId];
        return new RegisterEntry(
            obligationId, RegisterReading.WordOf[entry.Applicability], NullIfEmpty(entry.ApplicabilityReason), entry.ApplicabilityDecidedAt,
            RegisterReading.Person(entry.ApplicabilityDecidedBy), shown, NullIfEmpty(entry.StatusNote), refs.Risk(entry.RiskRatingId),
            RegisterReading.Person(entry.FirstLineOwner), RegisterReading.Person(entry.ComplianceContact), refs.Team(entry.OwnerTeamId),
            NullIfEmpty(entry.Process), NullIfEmpty(entry.System), NullIfEmpty(entry.EvidenceLocation), entry.NextReviewDate,
            [.. scopes.Select(s => EntityOut(s, refs))], entry.Version, entry.UpdatedAt, await Interpretation(obligationId, ct));
    }

    public sealed record VocabRefs(Dictionary<Guid, VocabRef> Status, Dictionary<Guid, VocabRef> Risks, Dictionary<Guid, VocabRef> Teams)
    {
        public VocabRef? Risk(Guid? id) => id is { } v ? Risks[v] : null;
        public VocabRef? Team(Guid? id) => id is { } v ? Teams[v] : null;
    }

    public async Task<VocabRefs> Refs(IEnumerable<Guid> statuses, IEnumerable<Guid?> risks, IEnumerable<Guid?> teams, CancellationToken ct) => new(
        await reading.Vocab("compliance_status", statuses, ct),
        await reading.Vocab("risk_rating", risks.OfType<Guid>(), ct),
        await reading.Vocab("team", teams.OfType<Guid>(), ct));

    public static RegisterEntityStatus EntityOut(TenantObligationScope scope, VocabRefs refs) => new(
        scope.OrgUnitId, scope.OrgUnit.Name, RegisterReading.WordOf[scope.Applicability], NullIfEmpty(scope.ApplicabilityReason),
        scope.ApplicabilityDecidedAt, RegisterReading.Person(scope.ApplicabilityDecidedBy), refs.Status[scope.ComplianceStatusId],
        NullIfEmpty(scope.StatusNote), refs.Risk(scope.RiskRatingId), RegisterReading.Person(scope.Owner), refs.Team(scope.OwnerTeamId),
        NullIfEmpty(scope.Process), NullIfEmpty(scope.System), NullIfEmpty(scope.EvidenceLocation), scope.NextReviewDate, scope.Version);

    public static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    public async Task<RegisterInterpretation> Interpretation(Guid obligationId, CancellationToken ct)
    {
        var versions = await db.Interpretations.Where(i => i.TenantObligation.ObligationId == obligationId)
            .OrderByDescending(i => i.VersionNumber)
            .Select(i => new RegisterInterpretationVersion(i.VersionNumber, i.Body, new NamedRef(i.Author.Id, i.Author.Name), i.CreatedAt))
            .ToListAsync(ct);
        return new RegisterInterpretation(obligationId, versions.FirstOrDefault(), [.. versions.Skip(1)]);
    }

    // ---- Writing status and details ----

    private sealed record Changes(Dictionary<string, object?> Fields, ComplianceStatus? Status, RiskRating? Risk, Team? Team);

    private async Task<Changes> Resolve(string? status, string? risk, string? team, string? statusNote, string? process, string? system,
        string? evidence, DateOnly? nextReview, CancellationToken ct)
    {
        Text(statusNote, "statusNote", 4000);
        Text(process, "process", 500);
        Text(system, "system", 500);
        Text(evidence, "evidenceLocation", 500);
        var fields = new Dictionary<string, object?>();
        if (statusNote is not null) fields["statusNote"] = statusNote;
        if (process is not null) fields["process"] = process;
        if (system is not null) fields["system"] = system;
        if (evidence is not null) fields["evidenceLocation"] = evidence;
        if (nextReview is not null) fields["nextReviewDate"] = nextReview;
        var statusRow = status is null ? null : Known(await db.ComplianceStatuses.Where(s => s.Active).ToListAsync(ct), status, s => s.Key);
        var riskRow = risk is null ? null : Known(await db.RiskRatings.Where(s => s.Active).ToListAsync(ct), risk, s => s.Key);
        var teamRow = team is null ? null : Known(await db.Teams.Where(s => s.Active).ToListAsync(ct), team, s => s.Key);
        return new Changes(fields, statusRow, riskRow, teamRow);
    }

    public static T Known<T>(List<T> rows, string key, Func<T, string> keyOf) =>
        rows.FirstOrDefault(r => keyOf(r) == key) ?? throw Problems.Of("unknown_key",
            $"'{key}' is not one of this bank's values. Valid keys: {string.Join(", ", rows.Select(keyOf).Order(StringComparer.Ordinal))}.");

    public static void Text(string? value, string field, int max)
    {
        if (value is not null && value.Length > max) throw Problems.Invalid(field, "too_long", $"{field} takes at most {max} characters.");
    }

    private static void RefuseStatusUnlessApplies(ComplianceStatus? status, string applicability)
    {
        if (status is not null && status.Kind != "not_assessed" && applicability != RegisterReading.Applies)
            throw Problems.Of("invalid_transition", "Set the obligation to Applies before recording how you comply.");
    }

    private static List<string> Apply(Changes changes, Action<string, object?> set, Func<string, object?> get)
    {
        var changed = new List<string>();
        void One(string name, object? value)
        {
            if (!Equals(get(name), value)) changed.Add(name);
            set(name, value);
        }
        foreach (var (name, value) in changes.Fields) One(name, value);
        if (changes.Status is not null) One("complianceStatus", changes.Status.Id);
        if (changes.Risk is not null) One("riskRating", changes.Risk.Id);
        if (changes.Team is not null) One("ownerTeam", changes.Team.Id);
        changed.Sort(StringComparer.Ordinal);
        return changed;
    }

    private static object? Get(TenantObligation e, string name) => name switch
    {
        "statusNote" => e.StatusNote, "process" => e.Process, "system" => e.System, "evidenceLocation" => e.EvidenceLocation,
        "nextReviewDate" => e.NextReviewDate, "complianceStatus" => e.ComplianceStatusId, "riskRating" => e.RiskRatingId,
        "ownerTeam" => e.OwnerTeamId, "firstLineOwner" => e.FirstLineOwnerId, "complianceContact" => e.ComplianceContactId, _ => null,
    };

    private static void Set(TenantObligation e, string name, object? value)
    {
        switch (name)
        {
            case "statusNote": e.StatusNote = (string)value!; break;
            case "process": e.Process = (string)value!; break;
            case "system": e.System = (string)value!; break;
            case "evidenceLocation": e.EvidenceLocation = (string)value!; break;
            case "nextReviewDate": e.NextReviewDate = (DateOnly?)value; break;
            case "complianceStatus": e.ComplianceStatusId = (Guid)value!; break;
            case "riskRating": e.RiskRatingId = (Guid?)value; break;
            case "ownerTeam": e.OwnerTeamId = (Guid?)value; break;
            case "firstLineOwner": e.FirstLineOwnerId = (Guid?)value; break;
            case "complianceContact": e.ComplianceContactId = (Guid?)value; break;
        }
    }

    private static object? Get(TenantObligationScope s, string name) => name switch
    {
        "statusNote" => s.StatusNote, "process" => s.Process, "system" => s.System, "evidenceLocation" => s.EvidenceLocation,
        "nextReviewDate" => s.NextReviewDate, "complianceStatus" => s.ComplianceStatusId, "riskRating" => s.RiskRatingId,
        "ownerTeam" => s.OwnerTeamId, "owner" => s.OwnerId, _ => null,
    };

    private static void Set(TenantObligationScope s, string name, object? value)
    {
        switch (name)
        {
            case "statusNote": s.StatusNote = (string)value!; break;
            case "process": s.Process = (string)value!; break;
            case "system": s.System = (string)value!; break;
            case "evidenceLocation": s.EvidenceLocation = (string)value!; break;
            case "nextReviewDate": s.NextReviewDate = (DateOnly?)value; break;
            case "complianceStatus": s.ComplianceStatusId = (Guid)value!; break;
            case "riskRating": s.RiskRatingId = (Guid?)value; break;
            case "ownerTeam": s.OwnerTeamId = (Guid?)value; break;
            case "owner": s.OwnerId = (Guid?)value; break;
        }
    }

    private async Task<object> Snapshot(Guid statusId, Guid? riskId, Guid? teamId, DateOnly? nextReview, int version, IReadOnlyDictionary<string, Guid?> people, CancellationToken ct)
    {
        var snapshot = new Dictionary<string, object?>
        {
            ["complianceStatus"] = await db.ComplianceStatuses.Where(s => s.Id == statusId).Select(s => s.Key).FirstAsync(ct),
            ["riskRating"] = riskId is null ? null : await db.RiskRatings.Where(s => s.Id == riskId).Select(s => s.Key).FirstAsync(ct),
            ["ownerTeam"] = teamId is null ? null : await db.Teams.Where(s => s.Id == teamId).Select(s => s.Key).FirstAsync(ct),
            ["nextReviewDate"] = nextReview?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["version"] = version,
        };
        foreach (var (name, value) in people) snapshot[name] = value?.ToString();
        return snapshot;
    }

    public async Task<RegisterEntry> Update(Guid obligationId, RegisterPatch body, int expected, CancellationToken ct)
    {
        var heading = await reading.Heading(obligationId, ct);
        Text(body.Rationale, "rationale", 4000);
        await Lock("tenant_obligation", "obligation_id", [obligationId], ct);
        var entry = await db.TenantObligations.AsTracking().FirstOrDefaultAsync(e => e.ObligationId == obligationId, ct);
        IfMatch.Check(expected, entry?.Version ?? 0);
        var changes = await Resolve(body.ComplianceStatus, body.RiskRating, body.OwnerTeam, body.StatusNote, body.Process, body.System,
            body.EvidenceLocation, body.NextReviewDate, ct);
        await reading.RequireMembers(new[] { body.FirstLineOwnerId, body.ComplianceContactId }.OfType<Guid>(), "unknown_member",
            "That person is not an active member of this bank.", ct);
        if (body.FirstLineOwnerId is { } owner) changes.Fields["firstLineOwner"] = owner;
        if (body.ComplianceContactId is { } contact) changes.Fields["complianceContact"] = contact;
        RefuseStatusUnlessApplies(changes.Status, entry?.Applicability ?? RegisterReading.NotAssessed);
        entry ??= (await EnsureEntries(new Dictionary<Guid, Heading> { [obligationId] = heading }, ct))[obligationId];
        var people = (TenantObligation e) => new Dictionary<string, Guid?> { ["firstLineOwnerId"] = e.FirstLineOwnerId, ["complianceContactId"] = e.ComplianceContactId };
        var before = await Snapshot(entry.ComplianceStatusId, entry.RiskRatingId, entry.OwnerTeamId, entry.NextReviewDate, entry.Version, people(entry), ct);
        var changed = Apply(changes, (n, v) => Set(entry, n, v), n => Get(entry, n));
        entry.Version += 1;
        entry.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await Assess(entry, null, changed, body.Rationale, ct);
        var after = (Dictionary<string, object?>)await Snapshot(entry.ComplianceStatusId, entry.RiskRatingId, entry.OwnerTeamId, entry.NextReviewDate, entry.Version, people(entry), ct);
        after["changed"] = changed;
        await auditor.Record(new AuditEntry(EntryUpdated, "tenant_obligation", entry.Id, heading.Subject, "Compliance status and details updated.",
            Before: before, After: after), ct);
        return await Read(obligationId, ct);
    }

    public async Task<RegisterEntityStatus> UpdateEntity(Guid obligationId, Guid orgUnitId, RegisterEntityPatch body, int expected, CancellationToken ct)
    {
        var entity = await db.OrgUnits.FirstOrDefaultAsync(u => u.Id == orgUnitId && u.Kind == "legal_entity" && u.Active, ct)
                     ?? throw Problems.NotFound("That legal entity is not here.");
        var heading = await reading.Heading(obligationId, ct);
        Text(body.Rationale, "rationale", 4000);
        await Lock("tenant_obligation", "obligation_id", [obligationId], ct);
        var entry = await db.TenantObligations.AsTracking().FirstOrDefaultAsync(e => e.ObligationId == obligationId, ct);
        var scope = entry is null ? null : await db.TenantObligationScopes.AsTracking()
            .FirstOrDefaultAsync(s => s.TenantObligationId == entry.Id && s.OrgUnitId == orgUnitId && s.ProductId == null, ct);
        IfMatch.Check(expected, scope?.Version ?? 0);
        var changes = await Resolve(body.ComplianceStatus, body.RiskRating, body.OwnerTeam, body.StatusNote, body.Process, body.System,
            body.EvidenceLocation, body.NextReviewDate, ct);
        await reading.RequireMembers(new[] { body.OwnerId }.OfType<Guid>(), "unknown_member", "That person is not an active member of this bank.", ct);
        RefuseStatusUnlessApplies(changes.Status, scope?.Applicability ?? RegisterReading.NotAssessed);
        entry ??= (await EnsureEntries(new Dictionary<Guid, Heading> { [obligationId] = heading }, ct))[obligationId];
        object before = new { };
        if (scope is null)
        {
            scope = NewScope(entry.Id, orgUnitId, (await DefaultStatus(ct)).Id);
            db.TenantObligationScopes.Add(scope);
        }
        else if (scope.Version > 0)
        {
            before = await Snapshot(scope.ComplianceStatusId, scope.RiskRatingId, scope.OwnerTeamId, scope.NextReviewDate, scope.Version,
                new Dictionary<string, Guid?> { ["ownerId"] = scope.OwnerId }, ct);
        }
        // A person or a team owns the row, never both.
        if (body.OwnerId is { } owner)
        {
            changes = changes with { Team = null };
            changes.Fields["owner"] = owner;
            changes.Fields["ownerTeam"] = null;
        }
        else if (changes.Team is not null)
        {
            changes.Fields["owner"] = null;
        }
        var changed = Apply(changes, (n, v) => Set(scope, n, v), n => Get(scope, n));
        scope.Version += 1;
        scope.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw Problems.Of("stale_write", "Someone changed this first. Reload and try again.");
        }
        await Assess(entry, scope, changed, body.Rationale, ct);
        var after = (Dictionary<string, object?>)await Snapshot(scope.ComplianceStatusId, scope.RiskRatingId, scope.OwnerTeamId, scope.NextReviewDate,
            scope.Version, new Dictionary<string, Guid?> { ["ownerId"] = scope.OwnerId }, ct);
        after["orgUnitId"] = orgUnitId.ToString();
        after["changed"] = changed;
        await auditor.Record(new AuditEntry(EntityUpdated, "tenant_obligation_scope", scope.Id, $"{heading.Subject}, {entity.Name}",
            "Compliance status and details updated for one legal entity.", Before: before, After: after), ct);
        var written = await db.TenantObligationScopes.Include(s => s.OrgUnit).Include(s => s.Owner).Include(s => s.ApplicabilityDecidedBy)
            .FirstAsync(s => s.Id == scope.Id, ct);
        return EntityOut(written, await Refs([written.ComplianceStatusId], [written.RiskRatingId], [written.OwnerTeamId], ct));
    }

    public TenantObligationScope NewScope(Guid entryId, Guid orgUnitId, Guid statusId) => new()
    {
        Id = Guid.CreateVersion7(), TenantObligationId = entryId, OrgUnitId = orgUnitId, ComplianceStatusId = statusId,
        Applicability = RegisterReading.NotAssessed, ApplicabilityReason = "", StatusNote = "", Process = "", System = "", EvidenceLocation = "",
        Version = 0, UpdatedAt = clock.GetUtcNow().UtcDateTime,
    };

    /// <summary>A status change writes an append-only assessment row: who assessed what, and why.</summary>
    private async Task Assess(TenantObligation entry, TenantObligationScope? scope, List<string> changed, string? rationale, CancellationToken ct)
    {
        if (!changed.Contains("complianceStatus")) return;
        db.ComplianceAssessments.Add(new ComplianceAssessment
        {
            Id = Guid.CreateVersion7(), TenantObligationId = entry.Id, ScopeId = scope?.Id,
            StatusId = scope?.ComplianceStatusId ?? entry.ComplianceStatusId, RiskRatingId = scope is null ? entry.RiskRatingId : scope.RiskRatingId,
            Rationale = rationale ?? "", NextReviewDate = scope is null ? entry.NextReviewDate : scope.NextReviewDate,
            AssessedById = caller.RequireUserId(), AssessedAt = clock.GetUtcNow().UtcDateTime, Method = "self_assessment",
        });
        await db.SaveChangesAsync(ct);
    }

    // ---- Assessments and interpretation ----

    public async Task<RegisterAssessmentPage> Assessments(Guid obligationId, (int Limit, int Offset) page, CancellationToken ct)
    {
        var query = db.ComplianceAssessments.Where(a => a.TenantObligation.ObligationId == obligationId);
        var rows = await query.OrderByDescending(a => a.AssessedAt).ThenByDescending(a => a.Id).Skip(page.Offset).Take(page.Limit)
            .Select(a => new { a.Id, OrgUnitId = (Guid?)a.Scope!.OrgUnitId, OrgUnitName = a.Scope!.OrgUnit.Name, a.AssessedAt, a.AssessedBy.Name,
                a.AssessedById, a.Method, a.StatusId, a.RiskRatingId, a.Rationale, a.NextReviewDate })
            .ToListAsync(ct);
        var refs = await Refs(rows.Select(r => r.StatusId), rows.Select(r => r.RiskRatingId), [], ct);
        return new RegisterAssessmentPage(
            [.. rows.Select(r => new RegisterAssessment(r.Id, r.OrgUnitId, r.OrgUnitName, r.AssessedAt, new NamedRef(r.AssessedById, r.Name),
                r.Method, refs.Status[r.StatusId], refs.Risk(r.RiskRatingId), r.Rationale, r.NextReviewDate))],
            await query.CountAsync(ct));
    }

    public async Task<RegisterInterpretation> SaveInterpretation(Guid obligationId, RegisterInterpretationBody body, int? expected, CancellationToken ct)
    {
        var text = body.Text ?? "";
        if (text.Length is < 1 or > 8000) throw Problems.Invalid("text", "length", "Write 1 to 8000 characters.");
        var heading = await reading.Heading(obligationId, ct);
        var entry = (await EnsureEntries(new Dictionary<Guid, Heading> { [obligationId] = heading }, ct))[obligationId];
        var current = await db.Interpretations.AsTracking().FirstOrDefaultAsync(i => i.TenantObligationId == entry.Id && i.SupersededAt == null, ct);
        var currentNo = current?.VersionNumber ?? 0;
        if (expected is not null && expected != currentNo)
            throw Problems.Of("stale_write", "Somebody wrote a newer reading in between. Reload it first.");
        var now = clock.GetUtcNow().UtcDateTime;
        if (current is not null) current.SupersededAt = now;
        var version = new Interpretation
        {
            Id = Guid.CreateVersion7(), TenantObligationId = entry.Id, VersionNumber = currentNo + 1, Body = text,
            AuthorId = caller.RequireUserId(), CreatedAt = now,
        };
        db.Interpretations.Add(version);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(InterpretationSaved, "interpretation", version.Id, heading.Subject,
            $"How we read this rule, version {version.VersionNumber}.", Before: new { versionNo = currentNo },
            After: new { obligationId, versionNo = version.VersionNumber }), ct);
        return await Interpretation(obligationId, ct);
    }
}
