using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using ComplianceWatch.Platform;

namespace ComplianceWatch.Modules.Agents;

// The app is the scheduler of record (tasks.py; AGT-03, AGT-04, AGT-06): the worker starts every
// scheduled run through the one opener, which records the run and its audit row before Agent
// Runtime is asked and closes it as failed when the runtime cannot start it. The agents then
// call back with their Google ID token. Each beat first closes the runs that never reported back.
// Every agent is opened in a transaction of its own, so one refusal never undoes another's run.

/// <summary>The library team's beat: each active scheduled agent due in its UTC calendar period, longest-waiting first,
/// at most AGENT_RUNS_PER_BEAT a beat; one over its monthly budget is skipped with an audit row, once in its period.</summary>
public sealed class PlatformAgentsBeat(AppDb db, AgentsCore core, AgentsSettings settings) : IScheduledJob
{
    public string Name => "agents.platform_beat";
    public TimeSpan Every => TimeSpan.FromMinutes(settings.BeatMinutes);

    public async Task Run(CancellationToken ct)
    {
        await db.InTransaction(() => core.CloseOverdue(ct), ct);
        var now = core.Now;
        var agents = await db.Agents.Where(a => a.Scope == "platform" && a.Active && a.DefaultCadence != "manual")
            .Select(a => new { a.Id, a.Key, a.DefaultCadence, Last = db.AgentRuns.Where(r => r.AgentId == a.Id && r.TenantAgentId == null && r.Trigger == "schedule").Max(r => (DateTime?)r.StartedAt) })
            .ToListAsync(ct);
        var due = agents.Where(a => a.Last is null || a.Last < PeriodStart(a.DefaultCadence, now))
            .OrderBy(a => a.Last ?? DateTime.MinValue).ThenBy(a => a.Key, StringComparer.Ordinal).Take(settings.RunsPerBeat);
        foreach (var candidate in due)
        {
            var refused = await Attempt(db, () => db.InTransaction(async () =>
            {
                if (!await core.TryLock($"agent_beat:{candidate.Id}", ct)) return;
                var start = PeriodStart(candidate.DefaultCadence, now);
                if (await db.AgentRuns.AnyAsync(r => r.AgentId == candidate.Id && r.TenantAgentId == null && r.Trigger == "schedule" && r.StartedAt >= start, ct)) return;
                var agent = await db.Agents.SingleAsync(a => a.Id == candidate.Id, ct);
                await core.OpenPlatformRun(agent, "schedule", AgentsCore.Scheduler, null, null, ct);
            }, ct));
            if (refused is not null)
                await db.InTransaction(async () => await core.Skipped(await db.Agents.SingleAsync(a => a.Id == candidate.Id, ct), refused.Code, null, ct,
                    since: PeriodStart(candidate.DefaultCadence, now)), ct);
        }
    }

    /// <summary>The start of the UTC calendar period a cadence runs once in: the day, the ISO week (Monday) or the month.</summary>
    public static DateTime PeriodStart(string cadence, DateTime now)
    {
        var today = now.Date;
        return cadence switch
        {
            "daily" => today,
            "weekly" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
            _ => new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc),
        };
    }

    /// <summary>Run <paramref name="work"/>; a refusal is answered rather than thrown, with what it tracked forgotten.</summary>
    public static async Task<ProblemException?> Attempt(AppDb db, Func<Task> work)
    {
        try
        {
            await work();
            return null;
        }
        catch (ProblemException refused)
        {
            db.ChangeTracker.Clear();
            return refused;
        }
    }
}

/// <summary>The organisation's beat: its own agents that are on, not paused and due, each moved to its next slot before its run
/// opens, so a slot is taken once whatever happens to the run. The AI switch and the cap skip or pause inside the opener.</summary>
public sealed class OwnAgentsBeat(AppDb db, AgentsCore core, AgentsSettings settings) : IScheduledJob
{
    public string Name => "agents.own_beat";
    public TimeSpan Every => TimeSpan.FromMinutes(settings.BeatMinutes);

