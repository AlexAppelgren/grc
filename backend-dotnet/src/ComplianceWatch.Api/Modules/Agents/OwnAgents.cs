using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

// The organisation's own agents (tenant_agents.py, control.py, budget.py, runs_read.py; AGT-04,
// AGT-06): added from a tenant-scoped definition, switched on once the monthly cap is set, given
// a cadence and a keys-only scope, paused, resumed, run now and stopped. One of the library
// team's agents is refused by the fence before any write, naming agent_definitions.manage (the
// database refuses it too). Plan limits are settings (AGENT_MIN_CADENCE, AGENTS_PER_TENANT_MAX).
public sealed class OwnAgentsLogic(AppDb db, Caller caller, Auditor auditor, AgentsCore core, AgentsSettings settings)
{
    public const string RetiredForBanks = "tenant-source-watch";
    private static readonly string[] WeekdayCadences = ["weekly", "monthly"];

    // ------------------------------------------------------------------ reads

    private IQueryable<TenantAgent> Agents() => db.TenantAgents.Include(a => a.Agent).Include(a => a.PausedBy);

    private static TenantAgentOut Out(TenantAgent a) => new(a.Id, a.Agent.Key, a.Enabled, a.Cadence, a.RunWeekday, a.RunHour, a.NextRunAt,
        AgentsCore.ReadScope(a.Scope), a.PausedAt, a.PausedBy is null ? null : new NamedRef(a.PausedBy.Id, a.PausedBy.Name), a.UpdatedAt);

    private async Task<TenantAgentOut> Read(Guid id, CancellationToken ct) => Out(await Agents().SingleAsync(a => a.Id == id, ct));

