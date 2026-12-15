using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>One confirmed answer: the obligation, its target (whole, a legal entity or a unit) and the answer.</summary>
public sealed record ApplicabilityAnswer(Guid ObligationId, Guid? OrgUnitId, Guid? UnitId, string Applicability, string Reason, object? Drafted = null);

/// <summary>
/// Whether an obligation applies (REG-01, AC-REG1): a person's confirmed decision, stored at once
/// with its reason and audited with the value before and after. Applicability approval keeps
/// D-75: one person with applicability.approve decides, no second person. An answer never sets
/// a compliance status: "applies" and "we comply" are separate facts.
/// </summary>
public sealed partial class ApplicabilityLogic(
    AppDb db, Caller caller, Auditor auditor, RegisterReading reading, EntryLogic entries, DutiesLogic duties, RegisterSettings settings, TimeProvider clock)
{
    public const string ApplicabilitySet = "register.applicability_set";
    public const int ReasonMax = 2000;

    [GeneratedRegex(@"\s*\[\d{1,4}\]")]
    private static partial Regex Marker();

    public static string DraftTemplate(string applicability) => $"register/reason-draft/v1:{applicability}";

    /// <summary>The model's draft as the person was given it: citation markers out, spaces folded, at most the limit.</summary>
    public static string DraftedReason(string output, int limit)
    {
        var text = string.Join(' ', Marker().Replace(output, "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return (text.Length > limit ? text[..limit] : text).Trim();
    }

    public static void CheckAnswer(string? applicability, string? reason, string field = "")
    {
        if (applicability is null || !RegisterReading.KindOf.ContainsKey(applicability))
            throw Problems.Invalid(field + "applicability", "invalid", "applicability is one of applies, not_applicable or under_assessment.");
        if (reason is null || reason.Length is < 1 or > ReasonMax)
            throw Problems.Invalid(field + "reason", "length", $"Give a reason of 1 to {ReasonMax} characters.");
    }

    public async Task<RegisterApplicability> Set(Guid obligationId, RegisterApplicabilityBody body, int? expected, CancellationToken ct)
    {
        CheckAnswer(body.Applicability, body.Reason);
        if (body.OrgUnitId is not null && body.UnitId is not null)
            throw Problems.Invalid("unitId", "invalid", "Answer for a legal entity or for a unit, not both.");
        var drafted = body.ReasonDraftId is { } draftId ? await ConfirmDraft(draftId, body.Reason, body.OrgUnitId, body.Applicability, ct) : null;
        return (await Store([new ApplicabilityAnswer(obligationId, body.OrgUnitId, body.UnitId, body.Applicability, body.Reason, drafted)], expected, caller.Actor, ct))[0];
    }

    public async Task<RegisterApplicabilityMany> SetMany(RegisterApplicabilityManyBody body, CancellationToken ct)
    {
        var rows = body.Rows ?? [];
        if (rows.Count == 0) throw Problems.Invalid("rows", "too_short", "Send at least one answer.");
        if (rows.Count > settings.BulkMax) throw Problems.Of("validation_error", $"Send at most {settings.BulkMax} answers in one call.");
        foreach (var row in rows)
        {
            CheckAnswer(row.Applicability, row.Reason, "rows.");
            if (row.OrgUnitId is not null && row.UnitId is not null)
                throw Problems.Invalid("rows.unitId", "invalid", "Answer for a legal entity or for a unit, not both.");
        }
        if (rows.Select(r => (r.ObligationId, r.OrgUnitId, r.UnitId)).Distinct().Count() < rows.Count)
            throw Problems.Of("validation_error", "Each obligation, legal entity or unit may be answered once in a call.");
        var answers = rows.Select(r => new ApplicabilityAnswer(r.ObligationId, r.OrgUnitId, r.UnitId, r.Applicability, r.Reason)).ToList();
        return new RegisterApplicabilityMany(await Store(answers, null, caller.Actor, ct));
    }

    /// <summary>
    /// Marks the AI draft a reason began from as confirmed (sent as drafted) or edited, so the
    /// AI log says what the person did with it. Only the asker's own draft for this entity and
    /// answer, not yet reviewed and not failed.
    /// </summary>
    public async Task<object> ConfirmDraft(Guid draftId, string reason, Guid? orgUnitId, string applicability, CancellationToken ct, Guid? asker = null)
    {
        var person = asker ?? caller.UserId;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM ai_generation WHERE id = {draftId} FOR UPDATE", ct);
        var row = person is null ? null : await db.AiGenerations.AsTracking().FirstOrDefaultAsync(g =>
            g.Id == draftId && g.AskerId == person && g.Purpose == "reason_draft" && g.StopReason != "failed", ct);
        if (row is null || row.SubjectId != orgUnitId || row.PromptTemplate != DraftTemplate(applicability) || row.Status != "draft")
            throw Problems.NotFound("That AI draft is not one you were given here.");
        var asDrafted = reason.Trim() == DraftedReason(row.Output, ReasonMax);
        row.Status = asDrafted ? "confirmed" : "edited";
        row.ReviewedById = person;
        row.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return new Dictionary<string, string> { ["generationId"] = row.Id.ToString(), ["review"] = row.Status };
    }

    /// <summary>
    /// Stores the answers in one transaction: every target checked first, the rows locked, a
    /// missing entry or entity row created, each answer audited, and the first occurrence of
    /// every recurring duty scheduled where an obligation or entity now applies.
    /// </summary>
    public async Task<List<RegisterApplicability>> Store(IReadOnlyList<ApplicabilityAnswer> answers, int? expected, Actor actor, CancellationToken ct)
    {
        if (actor.Type != ActorType.User || actor.Id is not { } person)
            throw new ProblemException(403, "permission_denied", "A person must do this.");
        var obligationIds = answers.Select(a => a.ObligationId).ToHashSet();
        var headings = await reading.Headings(obligationIds, ct);
        if (obligationIds.Any(id => !headings.ContainsKey(id))) throw Problems.NotFound("That obligation is not here.");
        var names = new Dictionary<Guid, string>();
        var entityAnswers = answers.Where(a => a.OrgUnitId is not null).ToList();
        if (entityAnswers.Count > 0)
        {
            var spanned = await reading.Spanned(entityAnswers.Select(a => a.ObligationId), ct);
            foreach (var answer in entityAnswers)
            {
                var entity = spanned[answer.ObligationId].FirstOrDefault(e => e.Id == answer.OrgUnitId)
                             ?? throw Problems.NotFound("That legal entity is not one this obligation spans.");
                names[entity.Id] = entity.Name;
            }
        }
        await entries.Lock("tenant_obligation", "obligation_id", obligationIds, ct);
        var rows = await db.TenantObligations.AsTracking().Where(e => obligationIds.Contains(e.ObligationId)).ToDictionaryAsync(e => e.ObligationId, ct);
        var entityIds = names.Keys.ToArray();
        var scopes = await LockedScopes(rows.Values.Select(e => e.Id), entityIds, ct);
        var units = await LockedUnits(answers, ct);
        if (expected is { } version)
        {
            var first = answers[0];
            var current = first.UnitId is { } u ? units[u].Version
                : first.OrgUnitId is { } o ? (rows.TryGetValue(first.ObligationId, out var e) && scopes.TryGetValue((e.Id, o), out var s) ? s.Version : 0)
                : rows.TryGetValue(first.ObligationId, out var whole) ? whole.Version : 0;
            if (version != current) throw Problems.Of("stale_write", "Someone changed this first. Reload and try again.");
        }

        var decidedAt = clock.GetUtcNow().UtcDateTime;
        var missing = obligationIds.Where(id => !rows.ContainsKey(id)).ToList();
        if (missing.Count > 0)
            foreach (var (id, entry) in await entries.EnsureEntries(missing.ToDictionary(id => id, id => headings[id]), ct, actor))
                rows[id] = entry;
        var status = (Guid?)null;
        foreach (var answer in answers.Where(a => a.UnitId is null && a.OrgUnitId is not null))
        {
            var key = (rows[answer.ObligationId].Id, answer.OrgUnitId!.Value);
            if (scopes.ContainsKey(key)) continue;
            status ??= (await entries.DefaultStatus(ct)).Id;
            var scope = entries.NewScope(key.Item1, key.Item2, status.Value);
            db.TenantObligationScopes.Add(scope);
            scopes[key] = scope;
        }

        var stored = new List<RegisterApplicability>();
        var applied = new List<(TenantObligation, TenantObligationScope?)>();
        foreach (var answer in answers)
        {
            var entry = rows[answer.ObligationId];
            var heading = headings[answer.ObligationId];
            var kind = RegisterReading.KindOf[answer.Applicability];
            var after = new Dictionary<string, object?>
            {
                ["obligationId"] = answer.ObligationId.ToString(), ["orgUnitId"] = answer.OrgUnitId?.ToString(),
                ["applicability"] = answer.Applicability, ["reason"] = answer.Reason,
            };
            var summary = $"Applicability set to {answer.Applicability}.";
            if (answer.Drafted is Dictionary<string, string> drafted)
            {
                summary += $" The reason began as an AI draft the person {drafted["review"]}.";
                after["reasonDraft"] = drafted;
            }
            int newVersion;
            object before;
            if (answer.UnitId is { } unitId)
            {
                var unit = units[unitId];
                before = new { applicability = RegisterReading.WordOf[unit.Applicability], reason = EntryLogic.NullIfEmpty(unit.ApplicabilityReason) };
                unit.Applicability = kind;
                unit.ApplicabilityReason = answer.Reason;
                unit.ApplicabilityDecidedAt = decidedAt;
                unit.ApplicabilityDecidedById = person;
                newVersion = ++unit.Version;
                after["orgUnitId"] = unit.Scope.OrgUnitId.ToString();
                after["unitId"] = unit.Id.ToString();
                await auditor.Record(new AuditEntry(ApplicabilitySet, "soa_unit", unit.Id, $"{heading.Subject}, {unit.Scope.OrgUnit.Name}, {unit.Reference}",
                    summary, Before: before, After: after, Actor: actor), ct);
            }
            else if (answer.OrgUnitId is { } orgUnitId)
            {
                var scope = scopes[(entry.Id, orgUnitId)];
                before = new { applicability = RegisterReading.WordOf[scope.Applicability], reason = EntryLogic.NullIfEmpty(scope.ApplicabilityReason) };
                scope.Applicability = kind;
                scope.ApplicabilityReason = answer.Reason;
                scope.ApplicabilityDecidedAt = decidedAt;
                scope.ApplicabilityDecidedById = person;
                scope.UpdatedAt = decidedAt;
                newVersion = ++scope.Version;
                await auditor.Record(new AuditEntry(ApplicabilitySet, "tenant_obligation", entry.Id, $"{heading.Subject}, {names[orgUnitId]}",
                    summary, Before: before, After: after, Actor: actor), ct);
                if (answer.Applicability == "applies") applied.Add((entry, scope));
            }
            else
            {
                before = new { applicability = RegisterReading.WordOf[entry.Applicability], reason = EntryLogic.NullIfEmpty(entry.ApplicabilityReason) };
                entry.Applicability = kind;
                entry.ApplicabilityReason = answer.Reason;
                entry.ApplicabilityDecidedAt = decidedAt;
                entry.ApplicabilityDecidedById = person;
                entry.UpdatedAt = decidedAt;
                newVersion = ++entry.Version;
                await auditor.Record(new AuditEntry(ApplicabilitySet, "tenant_obligation", entry.Id, heading.Subject,
                    summary, Before: before, After: after, Actor: actor), ct);
                if (answer.Applicability == "applies") applied.Add((entry, null));
            }
            stored.Add(new RegisterApplicability(answer.ObligationId, answer.OrgUnitId, answer.UnitId, answer.Applicability, answer.Reason,
                decidedAt, new NamedRef(person, actor.Label), newVersion));
        }
        await db.SaveChangesAsync(ct);
        if (applied.Count > 0) await duties.ScheduleFirst(applied, decidedAt, actor, ct);
        return stored;
    }

    private async Task<Dictionary<(Guid, Guid), TenantObligationScope>> LockedScopes(IEnumerable<Guid> entryIds, Guid[] entityIds, CancellationToken ct)
    {
        var ids = entryIds.ToArray();
        if (ids.Length == 0 || entityIds.Length == 0) return [];
        await db.Database.ExecuteSqlAsync($"""
            SELECT 1 FROM tenant_obligation_scope WHERE tenant_obligation_id = ANY({ids}) AND org_unit_id = ANY({entityIds}) AND product_id IS NULL FOR UPDATE
            """, ct);
        return await db.TenantObligationScopes.AsTracking()
            .Where(s => ids.Contains(s.TenantObligationId) && entityIds.Contains(s.OrgUnitId) && s.ProductId == null)
            .ToDictionaryAsync(s => (s.TenantObligationId, s.OrgUnitId), ct);
    }

    private async Task<Dictionary<Guid, SoaUnit>> LockedUnits(IReadOnlyList<ApplicabilityAnswer> answers, CancellationToken ct)
    {
        var wanted = answers.Where(a => a.UnitId is not null).ToDictionary(a => a.UnitId!.Value, a => a.ObligationId);
        if (wanted.Count == 0) return [];
        var ids = wanted.Keys.ToArray();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM soa_unit WHERE id = ANY({ids}) FOR UPDATE", ct);
        var units = await db.SoaUnits.AsTracking().Include(u => u.Scope).ThenInclude(s => s.TenantObligation).Include(u => u.Scope).ThenInclude(s => s.OrgUnit)
            .Where(u => ids.Contains(u.Id) && u.RemovedAt == null).ToDictionaryAsync(u => u.Id, ct);
        foreach (var (unitId, obligationId) in wanted)
        {
            if (!units.TryGetValue(unitId, out var unit) || unit.Scope.TenantObligation.ObligationId != obligationId)
                throw Problems.NotFound("That unit is not here.");
            if (unit.Scope.Applicability != RegisterReading.Applies)
                throw Problems.Of("scope_not_applicable", "This unit's legal entity does not follow the standard. Set its conformance to applies first.");
        }
        return units;
    }
}