    public async Task Run(CancellationToken ct)
    {
        await db.InTransaction(() => core.CloseOverdue(ct), ct);
        var now = core.Now;
        var due = await db.TenantAgents.Where(a => a.Enabled && a.PausedAt == null && a.NextRunAt <= now)
            .OrderBy(a => a.NextRunAt).ThenBy(a => a.Id).Select(a => new { a.Id, a.NextRunAt }).ToListAsync(ct);
        foreach (var (id, slot) in due.Select(a => (a.Id, a.NextRunAt)))
        {
            var refused = await PlatformAgentsBeat.Attempt(db, () => db.InTransaction(async () =>
            {
                var locked = await db.TenantAgents.FromSql($"SELECT * FROM tenant_agent WHERE id = {id} AND enabled AND paused_at IS NULL AND next_run_at <= {now} FOR UPDATE SKIP LOCKED").AnyAsync(ct);
                if (!locked) return;
                var agent = await db.TenantAgents.AsTracking().Include(a => a.Agent).SingleAsync(a => a.Id == id, ct);
                agent.NextRunAt = core.NextRunAt(agent, await core.Organisation(ct));
                agent.UpdatedAt = core.Now;
                await db.SaveChangesAsync(ct);
                await core.OpenOwnRun(agent, "schedule", null, ct);
            }, ct));
            // The refusal took the move to the next slot back with it, so the next beat finds the same slot: audited once for it.
            if (refused is not null)
                await db.InTransaction(async () => await core.Skipped(await db.TenantAgents.Where(a => a.Id == id).Select(a => a.Agent).SingleAsync(ct), refused.Code,
                    new { tenantAgent = id }, ct, since: slot), ct);
        }
    }
}

/// <summary>An approved scope item opens research by the organisation's own scope-researcher (scope_research.py; OWN-02, AGT-05):
/// one scope_item request and its run, asked for by the approver, once per item. With no such agent on, AI off or the cap reached
/// it opens nothing and audits `scope_item.research_waiting`. Audit rows carry ids, keys and flags, never typed text.</summary>
public sealed class ScopeItemResearch(AppDb db, Auditor auditor, AgentsCore core, ILogger<ScopeItemResearch> log) : IOutboxHandler
{
    public const string Topic = "scope_item.added";
    public const string Researcher = "scope-researcher";
    private static readonly Actor Self = Actor.System("scope research");

    public IReadOnlyCollection<string> Topics => [Topic];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        Guid itemId;
        try
        {
            using var payload = JsonDocument.Parse(evt.Payload);
            itemId = payload.RootElement.GetProperty("scopeItemId").GetGuid();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            log.LogWarning("scope_item.added named no scope item ({OutboxEventId})", evt.Id);
            return;
        }
        var item = await db.ScopeItems.FirstOrDefaultAsync(s => s.Id == itemId, ct);
        if (item is null || item.Status != "in_scope" || await db.ResearchRequests.AnyAsync(r => r.ScopeItemId == item.Id, ct)) return;
        var agent = await db.TenantAgents.AsTracking().Include(a => a.Agent)
            .FirstOrDefaultAsync(a => a.Agent.Key == Researcher && a.Enabled && a.PausedAt == null, ct);
        var reason = agent is null ? "no_tenant_agent"
            : !(await core.Organisation(ct)).AiEnabled ? "feature_off"
            : await core.AtCap(ct) ? "budget_cap_reached"
            : null;
        AgentsCore.Pinned? pinned = null;
        if (reason is null && agent is not null)
        {
            try
            {
                pinned = await core.Pin(agent.Agent, ct);
            }
            catch (ProblemException refused)
            {
                reason = refused.Code;
            }
        }
        if (reason is not null || agent is null || pinned is null)
        {
            await auditor.Record(new AuditEntry("scope_item.research_waiting", "scope_item", item.Id, item.Key,
                $"Research of scope item {item.Key} waits for the organisation's own agent: {reason}.",
                After: new { scopeItem = item.Key, reason }, Actor: Self), ct);
            return;
        }
        var approverId = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.ActorId).SingleAsync(ct)
                         ?? throw new InvalidOperationException("a scope item is approved by a person");
        var approver = await core.Person(approverId, ct);
        var request = new ResearchRequest
        {
            Id = Guid.CreateVersion7(), TenantAgentId = agent.Id, RequestedById = approver.Id, Kind = "scope_item", ScopeItemId = item.Id,
            Topic = "", Url = "", FetchedText = "", ResultSummary = "", Status = "queued", CreatedAt = core.Now,
            RiskFlags = ContentScreen.ScreenAll([item.Name, item.OfficialReference, item.SourceUrl]),
        };
        db.ResearchRequests.Add(request);
        await db.SaveChangesAsync(ct);
        var run = await core.Open(new AgentsCore.OpenRequest(pinned, "request", AgentsCore.UserActor(approver), agent, approver.Id,
            core.RunBudgetLimit, Research: request), ct);
        await db.ResearchRequests.Where(r => r.Id == request.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, run.Status == "running" ? "running" : "failed"), ct);
        await auditor.Record(new AuditEntry("research_request.created", "research_request", request.Id, agent.Agent.Key,
            $"Scope item {item.Key} opened research by {agent.Agent.Key}.",
            After: new { kind = request.Kind, tenantAgent = agent.Id, scopeItem = item.Key, run = run.Id, riskFlags = request.RiskFlags }, Actor: Self), ct);
    }
}
