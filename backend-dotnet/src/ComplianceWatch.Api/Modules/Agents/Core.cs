using System.Globalization;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

// The mechanics every agents rule shares (opener.py, budget.py, scope.py, the fences of
// platform.py and the schedule of tenant_agents.py). SEB has one organisation: a run of one of
// the organisation's own agents is a run with a tenant_agent; a run without one is the library
// team's (the "platform run"), which no own-agent control ever steers.
public sealed class AgentsCore(AppDb db, Auditor auditor, AgentsSettings settings, TimeProvider clock, IAgentRunner runner, ILogger<AgentsCore> log)
{
    public static readonly Actor Scheduler = Actor.System("agent scheduler");
    public static readonly Actor Runner = Actor.System("agent_runner");
    public const string CapReason = "budget_cap";
    public const string PausedByPerson = "person";
    public const string StartFailed = "The runner could not start this run.";
    public const string Overdue = "The run did not report back in time, so it was closed as failed.";
    private const string NoModel = "none";
    private static readonly JsonSerializerOptions Json = JsonOptions.Api;

    public DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ------------------------------------------------------------------ the organisation

    public Task<Data.Entities.Organisation> Organisation(CancellationToken ct) => db.Organisations.OrderBy(o => o.Id).FirstAsync(ct);

    public static TimeZoneInfo Zone(Data.Entities.Organisation org) => TimeZoneInfo.FindSystemTimeZoneById(org.Timezone);

