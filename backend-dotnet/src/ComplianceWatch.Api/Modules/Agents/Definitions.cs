using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

// The agent definitions and the library team's own agents (definitions.py, platform.py,
// platform_read.py; AGT-03, ADM-02). A version is published from the folder the build ships,
// never from a request body, so what runs is what was reviewed; a published version is never
// rewritten. Definitions and their settings are platform configuration behind the library door
// (`seed`, as Django's console writer opened it). Every write needs a fresh step-up.
public sealed class DefinitionsLogic(AppDb db, Auditor auditor, AgentsCore core, AgentsSettings settings)
{
    private static readonly Dictionary<string, int> SpanDays = new() { ["daily"] = 1, ["weekly"] = 7, ["monthly"] = 30 };

    private IQueryable<AgentDefinitionOut> Definitions(string? key = null) => db.Agents.Where(a => key == null || a.Key == key).OrderBy(a => a.Key).ThenBy(a => a.Id).Select(a => new AgentDefinitionOut(
        a.Id, a.Key, a.Description, a.CurrentVersion, a.Active, a.Scope, a.TenantConfigurable,
        a.AgentVersions.Where(v => v.VersionNumber == a.CurrentVersion).Select(v => (DateTime?)v.PublishedAt).FirstOrDefault()));

    /// <summary>The definitions, for the library team (agent_definitions.manage) and for whoever registers an agent's identity (agents.manage).</summary>
    public async Task<AgentDefinitionPage> List(Caller caller, (int, int) page, CancellationToken ct)
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (!caller.Has(Permissions.AgentDefinitionsManage) && !caller.Has(Permissions.AgentsManage))
            throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = Permissions.AgentDefinitionsManage };
        var found = await Definitions().ToPage(page, ct);
        return new AgentDefinitionPage(found.Items, found.Total);
    }

    public async Task<AgentDefinitionDetail> Get(string key, CancellationToken ct)
    {
        var d = await Definitions(key).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();
        var versions = await db.AgentVersions.Where(v => v.AgentId == d.Id).OrderByDescending(v => v.VersionNumber).Select(Version).ToListAsync(ct);
        return new AgentDefinitionDetail(d.Id, d.Key, d.Description, d.CurrentVersion, d.Active, d.Scope, d.TenantConfigurable, d.PublishedAt, versions);
    }

    private static readonly System.Linq.Expressions.Expression<Func<AgentVersion, AgentVersionOut>> Version = v => new AgentVersionOut(
        v.VersionNumber, v.Model, v.ChangeNote, v.PublishedAt, v.PublishedBy == null ? null : new NamedRef(v.PublishedBy.Id, v.PublishedBy.Name), v.RetiredAt);

    private async Task<Agent> Locked(string key, CancellationToken ct) =>
        await db.Agents.FromSql($"SELECT * FROM agent WHERE key = {key} FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();

    /// <summary>
    /// Saves an agent or a version through the seed door and shuts it again. `SET LOCAL` would
    /// leave it open for the rest of the transaction, for every later library write in it.
    /// </summary>
    private async Task SaveThroughDoor(CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', 'seed', true)", ct);
        try { await db.SaveChangesAsync(ct); }
        finally { await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', '', true)", CancellationToken.None); }
    }

    public async Task<AgentVersionOut> Publish(string key, AgentVersionInput body, Guid personId, CancellationToken ct)
    {
        if (body.VersionNo < 1) throw Problems.Invalid("versionNo", "minimum", "versionNo is at least 1.");
        if (body.ChangeNote is null || body.ChangeNote.Trim().Length is 0 or > 2000)
            throw Problems.Invalid("changeNote", "length", "changeNote is between 1 and 2000 characters.");
        var agent = await Locked(key, ct);
        var published = await db.AgentVersions.Where(v => v.AgentId == agent.Id).Select(v => v.VersionNumber).ToListAsync(ct);
        if (published.Contains(body.VersionNo))
            throw new ProblemException(409, "version_exists", $"Version {body.VersionNo} is already published.");
        var expected = (published.Count == 0 ? 0 : published.Max()) + 1;
        if (body.VersionNo != expected) throw Problems.Of("version_not_next", $"Publish version {expected} next.");
        var shipped = Shipped(agent, body.VersionNo);
        var before = new { currentVersion = agent.CurrentVersion, active = agent.Active };
        var version = new AgentVersion
        {
            Id = Guid.CreateVersion7(), AgentId = agent.Id, VersionNumber = shipped.Version, Model = shipped.Model, PromptPath = shipped.Prompt,
            Tools = JsonSerializer.Serialize(shipped.Tools), ChangeNote = body.ChangeNote, PublishedAt = core.Now, PublishedById = personId,
        };
        db.AgentVersions.Add(version);
        agent.CurrentVersion = shipped.Version;
        agent.Active = shipped.Active;
        await SaveThroughDoor(ct);
        await auditor.Record(new AuditEntry("agent_version.published", "agent_version", version.Id, $"{agent.Key} v{version.VersionNumber}",
            $"Version {version.VersionNumber} of agent {agent.Key} published.", Before: before,
            After: new { currentVersion = agent.CurrentVersion, active = agent.Active, versionNo = version.VersionNumber, model = version.Model, tools = shipped.Tools }), ct);
        return await db.AgentVersions.Where(v => v.Id == version.Id).Select(Version).SingleAsync(ct);
    }

    /// <summary>The version folder as the reader reads it, refused unless it keeps what the agent is.
    /// The detail names the folder inside the build, never where the server keeps it.</summary>
    private Definition Shipped(Agent agent, int versionNo)
    {
        var folder = Path.Combine(settings.DefinitionsDir, agent.Key, $"v{versionNo}");
        ProblemException Unreadable(string reason) =>
            Problems.Of("definition_unreadable", $"agents/{agent.Key}/v{versionNo}/definition.yaml cannot be published: {reason}");
        Definition shipped;
        try
        {
            shipped = DefinitionReader.Read(Path.Combine(folder, "definition.yaml"));
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw Unreadable("this build ships no such file.");
        }
        catch (DefinitionException e)
        {
            throw Unreadable(e.Message);
        }
        if ((shipped.Key, shipped.Version, shipped.Kind, shipped.Scope, shipped.TenantConfigurable, shipped.WritesTo)
            != (agent.Key, versionNo, agent.Kind, agent.Scope, agent.TenantConfigurable, agent.WritesTo))
            throw Unreadable("its id, version, kind, scope or zone is not this agent's.");
        if (!File.Exists(Path.Combine(folder, shipped.Prompt))) throw Unreadable($"its prompt {shipped.Prompt} is not in the folder.");
        return shipped;
    }

    /// <summary>The definition file of an agent's current version, or null when the build ships none it can read.</summary>
    public Definition? CurrentFile(Agent agent)
    {
        try { return DefinitionReader.Read(Path.Combine(settings.DefinitionsDir, agent.Key, $"v{agent.CurrentVersion}", "definition.yaml")); }
        catch (Exception e) when (e is IOException or DefinitionException) { return null; }
    }

    public async Task<AgentVersionOut> Retire(string key, int versionNo, CancellationToken ct)
    {
        var agent = await Locked(key, ct);
        var version = await db.AgentVersions.AsTracking().FirstOrDefaultAsync(v => v.AgentId == agent.Id && v.VersionNumber == versionNo, ct) ?? throw Problems.NotFound();
        if (version.RetiredAt is null)
        {
            if (agent.Active && !await db.AgentVersions.AnyAsync(v => v.AgentId == agent.Id && v.RetiredAt == null && v.Id != version.Id, ct))
                throw new ProblemException(409, "last_version", "This is the agent's last published version. Publish another before retiring it.");
            version.RetiredAt = core.Now;
            await SaveThroughDoor(ct);
            await auditor.Record(new AuditEntry("agent_version.retired", "agent_version", version.Id, $"{agent.Key} v{version.VersionNumber}",
                $"Version {version.VersionNumber} of agent {agent.Key} retired.", Before: new { retiredAt = (DateTime?)null }, After: new { retiredAt = version.RetiredAt }), ct);
        }
        return await db.AgentVersions.Where(v => v.Id == version.Id).Select(Version).SingleAsync(ct);
    }

    // ------------------------------------------------------------------ the library team's agents

    private async Task<Agent> PlatformAgent(string key, bool lockRow, CancellationToken ct)
    {
        var agent = lockRow
            ? await db.Agents.FromSql($"SELECT * FROM agent WHERE key = {key} AND scope = 'platform' FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct)
            : await db.Agents.SingleOrDefaultAsync(a => a.Key == key && a.Scope == "platform", ct);
        return agent ?? throw Problems.NotFound();
    }

    private PlatformAgentSettings SettingsOf(Agent agent) => new(
        agent.Key, agent.DefaultCadence, AgentsCore.PlatformJurisdictions(agent), AgentsCore.Money(agent.PlatformMonthlyBudget),
        agent.PlatformModel.Length > 0 ? agent.PlatformModel : null, agent.PlatformEffort.Length > 0 ? agent.PlatformEffort : null,
        settings.Model, agent.Kind == "backfill" ? settings.LlmEffort : settings.AgentEffort, AgentsCore.Money2(settings.PlatformMonthlyBudget), settings.Models);

    private static object Audited(PlatformAgentSettings s) => new { s.Cadence, s.Jurisdictions, s.MonthlyBudget, s.Model, s.Effort };

    public async Task<PlatformAgentSettings> GetSettings(string key, CancellationToken ct) => SettingsOf(await PlatformAgent(key, false, ct));

    public async Task<PlatformAgentSettings> UpdateSettings(string key, PlatformAgentSettingsInput body, CancellationToken ct)
    {
        if (!AgentsSettings.Cadences.Contains(body.Cadence)) throw Problems.Invalid("cadence", "invalid", "cadence is daily, weekly, monthly or manual.");
        if (body.Jurisdictions is null || body.Jurisdictions.Count is 0 or > 100)
            throw Problems.Invalid("jurisdictions", "length", "Name between 1 and 100 jurisdictions.");
        if (body.MonthlyBudget is { } budget && !OwnAgentsLogic.IsAmount(budget))
            throw Problems.Invalid("monthlyBudget", "invalid", "monthlyBudget is at least 0, with at most two decimals and eight digits before the point.");
        if (body.Model is { } model && !settings.Models.Contains(model))
            throw Problems.Invalid("model", "invalid", $"model is one of {string.Join(", ", settings.Models)}.");
        if (body.Effort is { } effort && !AgentsSettings.Efforts.Contains(effort))
            throw Problems.Invalid("effort", "invalid", "effort is low, medium, high, xhigh or max.");
        var jurisdictions = await OwnAgentsLogic.ResolveJurisdictions(db, body.Jurisdictions, ct);
        var agent = await PlatformAgent(key, true, ct);
        var before = Audited(SettingsOf(agent));
        agent.DefaultCadence = body.Cadence;
        agent.PlatformScope = JsonSerializer.Serialize(new { jurisdictions });
        agent.PlatformMonthlyBudget = body.MonthlyBudget;
        agent.PlatformModel = body.Model ?? "";
        agent.PlatformEffort = body.Effort ?? "";
        await SaveThroughDoor(ct);
        var after = SettingsOf(agent);
        await auditor.Record(new AuditEntry("agent.settings_changed", "agent", agent.Id, agent.Key,
            $"Settings of agent {agent.Key} changed for every bank.", Before: before, After: Audited(after)), ct);
        return after;
    }

    /// <summary>`GET /agents/platform`: the active library agents whose current version is not retired, and nothing about their cost.</summary>
    public async Task<PlatformWatchPage> PlatformWatch((int Limit, int Offset) page, CancellationToken ct)
    {
        var query = db.Agents.Where(a => a.Scope == "platform" && a.Active
            && !a.AgentVersions.Any(v => v.VersionNumber == a.CurrentVersion && v.RetiredAt != null)).OrderBy(a => a.Key).ThenBy(a => a.Id);
        var agents = await query.Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var ids = agents.Select(a => a.Id).ToList();
        var last = (await db.AgentRuns.Where(r => ids.Contains(r.AgentId) && r.TenantAgentId == null)
                .GroupBy(r => r.AgentId)
                .Select(g => g.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id).Select(r => new { r.AgentId, r.StartedAt, r.FinishedAt, r.Status }).First())
                .ToListAsync(ct))
            .ToDictionary(r => r.AgentId);
        var now = core.Now;
        var items = agents.Select(a =>
        {
            var run = last.GetValueOrDefault(a.Id);
            DateTime? next = !SpanDays.TryGetValue(a.DefaultCadence, out var days) ? null
                : run is null ? now : (run.StartedAt.AddDays(days) > now ? run.StartedAt.AddDays(days) : now);
            return new PlatformWatchItem(a.Key, a.Key, a.Description, AgentsCore.PlatformJurisdictions(a), a.DefaultCadence, next,
                run is null ? null : new PlatformWatchLastRun(run.FinishedAt, run.Status == "interrupted" ? "failed" : run.Status));
        }).ToList();
        return new PlatformWatchPage(items, await query.CountAsync(ct));
    }

    /// <summary>`GET /console/agent-runs`: the library team's runs, newest first, each counted from what it filed (H41).</summary>
    public async Task<AgentRunListPage> PlatformRuns((int Limit, int Offset) page, CancellationToken ct)
    {
        var platform = db.AgentRuns.Where(r => r.TenantAgentId == null);
        var rows = await AgentsCore.Rows(platform.OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id).Skip(page.Offset).Take(page.Limit)).ToListAsync(ct);
        var ids = rows.Select(r => (Guid?)r.Run.Id).ToList();
        var sweeps = (await db.SourceChecks.Where(c => ids.Contains(c.AgentRunId) && c.Kind == "sweep").Select(c => new { c.AgentRunId, c.SourceId }).Distinct().ToListAsync(ct))
            .GroupBy(c => c.AgentRunId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var rechecks = (await db.SourceChecks.Where(c => ids.Contains(c.AgentRunId) && c.Kind == "recheck").Select(c => new { c.AgentRunId, c.SubjectType, c.SubjectId }).Distinct().ToListAsync(ct))
            .GroupBy(c => c.AgentRunId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var changes = await db.RegulatoryChanges.Where(c => ids.Contains(c.AgentRunId)).GroupBy(c => c.AgentRunId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, ct);
        var proposals = await db.Proposals.Where(p => ids.Contains(p.AgentRunId)).GroupBy(p => p.AgentRunId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, ct);
        var items = rows.Select(row => AgentsCore.Item(row, AgentsCore.Stats(row.Run.Stats) with
        {
            SourcesChecked = sweeps.GetValueOrDefault(row.Run.Id),
            RecordsRechecked = rechecks.GetValueOrDefault(row.Run.Id),
            ChangesRegistered = changes.GetValueOrDefault(row.Run.Id),
            ProposalsSubmitted = proposals.GetValueOrDefault(row.Run.Id),
        })).ToList();
        return new AgentRunListPage(items, await platform.CountAsync(ct));
    }
}
