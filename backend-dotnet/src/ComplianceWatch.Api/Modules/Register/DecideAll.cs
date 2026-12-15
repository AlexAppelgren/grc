using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// "Decide all" (REG-01, D-42): one answer and one reason for every obligation offered to a
/// legal entity that nobody has answered, set by the worker in chunks through the same door as
/// a single answer, each answer audited. Before every chunk the run checks that the person
/// still holds the permission, is still a member and that the entity still exists; a chunk a
/// refusal stops is retried one obligation at a time, so one bad row refuses only itself.
/// </summary>
public sealed class DecideAll(
    AppDb db, Caller caller, Auditor auditor, RegisterReading reading, CompanyView companies, ApplicabilityLogic applicability,
    EntryLogic entries, RegisterSettings settings, TimeProvider clock)
{
    public const string Started = "register.decide_all_started";
    public const string Stopped = "register.decide_all_stopped";
    private const int RefusalsKept = 20;
    private const string Idle = "idle", Running = "running", Finished = "finished";

    private sealed class RunRow
    {
        public Guid RunId { get; set; }
        public string State { get; set; } = "";
        public string Reason { get; set; } = "";
        public Guid[] Remaining { get; set; } = [];
        public DateTime UpdatedAt { get; set; }
    }

    private static RegisterDecideAll IdleState() => new(Idle, null, null, null, 0, 0, 0, 0, [], null, null, null);

    private async Task Lock(Guid userId, CancellationToken ct) =>
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"register:decide-all:" + userId}))", ct);

    private async Task<RunRow?> Row(Guid userId, CancellationToken ct) =>
        (await db.Database.SqlQuery<RunRow>($"""
            SELECT run_id AS "RunId", state::text AS "State", reason AS "Reason", remaining AS "Remaining", updated_at AS "UpdatedAt"
            FROM register_decide_all_run WHERE user_id = {userId}
            """).ToListAsync(ct)).FirstOrDefault();

    private static RegisterDecideAll StateOf(RunRow row) => JsonSerializer.Deserialize<RegisterDecideAll>(row.State, JsonOptions.Api)!;

    private async Task Save(Guid userId, Guid runId, RegisterDecideAll state, string reason, Guid[] remaining, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(state, JsonOptions.Api);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO register_decide_all_run (user_id, run_id, state, reason, remaining, updated_at)
            VALUES ({userId}, {runId}, {json}::jsonb, {reason}, {remaining}, {state.UpdatedAt ?? clock.GetUtcNow().UtcDateTime})
            ON CONFLICT (user_id) DO UPDATE SET run_id = EXCLUDED.run_id, state = EXCLUDED.state, reason = EXCLUDED.reason,
                remaining = EXCLUDED.remaining, updated_at = EXCLUDED.updated_at
            """, ct);
    }

    /// <summary>The caller's latest run; idle once REGISTER_DECIDE_ALL_KEEP_S have passed since it last moved.</summary>
    public async Task<RegisterDecideAll> Read(CancellationToken ct)
    {
        var row = await Row(caller.RequireUserId(), ct);
        return row is null || row.UpdatedAt.AddSeconds(settings.DecideAllKeepSeconds) < clock.GetUtcNow().UtcDateTime ? IdleState() : StateOf(row);
    }

    public async Task<RegisterDecideAll> Start(RegisterDecideAllBody body, CancellationToken ct)
    {
        if (body.Applicability is not ("applies" or "not_applicable"))
            throw Problems.Invalid("applicability", "invalid", "applicability is applies or not_applicable.");
        if (body.Reason is null || body.Reason.Length is < 1 or > ApplicabilityLogic.ReasonMax)
            throw Problems.Invalid("reason", "length", $"Give a reason of 1 to {ApplicabilityLogic.ReasonMax} characters.");
        if (body.Instrument is { } key && (key.Length is < 1 or > 120 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            throw Problems.Invalid("instrument", "invalid", "instrument is a stable key: letters, digits, hyphens and underscores, at most 120 characters.");
        if (body.ObligationIds is { } picked && (picked.Count == 0 || picked.Distinct().Count() < picked.Count))
            throw Problems.Invalid("obligationIds", "invalid", "Name each obligation once, and at least one.");
        var userId = caller.RequireUserId();
        await Lock(userId, ct);
        var current = await Row(userId, ct);
        if (current is not null && StateOf(current).Status == Running
            && current.UpdatedAt.AddSeconds(settings.DecideAllStaleSeconds) >= clock.GetUtcNow().UtcDateTime)
            throw Problems.Of("decision_running", "Your earlier Decide all is still running. Wait for it to finish.");
        var selected = body.ObligationIds;
        if (selected is not null && selected.Count > settings.DecideAllSelectedMax)
            throw Problems.Of("validation_error", $"Select at most {settings.DecideAllSelectedMax} obligations in one call, or leave the selection out to decide them all.");
        var (company, _, offered) = await companies.OfferedFor(body.OrgUnitId, body.Instrument, ct);
        if (selected is not null && selected.Any(id => !offered.ContainsKey(id)))
            throw Problems.NotFound("That obligation is not offered for this legal entity.");
        var targets = offered.Where(p => p.Value && (selected is null || selected.Contains(p.Key))).Select(p => p.Key).ToArray();
        var now = clock.GetUtcNow().UtcDateTime;
        var state = IdleState() with
        {
            Status = targets.Length > 0 ? Running : Finished, Total = targets.Length, OrgUnitId = company.Id, Instrument = body.Instrument,
            Applicability = body.Applicability, StartedAt = now, UpdatedAt = now,
        };
        var runId = Guid.NewGuid();
        var after = new Dictionary<string, object?>
        {
            ["count"] = targets.Length, ["orgUnitId"] = company.Id.ToString(), ["instrument"] = body.Instrument,
            ["applicability"] = body.Applicability, ["selected"] = selected is not null,
        };
        if (body.ReasonDraftId is { } draftId)
            after["reasonDraft"] = await applicability.ConfirmDraft(draftId, body.Reason, body.OrgUnitId, body.Applicability, ct);
        await auditor.Record(new AuditEntry(Started, "org_unit", company.Id, company.Name, $"Started deciding all {targets.Length} unanswered obligations",
            After: after, Payload: new { userId, runId }), ct);
        await Save(userId, runId, state, targets.Length > 0 ? body.Reason : "", targets, ct);
        return state;
    }

    private static Actor ActorOf(AppUser user) => new(ActorType.User, user.Id, user.Name);

    private async Task<string> CompanyName(Guid companyId, CancellationToken ct) =>
        await db.OrgUnits.Where(u => u.Id == companyId).Select(u => u.Name).FirstOrDefaultAsync(ct) ?? "";

    private async Task Stop(Actor actor, Guid companyId, RegisterDecideAll counts, string why, int left, CancellationToken ct) =>
        await auditor.Record(new AuditEntry(Stopped, "org_unit", companyId, await CompanyName(companyId, ct),
            $"Stopped deciding all unanswered obligations with {left} left",
            After: new Dictionary<string, object?> { ["stopped"] = why, ["set"] = counts.Set, ["skipped"] = counts.Skipped, ["refused"] = counts.Refused, ["left"] = left },
            Actor: actor), ct);

    private async Task<string?> WhyNot(Guid userId, Guid companyId, string reason, CancellationToken ct)
    {
        if (reason.Length == 0) return "reason_expired";
        var membership = await db.Memberships.Where(m => m.UserId == userId && m.DeactivatedAt == null && m.User.DeactivatedAt == null && m.User.Status == "active")
            .Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (membership is null) return "membership_ended";
        var roleIds = db.MembershipRoles.Where(mr => mr.MembershipId == membership).Select(mr => mr.RoleId);
        var held = await db.TenantRoles.Where(r => r.Active && roleIds.Contains(r.Id)).Select(r => r.Permissions).ToListAsync(ct);
        if (!held.Any(p => p.Contains(Permissions.ApplicabilityApprove))) return "permission_revoked";
        return await db.OrgUnits.AnyAsync(u => u.Id == companyId && u.Kind == "legal_entity" && u.Active, ct) ? null : "company_gone";
    }

    /// <summary>
    /// One chunk of a run, in the caller's transaction: up to REGISTER_BULK_MAX obligations
    /// answered and the progress written. Returns how many are left, 0 when the run is over.
    /// </summary>
    public async Task<int> Chunk(Guid userId, Guid runId, int lastLeft, CancellationToken ct)
    {
        await Lock(userId, ct);
        var row = await Row(userId, ct);
        var user = await db.AppUsers.FirstAsync(u => u.Id == userId, ct);
        reading.Reader = userId;
        if (row is null) return 0;
        if (row.RunId != runId)
        {
            await Stop(ActorOf(user), StateOf(row).OrgUnitId ?? Guid.Empty, IdleState(), "replaced", lastLeft, ct);
            return 0;
        }
        var state = StateOf(row);
        if (state.Status == Finished) return 0;
        var company = state.OrgUnitId!.Value;
        var remaining = row.Remaining;
        var why = await WhyNot(userId, company, row.Reason, ct);
        Guid[] rest = [];
        if (why is null)
        {
            var outcome = await Decide(ActorOf(user), company, state.Applicability!, row.Reason, [.. remaining.Take(settings.BulkMax)], ct);
            state = await Tally(state, outcome, ct);
            rest = remaining[Math.Min(settings.BulkMax, remaining.Length)..];
        }
        else
        {
            await Stop(ActorOf(user), company, state, why, remaining.Length, ct);
        }
        state = state with { Stopped = why, Status = rest.Length > 0 ? Running : Finished, UpdatedAt = clock.GetUtcNow().UtcDateTime };
        await Save(userId, runId, state, rest.Length > 0 ? row.Reason : "", rest, ct);
        return rest.Length;
    }

    /// <summary>Ends a run whose chunk failed: what was committed stands, the rest is left, and the stop is audited.</summary>
    public async Task Fail(Guid userId, Guid runId, CancellationToken ct)
    {
        await Lock(userId, ct);
        var row = await Row(userId, ct);
        if (row is null || row.RunId != runId) return;
        var state = StateOf(row);
        if (state.Status == Finished) return;
        state = state with { Status = Finished, Stopped = "failed", UpdatedAt = clock.GetUtcNow().UtcDateTime };
        await Save(userId, runId, state, "", [], ct);
        var user = await db.AppUsers.FirstAsync(u => u.Id == userId, ct);
        await Stop(ActorOf(user), state.OrgUnitId!.Value, state, "failed", state.Total - state.Set - state.Skipped - state.Refused, ct);
    }

    private sealed record Outcome(int Stored, int Skipped, List<(Guid Id, string Code, string Detail)> Refused);

    /// <summary>The chunk in a savepoint; refused as a whole, it is retried one obligation at a time.</summary>
    private async Task<Outcome> Decide(Actor actor, Guid company, string word, string reason, Guid[] ids, CancellationToken ct)
    {
        var savepoint = $"decide_{Guid.NewGuid():N}";
        var tx = db.Database.CurrentTransaction!;
        await tx.CreateSavepointAsync(savepoint, ct);
        try
        {
            var outcome = await ThroughTheDoor(actor, company, word, reason, ids, ct);
            await tx.ReleaseSavepointAsync(savepoint, ct);
            return outcome;
        }
        catch (ProblemException refusal)
        {
            await tx.RollbackToSavepointAsync(savepoint, ct);
            db.ChangeTracker.Clear();
            if (ids.Length == 1) return new Outcome(0, 0, [(ids[0], refusal.Code, refusal.Detail)]);
        }
        var outcomes = new List<Outcome>();
        foreach (var id in ids) outcomes.Add(await Decide(actor, company, word, reason, [id], ct));
        return new Outcome(outcomes.Sum(o => o.Stored), outcomes.Sum(o => o.Skipped), [.. outcomes.SelectMany(o => o.Refused)]);
    }

    private async Task<Outcome> ThroughTheDoor(Actor actor, Guid company, string word, string reason, Guid[] ids, CancellationToken ct)
    {
        var entities = await reading.LegalEntities(ct);
        var targets = (await reading.Offers(entities, ct, ids: ids)).Where(o => o.Spanned.Contains(company)).ToDictionary(o => o.ObligationId, o => o.Target(company));
        var headings = await reading.Headings(targets.Keys, ct);
        var rows = await entries.EnsureEntries(headings, ct, actor);
        var entryIds = rows.Values.Select(e => e.Id).ToList();
        var scopes = await db.TenantObligationScopes.Where(s => entryIds.Contains(s.TenantObligationId) && s.OrgUnitId == company && s.ProductId == null)
            .ToDictionaryAsync(s => s.TenantObligationId, ct);
        var answers = new List<ApplicabilityAnswer>();
        var skipped = 0;
        var refused = new List<(Guid, string, string)>();
        foreach (var id in ids)
        {
            if (!targets.TryGetValue(id, out var target))
            {
                refused.Add((id, "not_found", "This obligation is no longer offered for this legal entity."));
                continue;
            }
            var entry = rows.GetValueOrDefault(id);
            var decidedBy = target is null ? entry?.ApplicabilityDecidedById : entry is null ? null : scopes.GetValueOrDefault(entry.Id)?.ApplicabilityDecidedById;
            if (decidedBy is not null) skipped++;
            else answers.Add(new ApplicabilityAnswer(id, target, null, word, reason));
        }
        if (answers.Count > 0) await applicability.Store(answers, null, actor, ct);
        return new Outcome(answers.Count, skipped, refused);
    }

    private async Task<RegisterDecideAll> Tally(RegisterDecideAll state, Outcome outcome, CancellationToken ct)
    {
        var kept = outcome.Refused.Take(Math.Max(RefusalsKept - state.Refusals.Count, 0)).ToList();
        var headings = await reading.Headings(kept.Select(r => r.Id), ct);
        return state with
        {
            Set = state.Set + outcome.Stored, Skipped = state.Skipped + outcome.Skipped, Refused = state.Refused + outcome.Refused.Count,
            Refusals = [.. state.Refusals, .. kept.Select(r => new RegisterDecideAllRefusal(r.Id, headings.GetValueOrDefault(r.Id)?.Title ?? "", r.Code, r.Detail))],
        };
    }
}

/// <summary>Runs a started Decide all to its end, one chunk per transaction, so progress shows as it goes.</summary>
public sealed class DecideAllRunner(IServiceScopeFactory scopes, ILogger<DecideAllRunner> log) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [DecideAll.Started];

    private sealed record Started(Guid UserId, Guid RunId);

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var run = JsonSerializer.Deserialize<Started>(evt.Payload, JsonOptions.Api)!;
        var left = 0;
        while (true)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var logic = scope.ServiceProvider.GetRequiredService<DecideAll>();
                left = await db.InTransaction(() => logic.Chunk(run.UserId, run.RunId, left, ct), ct);
                if (left == 0) return;
            }
            // A timeout is a failure of the run like any other. Only the host stopping leaves it for the next delivery.
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Decide all run {RunId} failed with {Error}", run.RunId, e.GetType().Name);
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var logic = scope.ServiceProvider.GetRequiredService<DecideAll>();
                await db.InTransaction(() => logic.Fail(run.UserId, run.RunId, ct), ct);
                return;
            }
        }
    }
}