    public DateOnly Today(Data.Entities.Organisation org) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, Zone(org)));

    /// <summary>422 `feature_off` when the organisation switched its AI features off.</summary>
    public async Task EnsureAiEnabled(CancellationToken ct)
    {
        if (!(await Organisation(ct)).AiEnabled)
            throw Problems.Of("feature_off", "Your organisation has switched its AI features off.");
    }

    public async Task Lock(string key, CancellationToken ct) =>
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))", ct);

    public async Task<bool> TryLock(string key, CancellationToken ct) =>
        await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtext({key})) AS \"Value\"").SingleAsync(ct);

    public async Task<(Guid Id, string Name)> Person(Guid userId, CancellationToken ct) =>
        await db.AppUsers.Where(u => u.Id == userId).Select(u => new ValueTuple<Guid, string>(u.Id, u.Name)).SingleAsync(ct);

    public static Actor UserActor((Guid Id, string Name) person) => new(ActorType.User, person.Id, person.Name);

    // ------------------------------------------------------------------ fences

    public static ProblemException PlatformRefused() =>
        new(403, "permission_denied", "Only the library team changes its own agents.") { RequiredPermission = Permissions.AgentDefinitionsManage };

    /// <summary>The organisation steers only a definition it may add as its own; anything else is the console's.</summary>
    public static void RefusePlatformAgent(Agent agent)
    {
        if (agent.Scope != "tenant" || !agent.TenantConfigurable) throw PlatformRefused();
    }

    // ------------------------------------------------------------------ runs read

    public sealed record RunRow(AgentRun Run, string AgentKey, int? VersionNo, Guid? RequesterId, string? RequesterName);

    public static IQueryable<RunRow> Rows(IQueryable<AgentRun> runs) => runs.Select(r => new RunRow(
        r, r.Agent.Key, r.AgentVersion == null ? null : r.AgentVersion.VersionNumber,
        r.RequestedById, r.RequestedBy == null ? null : r.RequestedBy.Name));

    public static AgentRunStats Stats(string json) =>
        string.IsNullOrWhiteSpace(json) ? new AgentRunStats() : JsonSerializer.Deserialize<AgentRunStats>(json, Json) ?? new AgentRunStats();

    public static string StatsJson(AgentRunStats stats) => JsonSerializer.Serialize(stats, Json);

    public static string? Money(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);

    public static string Money2(decimal value) => decimal.Round(value, 2, MidpointRounding.ToEven).ToString("0.00", CultureInfo.InvariantCulture);

    public static AgentRunListItem Item(RunRow row, AgentRunStats? stats = null)
    {
        var r = row.Run;
        return new AgentRunListItem(r.Id, row.AgentKey, r.StartedAt, r.FinishedAt, r.Status, r.Model, r.PipelineVersion,
            stats ?? Stats(r.Stats), Blank(r.OutputRef), Blank(r.Error), r.TenantAgentId, row.VersionNo, r.Trigger,
            row.RequesterId is { } id ? new NamedRef(id, row.RequesterName ?? "") : null, Money(r.Cost), r.InterruptedAt);
    }

    public async Task<AgentRunListItem> Item(Guid runId, CancellationToken ct) =>
        Item(await Rows(db.AgentRuns.Where(r => r.Id == runId)).SingleAsync(ct));

    public static string? Money2Or(decimal? value) => value is { } v ? Money2(v) : null;

    public static string? Blank(string value) => value.Length == 0 ? null : value;

    // ------------------------------------------------------------------ the opener

    public sealed record Pinned(Agent Agent, Guid? VersionId, int VersionNo, string Model);

    /// <summary>The version a run opens with (AGT-06): the newest still published; all retired is 409 `no_published_version`.</summary>
    public async Task<Pinned> Pin(Agent agent, CancellationToken ct)
    {
        var versions = await db.AgentVersions.Where(v => v.AgentId == agent.Id).OrderByDescending(v => v.VersionNumber).ToListAsync(ct);
        var newest = versions.FirstOrDefault(v => v.RetiredAt == null);
        if (newest is null && versions.Count > 0)
            throw new ProblemException(409, "no_published_version", "Every version of this agent is retired, so no run can start. A platform administrator publishes one.");
        var model = newest is null ? "" : newest.Model == NoModel ? NoModel : ModelOf(agent);
        return new Pinned(agent, newest?.Id, newest?.VersionNumber ?? agent.CurrentVersion, model);
    }

    public string ModelOf(Agent agent) => agent.PlatformModel.Length > 0 ? agent.PlatformModel : settings.Model;

    /// <summary>The external session of a run the app runs itself, the library baseline's command (D-118): the
    /// launcher hands over only runs with no session, so it never hands this one to Agent Runtime.</summary>
    public const string InApp = "in-app";

    /// <summary>
    /// Whose run it is, the one rule for every write an agent files under a run: the run its
    /// principal opened, or a run the app opened for its agent and handed over (the schedule, a
    /// person's request), which carries no principal. A run the app runs itself is no principal's.
    /// </summary>
    public static bool Owns(AgentRun run, Guid machineId, Guid? agentId) =>
        run.MachinePrincipalId == machineId
        || (run.MachinePrincipalId == null && agentId != null && run.AgentId == agentId && run.ExternalSessionId != InApp);

    /// <summary>`HandOver` false records a run its caller runs itself (Django's `hand_over=False`).</summary>
    public sealed record OpenRequest(
        Pinned Pinned, string Trigger, Actor Actor, TenantAgent? TenantAgent = null, Guid? RequestedById = null,
        decimal? BudgetLimit = null, object? Scope = null, ResearchRequest? Research = null, bool HandOver = true);

    /// <summary>Record the run and its audit row in the caller's transaction. The launcher hands it to
    /// the runner once it is committed (Launcher.cs), so the agent finds its run when it calls back.</summary>
    public async Task<AgentRun> Open(OpenRequest request, CancellationToken ct)
    {
        var p = request.Pinned;
        var scope = request.TenantAgent is { } ta ? await ScopeFor(ta, ct) : request.Scope ?? new { };
        var run = new AgentRun
        {
            Id = Guid.CreateVersion7(), Trigger = request.Trigger, StartedAt = Now, Status = "running", Model = p.Model,
            PipelineVersion = p.VersionNo.ToString(CultureInfo.InvariantCulture), Stats = "{}", OutputRef = "", Error = "",
            IdempotencyKey = "", ExternalSessionId = request.HandOver ? "" : InApp, BudgetLimit = request.BudgetLimit, Scope = JsonSerializer.Serialize(scope, Json),
            AgentId = p.Agent.Id, AgentVersionId = p.VersionId, TenantAgentId = request.TenantAgent?.Id,
            RequestedById = request.RequestedById, ResearchRequestId = request.Research?.Id,
        };
        db.AgentRuns.Add(run);
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, object?>
        {
            ["agent"] = p.Agent.Key, ["agentVersion"] = p.VersionNo, ["trigger"] = run.Trigger,
            ["budgetLimit"] = Money(request.BudgetLimit), ["scope"] = scope,
        };
        if (request.TenantAgent is { } own)
        {
            after["tenantAgent"] = own.Id;
            after["nextRunAt"] = own.NextRunAt;
        }
        if (request.Research is { } research) after["researchRequest"] = research.Id;
        await auditor.Record(new AuditEntry("agent_run.opened", "agent_run", run.Id, p.Agent.Key, $"{p.Agent.Key} opened a run.",
            After: after, Actor: request.Actor), ct);
        return run;
    }

    /// <summary>The message a run starts with: a JSON object whose `runId` the deployed agent reads
    /// (agents-adk/cw_agents/run.py). What the organisation typed or fetched is data, never instructions.</summary>
    public async Task<string> Instructions(AgentRun run, string agentKey, CancellationToken ct)
    {
        var research = run.ResearchRequestId is { } id ? await db.ResearchRequests.SingleAsync(r => r.Id == id, ct) : null;
        using var scope = JsonDocument.Parse(run.Scope);
        return JsonSerializer.Serialize(new
        {
            runId = run.Id, agent = agentKey, agentVersion = run.PipelineVersion, trigger = run.Trigger, model = run.Model, scope = scope.RootElement,
            request = research is null ? null : new
            {
                id = research.Id, kind = research.Kind, sourceId = research.SourceId, url = Blank(research.Url),
                topic = Blank(research.Topic), fetchedText = Blank(research.FetchedText), riskFlags = research.RiskFlags,
                scopeItem = research.ScopeItemId is { } itemId ? await ScopeItemInput(itemId, ct) : null, untrusted = true,
            },
        }, Json);
    }

    /// <summary>What a scope-item research run gives its model (ADR 0061): named fields, capped, never a prompt.</summary>
    private async Task<object?> ScopeItemInput(Guid itemId, CancellationToken ct)
    {
        const int cap = 2000;
        var item = await db.ScopeItems.Where(i => i.Id == itemId).Select(i => new
        {
            i.Id, i.Key, i.Name, i.OfficialReference, i.SourceUrl,
            Jurisdiction = db.Jurisdictions.Where(j => j.Id == i.JurisdictionId).Select(j => j.Key).FirstOrDefault(),
            Regime = db.TaxonomyTerms.Where(t => t.Id == i.RegimeTermId).Select(t => t.Key).FirstOrDefault(),
        }).FirstOrDefaultAsync(ct);
        if (item is null) return null;
        static string Capped(string text) => text.Length <= cap ? text : text[..cap];
        return new
        {
            keys = new { scopeItemId = item.Id, scopeItem = item.Key, jurisdiction = item.Jurisdiction, regime = item.Regime },
            text = new { name = Capped(item.Name), officialReference = Capped(item.OfficialReference), sourceAddresses = new[] { Capped(item.SourceUrl) } },
        };
    }

    /// <summary>Close as failed every run still running AGENT_RUN_MAX_MINUTES after it started.</summary>
    public async Task<int> CloseOverdue(CancellationToken ct)
    {
        var cutoff = Now.AddMinutes(-settings.RunMaxMinutes);
        var overdue = await db.AgentRuns
            .FromSql($"SELECT * FROM agent_run WHERE status = 'running' AND started_at < {cutoff} ORDER BY started_at, id FOR UPDATE SKIP LOCKED")
            .AsTracking().Include(r => r.Agent).ToListAsync(ct);
        foreach (var run in overdue)
        {
            try { await runner.Interrupt(run.Id, settings.Resources.GetValueOrDefault(run.Agent.Key, ""), ct); }
            // A runner that timed out must not keep the run open: the run is closed here all the same.
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning("Overdue agent run {RunId} not stopped by the runner: {Error}", run.Id, e.GetType().Name);
            }
            run.Status = "failed";
            run.Error = Overdue;
            run.FinishedAt = Now;
            await db.SaveChangesAsync(ct);
            await auditor.Record(new AuditEntry("agent_run.overdue", "agent_run", run.Id, run.Agent.Key,
                $"{run.Agent.Key}'s run did not report back in time and was closed as failed.",
                Before: new { status = "running" }, After: new { status = run.Status, maxMinutes = settings.RunMaxMinutes }, Actor: Scheduler), ct);
        }
        return overdue.Count;
    }

    /// <summary>Ask the runner to stop an open run (locked by the caller) and record it as interrupted.</summary>
    public async Task Stop(AgentRun run, string agentKey, (Guid Id, string Name)? by, string reason, CancellationToken ct)
    {
        await runner.Interrupt(run.Id, settings.Resources.GetValueOrDefault(agentKey, ""), ct);
        run.Status = "interrupted";
        run.FinishedAt = run.InterruptedAt = Now;
        run.InterruptedById = by?.Id;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agent_run.interrupted", "agent_run", run.Id, agentKey, $"Stopped a run of {agentKey}.",
            Before: new { status = "running" }, After: new { status = run.Status, reason }, Actor: by is { } person ? UserActor(person) : Runner), ct);
    }

    // ------------------------------------------------------------------ scope of an own agent's run

    public sealed record ScopedJurisdiction(string Key, string Level);
    public sealed record DroppedKey(string Vocabulary, string Key);
    public sealed record RunScope(string Source, IReadOnlyList<ScopedJurisdiction> Jurisdictions, IReadOnlyList<string> Terms, IReadOnlyList<DroppedKey> Dropped);

    /// <summary>The scope a run of an own agent starts with (scope.py): the agent's jurisdictions, else the
    /// organisation's markets (operating, watching, reaching); keys retired since are dropped and noted.</summary>
    public async Task<RunScope> ScopeFor(TenantAgent agent, CancellationToken ct)
    {
        var chosen = ReadScope(agent.Scope);
        var dropped = new List<DroppedKey>();
        List<ScopedJurisdiction> scoped;
        string source;
        if (chosen.Jurisdictions is { Count: > 0 } named)
        {
            var active = (await db.Jurisdictions.Where(j => named.Contains(j.Key) && j.Active).Select(j => j.Key).ToListAsync(ct)).ToHashSet();
            scoped = named.Where(active.Contains).Select(k => new ScopedJurisdiction(k, "chosen")).ToList();
            dropped.AddRange(named.Where(k => !active.Contains(k)).Select(k => new DroppedKey("jurisdiction", k)));
            source = "agent";
        }
        else
        {
            scoped = await Markets(ct);
            source = "markets";
        }
        var terms = chosen.Terms ?? [];
        var live = (await db.TaxonomyTerms.Where(t => terms.Contains(t.Key) && t.Active).Select(t => t.Key).ToListAsync(ct)).ToHashSet();
        dropped.AddRange(terms.Where(k => !live.Contains(k)).Select(k => new DroppedKey("taxonomy_term", k)));
        return new RunScope(source, scoped, terms.Where(live.Contains).ToList(), dropped);
    }

    private async Task<List<ScopedJurisdiction>> Markets(CancellationToken ct)
    {
        var operating = (await db.FootprintTerms.Join(db.TaxonomyTerms, f => f.TermId, t => t.Id, (f, t) => t.JurisdictionId)
            .Where(j => j != null).Select(j => j!.Value).ToListAsync(ct)).ToHashSet();
        var watched = (await db.WatchedMarkets.Select(w => w.JurisdictionId).ToListAsync(ct)).ToHashSet();
        var everyone = await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).ToListAsync(ct);
        var byId = everyone.ToDictionary(j => j.Id);
        var scope = new List<ScopedJurisdiction>();
        var seen = new HashSet<Guid>();
        void Add(HashSet<Guid> ids, string level)
        {
            foreach (var j in everyone.Where(j => ids.Contains(j.Id) && seen.Add(j.Id))) scope.Add(new ScopedJurisdiction(j.Key, level));
        }
        Add(operating, "operating");
        Add(watched, "watching");
        var reaching = new HashSet<Guid>();
        foreach (var market in seen.ToList())
        {
            var parent = byId[market].ParentId;
            while (parent is { } id && byId.ContainsKey(id) && reaching.Add(id)) parent = byId[id].ParentId;
        }
        Add(reaching, "reaching");
        return scope;
    }

    public static TenantAgentScope ReadScope(string json)
    {
        var scope = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<TenantAgentScope>(json, Json);
        return new TenantAgentScope(scope?.Jurisdictions ?? [], scope?.Terms ?? []);
    }

    // ------------------------------------------------------------------ the monthly cap

    public async Task<(DateTime Start, DateTime End)> Month(CancellationToken ct)
    {
        var zone = Zone(await Organisation(ct));
        var local = TimeZoneInfo.ConvertTimeFromUtc(Now, zone);
        var first = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return (TimeZoneInfo.ConvertTimeToUtc(first, zone), TimeZoneInfo.ConvertTimeToUtc(first.AddMonths(1), zone));
    }

    /// <summary>What the own agents' runs cost this month, plus the what-applies summaries drafted for the agents the organisation runs itself.</summary>
    public async Task<decimal> Spend(CancellationToken ct)
    {
        var (start, end) = await Month(ct);
        var runs = await db.AgentRuns.Where(r => r.TenantAgentId != null && r.StartedAt >= start && r.StartedAt < end).SumAsync(r => r.Cost, ct) ?? 0m;
        var summaries = await db.AiGenerations.Where(g => g.Purpose == "what_applies" && g.CreatedAt >= start && g.CreatedAt < end).SumAsync(g => (long)g.CostMinor, ct);
        return decimal.Round(runs + summaries / 100m, 2);
    }

    /// <summary>What the month's own runs spent or may still spend: an open run counts the larger of its cost and its budget limit.</summary>
    public async Task<decimal> Held(CancellationToken ct)
    {
        var (start, end) = await Month(ct);
        var total = await db.AgentRuns.Where(r => r.TenantAgentId != null && r.StartedAt >= start && r.StartedAt < end)
            .SumAsync(r => r.Status == "running"
                ? ((r.Cost ?? 0m) > (r.BudgetLimit ?? 0m) ? (r.Cost ?? 0m) : (r.BudgetLimit ?? 0m))
                : (r.Cost ?? 0m), ct);
        return decimal.Round(total, 2);
    }

    public Task<decimal?> Cap(CancellationToken ct) => db.TenantAgentBudgets.OrderBy(b => b.Id).Select(b => (decimal?)b.MonthlyCap).FirstOrDefaultAsync(ct);

    public async Task<bool> AtCap(CancellationToken ct) => await Cap(ct) is not { } cap || await Spend(ct) >= cap;

    /// <summary>Whether a run may start under the cap: held plus this run's limit. `lock` serializes the spend for the transaction.</summary>
    public async Task<bool> FitsTheCap(decimal limit, bool lockSpend, CancellationToken ct)
    {
        if (lockSpend) await Lock("agent_spend", ct);
        return await Cap(ct) is { } cap && await Held(ct) + limit <= cap;
    }

    public decimal RunBudgetLimit => settings.RunBudgetLimit;

    // ------------------------------------------------------------------ own agents' schedule and pause

    public static object State(TenantAgent agent, string key) => new Dictionary<string, object?>
    {
        ["agent"] = key, ["enabled"] = agent.Enabled, ["cadence"] = agent.Cadence, ["runWeekday"] = agent.RunWeekday,
        ["runHour"] = agent.RunHour, ["scope"] = ReadScope(agent.Scope), ["nextRunAt"] = agent.NextRunAt,
    };

    /// <summary>The next scheduled start after now, in UTC, at the run hour where the organisation is; null when off, paused or manual.</summary>
    public DateTime? NextRunAt(TenantAgent agent, Data.Entities.Organisation org)
    {
        if (!agent.Enabled || agent.PausedAt is not null || agent.Cadence == "manual") return null;
        var zone = Zone(org);
        var now = Now;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(now, zone));
        var hour = agent.RunHour ?? settings.DefaultRunHour;
        var weekday = agent.RunWeekday ?? 1;
        DateTime At(DateOnly day) => LocalTime.ToUtc(day, hour, zone);
        static int Iso(DateOnly day) => day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek;
        if (agent.Cadence == "daily") return At(today) > now ? At(today) : At(today.AddDays(1));
        if (agent.Cadence == "weekly")
        {
            var day = today.AddDays(((weekday - Iso(today)) % 7 + 7) % 7);
            return At(day) > now ? At(day) : At(day.AddDays(7));
        }
        var month = new DateOnly(today.Year, today.Month, 1);
        for (var i = 0; i < 2; i++, month = month.AddMonths(1))
        {
            var first = month.AddDays(((weekday - Iso(month)) % 7 + 7) % 7);
            if (At(first) > now) return At(first);
        }
        throw new InvalidOperationException("the first run weekday of next month is always ahead");
    }

    /// <summary>Pause an own agent: no run starts until resumed. `by` null when the system paused.
    /// A cap pause names who holds agents.manage, for the notification the collaboration module sends.</summary>
    public async Task Pause(TenantAgent agent, string key, string reason, (Guid Id, string Name)? by, CancellationToken ct)
    {
        if (agent.PausedAt is not null) return;
        var before = State(agent, key);
        agent.PausedAt = Now;
        agent.PausedById = by?.Id;
        agent.PauseReason = reason;
        agent.NextRunAt = null;
        agent.UpdatedAt = Now;
        await db.SaveChangesAsync(ct);
        var after = (Dictionary<string, object?>)State(agent, key);
        after["pauseReason"] = reason;
        object? payload = null;
        if (by is null)
        {
            var roles = (await db.TenantRoles.Where(r => r.Active).Select(r => new { r.Id, r.Permissions }).ToListAsync(ct))
                .Where(r => r.Permissions.Contains(Permissions.AgentsManage)).Select(r => r.Id).ToList();
            var holders = await db.MembershipRoles.Where(mr => roles.Contains(mr.RoleId))
                .Join(db.Memberships.Where(m => m.DeactivatedAt == null), mr => mr.MembershipId, m => m.Id, (_, m) => m.UserId)
                .Join(db.AppUsers.Where(u => u.Status == "active" && u.DeactivatedAt == null), id => id, u => u.Id, (id, _) => id)
                .Distinct().OrderBy(id => id).ToListAsync(ct);
            payload = new { tenantAgentId = agent.Id, kind = "escalation", reason, recipientIds = holders };
        }
        await auditor.Record(new AuditEntry("agents.tenant_agent_paused", "tenant_agent", agent.Id, key, $"Paused the agent {key}.",
            Before: before, After: after, Payload: payload, Actor: by is { } person ? UserActor(person) : Actor.System()), ct);
    }

    /// <summary>
    /// A scheduled run that did not open: one audit row naming the reason, a key. A beat finds an
    /// agent that stays refused again at every turn, so with <paramref name="since"/> (the start
    /// of the agent's period or slot) the row is written once for that reason, not once a beat.
    /// </summary>
    public async Task Skipped(Agent agent, string reason, object? extra, CancellationToken ct, DateTime? since = null)
    {
        if (since is { } from && await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM audit_event WHERE action = 'agent_run.skipped' AND subject_type = 'agent' AND subject_id = {agent.Id}
                    AND created >= {from} AND after->>'reason' = {reason}) AS "Value"
                """).SingleAsync(ct))
            return;
        await auditor.Record(new AuditEntry("agent_run.skipped", "agent", agent.Id, agent.Key,
            $"A scheduled run of {agent.Key} did not start: {reason}.", After: new { agent = agent.Key, reason, extra }, Actor: Scheduler), ct);
    }

    // ------------------------------------------------------------------ the library team's agents

    public decimal MonthlyBudget(Agent agent) => agent.PlatformMonthlyBudget ?? settings.PlatformMonthlyBudget;

    /// <summary>What one of the library team's agents spent in the current UTC calendar month.</summary>
    public async Task<decimal> PlatformSpent(Agent agent, CancellationToken ct)
    {
        var now = Now;
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var runs = db.AgentRuns.Where(r => r.AgentId == agent.Id && r.TenantAgentId == null && r.StartedAt >= start);
        var reported = await runs.SumAsync(r => r.Cost, ct) ?? 0m;
        var logged = await db.AiGenerations.Where(g => runs.Where(r => r.Cost == null).Select(r => (Guid?)r.Id).Contains(g.AgentRunId)).SumAsync(g => (long)g.CostMinor, ct);
        return reported + logged / 100m;
    }

    /// <summary>422 `budget_cap_reached` once one of the library team's agents has spent its monthly budget.</summary>
    public async Task RefuseOverBudget(Agent agent, CancellationToken ct)
    {
        if (await PlatformSpent(agent, ct) >= MonthlyBudget(agent))
            throw Problems.Of("budget_cap_reached", $"{agent.Key} has spent its monthly budget, so it starts no run until next month.");
    }

    /// <summary>The jurisdiction keys a library run sweeps: the agent's own, or every active one.</summary>
    public async Task<List<string>> Covered(Agent agent, CancellationToken ct)
    {
        var named = PlatformJurisdictions(agent);
        return named.Count > 0 ? named : await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).Select(j => j.Key).ToListAsync(ct);
    }

    public static List<string> PlatformJurisdictions(Agent agent)
    {
        if (string.IsNullOrWhiteSpace(agent.PlatformScope)) return [];
        using var doc = JsonDocument.Parse(agent.PlatformScope);
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("jurisdictions", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(e => e.GetString() ?? "").Where(k => k.Length > 0).ToList()
            : [];
    }

    /// <summary>Open a run of one of the library team's agents, or 422 `budget_cap_reached`.</summary>
    public async Task<AgentRun> OpenPlatformRun(Agent agent, string trigger, Actor actor, Guid? requestedBy, ResearchRequest? research, CancellationToken ct)
    {
        await RefuseOverBudget(agent, ct);
        return await Open(new OpenRequest(await Pin(agent, ct), trigger, actor, RequestedById: requestedBy,
            Scope: new { jurisdictions = await Covered(agent, ct) }, Research: research), ct);
    }

    /// <summary>Open a run of an own agent, or say why not: a scheduled run stopped by the AI switch or the
    /// cap returns null after its audit row (the cap also pauses); any other trigger is refused with 422.</summary>
    public async Task<AgentRun?> OpenOwnRun(TenantAgent agent, string trigger, (Guid Id, string Name)? requestedBy, CancellationToken ct)
    {
        var scheduled = trigger == "schedule";
        Pinned pinned;
        try
        {
            await EnsureAiEnabled(ct);
            pinned = await Pin(agent.Agent, ct);
        }
        catch (ProblemException refused) when (scheduled)
        {
            await Skipped(agent.Agent, refused.Code, new { tenantAgent = agent.Id, nextRunAt = agent.NextRunAt }, ct);
            return null;
        }
        if (!await FitsTheCap(RunBudgetLimit, true, ct))
        {
            if (!scheduled)
                throw Problems.Of("budget_cap_reached", "This run could cost more than is left of the monthly cap on the organisation's own agents.");
            await Pause(agent, agent.Agent.Key, CapReason, null, ct);
            return null;
        }
        return await Open(new OpenRequest(pinned, trigger, requestedBy is { } p ? UserActor(p) : Scheduler, agent, requestedBy?.Id,
            RunBudgetLimit), ct);
    }
}