    public async Task<TenantAgentPage> List((int Limit, int Offset) page, CancellationToken ct)
    {
        var query = Agents().OrderBy(a => a.Agent.Key);
        var rows = await query.Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var ids = rows.Select(a => a.Id).ToArray();
        var recentIds = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM (
                SELECT id, row_number() OVER (PARTITION BY tenant_agent_id ORDER BY started_at DESC, id DESC) AS n
                FROM agent_run WHERE tenant_agent_id = ANY({ids})) AS ranked
            WHERE n <= {settings.RecentRuns}
            """).ToListAsync(ct);
        var recent = (await AgentsCore.Rows(db.AgentRuns.Where(r => recentIds.Contains(r.Id))).ToListAsync(ct))
            .OrderByDescending(r => r.Run.StartedAt).ThenByDescending(r => r.Run.Id)
            .ToLookup(r => r.Run.TenantAgentId!.Value, r => AgentsCore.Item(r));
        var items = rows.Select(a =>
        {
            var o = Out(a);
            return new TenantAgentRow(o.Id, o.Agent, o.Enabled, o.Cadence, o.RunWeekday, o.RunHour, o.NextRunAt, o.Scope, o.PausedAt, o.PausedBy, o.UpdatedAt, recent[a.Id].ToList());
        }).ToList();
        return new TenantAgentPage(items, await db.TenantAgents.CountAsync(ct));
    }

    /// <summary>`GET /agent-runs`: the organisation's own runs, newest first; `tenantAgentId` and `mine` only narrow.</summary>
    public async Task<AgentRunListPage> Runs(Guid? tenantAgentId, bool mine, (int Limit, int Offset) page, CancellationToken ct)
    {
        var query = db.AgentRuns.Where(r => r.TenantAgentId != null);
        if (tenantAgentId is { } id) query = query.Where(r => r.TenantAgentId == id);
        if (mine) query = query.Where(r => r.RequestedById == caller.UserId);
        var rows = await AgentsCore.Rows(query.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id).Skip(page.Offset).Take(page.Limit)).ToListAsync(ct);
        return new AgentRunListPage(rows.Select(r => AgentsCore.Item(r)).ToList(), await query.CountAsync(ct));
    }

    // ------------------------------------------------------------------ add and change

    public async Task<TenantAgentOut> Create(TenantAgentInput body, CancellationToken ct)
    {
        if (body.Agent is null || body.Agent.Length is 0 or > 80) throw Problems.Invalid("agent", "length", "agent is between 1 and 80 characters.");
        var definition = await db.Agents.FirstOrDefaultAsync(a => a.Key == body.Agent, ct)
                         ?? throw Problems.Of("unknown_key", "No agent definition has that key.");
        AgentsCore.RefusePlatformAgent(definition);
        if (definition.Key == RetiredForBanks)
            throw Problems.Of("definition_retired", "This kind of agent is retired: add scope-researcher, which watches the sources and topics you pick and researches your scope items.");
        CheckCadence(body.Cadence);
        CheckSchedule(body.RunWeekday, body.RunHour);
        var scope = await CheckScope(body.Scope ?? new TenantAgentScope(), ct);
        await core.Lock("tenant_agent", ct);
        if (await db.TenantAgents.CountAsync(ct) >= settings.AgentsMax)
            throw Problems.Of("above_plan_limit", $"The plan allows {settings.AgentsMax} agents of the organisation's own.");
        if (await db.TenantAgents.AnyAsync(a => a.AgentId == definition.Id, ct))
            throw Problems.Of("duplicate_key", "The organisation has already added this agent.");
        var userId = caller.RequireUserId();
        var agent = new TenantAgent
        {
            Id = Guid.CreateVersion7(), AgentId = definition.Id, Enabled = false, Cadence = body.Cadence, RunWeekday = (short?)body.RunWeekday,
            RunHour = (short?)body.RunHour, Scope = JsonSerializer.Serialize(scope, JsonOptions.Api), PauseReason = "", UpdatedAt = core.Now, UpdatedById = userId,
        };
        Schedule(agent);
        db.TenantAgents.Add(agent);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agents.tenant_agent_added", "tenant_agent", agent.Id, definition.Key, $"Added the agent {definition.Key}.",
            After: AgentsCore.State(agent, definition.Key)), ct);
        return await Read(agent.Id, ct);
    }

    /// <summary>`PATCH /agents/{id}`: the settings the body sends, then its `paused`, each with its own audit row.</summary>
    public async Task<TenantAgentOut> Update(Guid id, JsonElement raw, CancellationToken ct)
    {
        if (raw.ValueKind != JsonValueKind.Object) throw Problems.Invalid("body", "invalid", "Send a JSON object.");
        TenantAgentUpdate body;
        try
        {
            body = raw.Deserialize<TenantAgentUpdate>(JsonOptions.Api) ?? new TenantAgentUpdate();
        }
        catch (JsonException)
        {
            throw Problems.BadBody();
        }
        var sent = raw.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var agent = await Own(id, true, ct);
        if (body.Paused is null || sent.Except(["paused"]).Any()) await ChangeSettings(agent, body, sent, ct);
        if (body.Paused is true) await core.Pause(agent, agent.Agent.Key, AgentsCore.PausedByPerson, await core.Person(caller.RequireUserId(), ct), ct);
        if (body.Paused is false) await Resume(agent, ct);
        return await Read(agent.Id, ct);
    }

    private async Task ChangeSettings(TenantAgent agent, TenantAgentUpdate body, HashSet<string> sent, CancellationToken ct)
    {
        var before = AgentsCore.State(agent, agent.Agent.Key);
        if (body.Cadence is { } cadence)
        {
            CheckCadence(cadence);
            agent.Cadence = cadence;
        }
        if (body.Scope is { } scope) agent.Scope = JsonSerializer.Serialize(await CheckScope(scope, ct), JsonOptions.Api);
        CheckSchedule(body.RunWeekday, body.RunHour);
        if (sent.Contains("runWeekday")) agent.RunWeekday = (short?)body.RunWeekday;
        if (sent.Contains("runHour")) agent.RunHour = (short?)body.RunHour;
        if (body.Enabled is { } enabled)
        {
            if (enabled && !agent.Enabled && !await db.TenantAgentBudgets.AnyAsync(ct))
                throw Problems.Of("budget_cap_required", "Set the monthly cap before switching an agent on.");
            agent.Enabled = enabled;
        }
        Schedule(agent);
        agent.NextRunAt = core.NextRunAt(agent, await core.Organisation(ct));
        agent.UpdatedById = caller.RequireUserId();
        agent.UpdatedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agents.tenant_agent_changed", "tenant_agent", agent.Id, agent.Agent.Key, $"Changed the agent {agent.Agent.Key}.",
            Before: before, After: AgentsCore.State(agent, agent.Agent.Key)), ct);
    }

    private async Task Resume(TenantAgent agent, CancellationToken ct)
    {
        if (agent.PausedAt is null) return;
        var before = (Dictionary<string, object?>)AgentsCore.State(agent, agent.Agent.Key);
        before["pauseReason"] = agent.PauseReason;
        agent.PausedAt = null;
        agent.PausedById = null;
        agent.PauseReason = "";
        agent.NextRunAt = core.NextRunAt(agent, await core.Organisation(ct));
        agent.UpdatedById = caller.RequireUserId();
        agent.UpdatedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agents.tenant_agent_resumed", "tenant_agent", agent.Id, agent.Agent.Key, $"Resumed the agent {agent.Agent.Key}.",
            Before: before, After: AgentsCore.State(agent, agent.Agent.Key)), ct);
    }

    // ------------------------------------------------------------------ run now and stop

    public async Task<AgentRunListItem> RunNow(Guid id, CancellationToken ct)
    {
        var agent = await Own(id, false, ct);
        RefuseStopped(agent);
        var run = await core.OpenOwnRun(agent, "manual", await core.Person(caller.RequireUserId(), ct), ct)
                  ?? throw new InvalidOperationException("a run a person asked for either opens or is refused");
        return await core.Item(run.Id, ct);
    }

    public async Task<AgentRunListItem> Interrupt(Guid runId, CancellationToken ct)
    {
        var found = await db.AgentRuns.Include(r => r.Agent).FirstOrDefaultAsync(r => r.Id == runId, ct) ?? throw Problems.NotFound();
        if (found.TenantAgentId is null) throw AgentsCore.PlatformRefused();
        AgentsCore.RefusePlatformAgent(found.Agent);
        var run = await db.AgentRuns.FromSql($"SELECT * FROM agent_run WHERE id = {runId} FOR UPDATE").AsTracking().SingleAsync(ct);
        if (run.Status != "running") throw new ProblemException(409, "run_finished", "The run had already finished, so nothing was stopped.");
        await core.Stop(run, found.Agent.Key, await core.Person(caller.RequireUserId(), ct), AgentsCore.PausedByPerson, ct);
        return await core.Item(run.Id, ct);
    }

    /// <summary>A switched-off or paused agent starts no run, whoever asks.</summary>
    public static void RefuseStopped(TenantAgent agent)
    {
        if (!agent.Enabled) throw new ProblemException(409, "agent_disabled", "The agent is switched off. Switch it on first.");
        if (agent.PausedAt is not null) throw new ProblemException(409, "agent_paused", "The agent is paused. Resume it first.");
    }

    /// <summary>The organisation's own agent (404 when there is none), fenced before return.</summary>
    public async Task<TenantAgent> Own(Guid id, bool lockRow, CancellationToken ct)
    {
        if (lockRow && !await db.TenantAgents.FromSql($"SELECT * FROM tenant_agent WHERE id = {id} FOR UPDATE").AnyAsync(ct)) throw Problems.NotFound();
        var agent = await db.TenantAgents.AsTracking().Include(a => a.Agent).FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw Problems.NotFound();
        AgentsCore.RefusePlatformAgent(agent.Agent);
        return agent;
    }

    // ------------------------------------------------------------------ the monthly cap

    public async Task<AgentBudget> Budget(CancellationToken ct) =>
        new(AgentsCore.Money2Or(await core.Cap(ct)), "EUR", AgentsCore.Money2(await core.Spend(ct)));

    public async Task<AgentBudget> PutBudget(AgentBudgetInput body, CancellationToken ct)
    {
        if (!IsAmount(body.MonthlyCap))
            throw Problems.Invalid("monthlyCap", "invalid", "monthlyCap is at least 0, with at most two decimals and eight digits before the point.");
        await core.Lock("tenant_agent_budget", ct);
        var row = await db.TenantAgentBudgets.AsTracking().OrderBy(b => b.Id).FirstOrDefaultAsync(ct);
        object? before = row is null ? null : new { monthlyCap = AgentsCore.Money2(row.MonthlyCap), currency = row.Currency };
        if (row is null)
        {
            row = new TenantAgentBudget { Id = Guid.CreateVersion7(), Currency = "EUR" };
            db.TenantAgentBudgets.Add(row);
        }
        row.MonthlyCap = body.MonthlyCap;
        row.UpdatedById = caller.RequireUserId();
        row.UpdatedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agents.budget_set", "tenant_agent_budget", row.Id, "monthly cap", "Set the monthly cap on the organisation's own agents.",
            Before: before, After: new { monthlyCap = AgentsCore.Money2(row.MonthlyCap), currency = row.Currency }), ct);
        if (await core.AtCap(ct))
            foreach (var agent in await db.TenantAgents.AsTracking().Include(a => a.Agent).Where(a => a.Enabled && a.PausedAt == null).ToListAsync(ct))
                await core.Pause(agent, agent.Agent.Key, AgentsCore.CapReason, null, ct);
        return await Budget(ct);
    }

    // ------------------------------------------------------------------ checks

    public static bool IsAmount(decimal value) => value >= 0 && value == decimal.Round(value, 2) && value < 100_000_000m;

    private void CheckCadence(string cadence)
    {
        var index = Array.IndexOf(AgentsSettings.Cadences, cadence);
        if (index < 0) throw Problems.Invalid("cadence", "invalid", "cadence is daily, weekly, monthly or manual.");
        if (index < Array.IndexOf(AgentsSettings.Cadences, settings.MinCadence))
            throw Problems.Of("above_plan_limit", $"The plan allows a cadence of {settings.MinCadence} at most; {cadence} runs more often.");
    }

    private static void CheckSchedule(int? weekday, int? hour)
    {
        if (weekday is < 1 or > 7) throw Problems.Invalid("runWeekday", "range", "runWeekday is between 1 (Monday) and 7 (Sunday).");
        if (hour is < 0 or > 23) throw Problems.Invalid("runHour", "range", "runHour is between 0 and 23.");
    }

    /// <summary>Keys only, each an active row (AGT-02): an unknown or retired key is 422 `unknown_key` naming the valid keys.</summary>
    private async Task<TenantAgentScope> CheckScope(TenantAgentScope scope, CancellationToken ct)
    {
        var jurisdictions = scope.Jurisdictions ?? [];
        var terms = (scope.Terms ?? []).Distinct().ToList();
        if (jurisdictions.Count > 100 || terms.Count > 100) throw Problems.Invalid("scope", "length", "A scope names at most 100 jurisdictions and 100 terms.");
        await ResolveJurisdictions(db, jurisdictions, ct);
        var known = await db.TaxonomyTerms.Where(t => terms.Contains(t.Key) && t.Active).Select(t => t.Key).ToListAsync(ct);
        var unknown = terms.Except(known).ToList();
        if (unknown.Count > 0)
        {
            var valid = await db.TaxonomyTerms.Where(t => t.Active).OrderBy(t => t.Key).Select(t => t.Key).Distinct().ToListAsync(ct);
            throw Problems.Of("unknown_key", $"Not a taxonomy term key: {string.Join(", ", unknown)}. Valid keys: {string.Join(", ", valid)}.");
        }
        return new TenantAgentScope(jurisdictions.ToList(), scope.Terms?.ToList() ?? []);
    }

    public static async Task<List<string>> ResolveJurisdictions(AppDb db, IEnumerable<string> keys, CancellationToken ct)
    {
        var wanted = keys.Distinct().ToList();
        var found = await db.Jurisdictions.Where(j => wanted.Contains(j.Key) && j.Active).Select(j => j.Key).ToListAsync(ct);
        var unknown = wanted.Except(found).ToList();
        if (unknown.Count > 0)
        {
            var valid = await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).Select(j => j.Key).ToListAsync(ct);
            throw Problems.Of("unknown_key", $"Not a jurisdiction key: {string.Join(", ", unknown)}. Valid keys: {string.Join(", ", valid)}.");
        }
        return wanted;
    }

    /// <summary>The run day and hour as the cadence reads them: none for manual, no day for daily, defaults where unnamed.</summary>
    private void Schedule(TenantAgent agent)
    {
        if (agent.Cadence == "manual")
        {
            agent.RunWeekday = agent.RunHour = null;
            return;
        }
        agent.RunHour ??= (short)settings.DefaultRunHour;
        agent.RunWeekday = WeekdayCadences.Contains(agent.Cadence) ? agent.RunWeekday ?? 1 : null;
    }
}
