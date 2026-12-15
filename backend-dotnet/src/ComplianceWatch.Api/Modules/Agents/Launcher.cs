using System.Text.Json;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

// The app is the scheduler of record (AGT-06). A run the app opened (a schedule, a run now, a
// research request, a review after a sweep) is committed first; this job then hands it to
// Agent Runtime, outside any transaction, and drives it to the end of its event stream in the
// background. The agent works through the agent API with its own Google ID token. When the
// stream ends, the agent's last `cwRunReport` (scope-researcher writes nothing itself) is
// validated here, its proposals filed as the organisation's own, and the run closed from it.
// A run the agent closed itself stays as it closed it; one left open is closed as failed.
// A run whose drive was lost with the worker is closed by the overdue sweep.

/// <summary>The background drives of this process, so a test can wait for them.</summary>
public sealed class AgentRunDrives
{
    private readonly List<Task> running = [];

    public void Add(Task drive)
    {
        lock (running)
        {
            running.RemoveAll(t => t.IsCompleted);
            running.Add(drive);
        }
    }

    public Task Idle()
    {
        lock (running) return Task.WhenAll(running.ToArray());
    }
}

public sealed class AgentRunLauncher(AppDb db, Auditor auditor, AgentsCore core, AgentsSettings settings,
    IServiceScopeFactory scopes, AgentRunDrives drives, IHostApplicationLifetime lifetime, ILogger<AgentRunLauncher> log) : IScheduledJob
{
    public string Name => "agents.launch";
    public TimeSpan Every => TimeSpan.Zero;

    public async Task Run(CancellationToken ct)
    {
        var starts = await db.InTransaction(async () =>
        {
            var due = await db.AgentRuns
                .FromSql($"""
                    SELECT * FROM agent_run WHERE status = 'running' AND external_session_id = '' AND trigger <> 'api'
                    ORDER BY started_at, id LIMIT {settings.RunsPerBeat} FOR UPDATE SKIP LOCKED
                    """)
                .AsTracking().Include(r => r.Agent).ToListAsync(ct);
            var handed = new List<AgentRunStart>();
            foreach (var run in due)
            {
                handed.Add(new AgentRunStart(run.Id, run.Agent.Key, settings.Resources.GetValueOrDefault(run.Agent.Key, ""), await core.Instructions(run, run.Agent.Key, ct)));
                run.ExternalSessionId = $"run-{run.Id}";
                await db.SaveChangesAsync(ct);
                await auditor.Record(new AuditEntry("agent_run.started", "agent_run", run.Id, run.Agent.Key,
                    $"The runner started {run.Agent.Key}'s run.", After: new { externalSessionId = run.ExternalSessionId }, Actor: AgentsCore.Scheduler), ct);
            }
            return handed;
        }, ct);
        foreach (var start in starts) drives.Add(Task.Run(() => Drive(start, lifetime.ApplicationStopping), CancellationToken.None));
    }

    private async Task Drive(AgentRunStart start, CancellationToken stopping)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        limit.CancelAfter(TimeSpan.FromMinutes(settings.RunMaxMinutes));
        if (!await Committed(start.RunId, stopping)) return; // rolled back: the next launch hands it over
        JsonElement? report;
        try
        {
            using var scope = scopes.CreateScope(); // the drive outlives the scheduler's scope
            report = await scope.ServiceProvider.GetRequiredService<IAgentRunner>().Run(start, limit.Token);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return; // the worker is stopping; the overdue sweep closes the run
        }
        catch (OperationCanceledException)
        {
            await Close(start.RunId, reports => reports.Failed(start.RunId, AgentsCore.Overdue, stopping), stopping);
            return;
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or JsonException)
        {
            log.LogWarning("Agent run {RunId} of {Agent} did not run: {Error}", start.RunId, start.AgentKey, e.GetType().Name);
            await Close(start.RunId, reports => reports.Failed(start.RunId, AgentsCore.StartFailed, stopping), stopping);
            return;
        }
        await Close(start.RunId, reports => reports.Apply(start.RunId, report, stopping), stopping);
    }

    /// <summary>Waits until the hand-over is committed, so the agent finds its run when it calls back.
    /// The scheduler runs the launcher with no transaction around it, so the hand-over is committed when Run
    /// returns; a caller that wraps Run in a transaction of its own commits later.</summary>
    private async Task<bool> Committed(Guid runId, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 600; attempt++)
        {
            using (var scope = scopes.CreateScope())
                if (await scope.ServiceProvider.GetRequiredService<AppDb>().AgentRuns.AnyAsync(r => r.Id == runId && r.ExternalSessionId != "", ct))
                    return true;
            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }
        return false;
    }

    private async Task Close(Guid runId, Func<RunReports, Task> work, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var reports = scope.ServiceProvider.GetRequiredService<RunReports>();
            await scope.ServiceProvider.GetRequiredService<AppDb>().InTransaction(() => work(reports), ct);
        }
        catch (Exception e) when (e is DbUpdateException or InvalidOperationException or Npgsql.NpgsqlException or OperationCanceledException)
        {
            // The overdue sweep closes a run this could not.
            log.LogError("Agent run {RunId} not closed from its report: {Error}", runId, e.GetType().Name);
        }
    }
}

/// <summary>
/// What a run's agent reported when its stream ended (runner_events.py, tenant_agent.py): every
/// field came from a model and a network, so nothing is trusted. The report closes the run; a
/// scope-item research run of the organisation's own agent files its findings as the
/// organisation's own proposals, open until a person decides them. Never a shared record.
/// A finding's proposal carries the risk flags the runner reported beside it and the ones the
/// source gateway's screen put on the pages the run read that the finding names as sources.
/// </summary>
public sealed partial class RunReports(AppDb db, Auditor auditor, AgentsCore core, AgentsSettings settings, FetchedFlags fetched, ILogger<RunReports> log)
{
    private const int ErrorMax = 2000;
    private const int EventsMax = 100;
    private static readonly string[] Kinds = ["new_instrument", "new_obligation"];
    private static readonly HashSet<string> Counters =
        ["sourcesChecked", "fetches", "changesRegistered", "proposalsSubmitted", "modelCalls", "outOfScope", "recordsRechecked", "correctionsProposed"];

    /// <summary>Close the run from its report, or as failed when there is none, unless it is already closed.</summary>
    public async Task Apply(Guid runId, JsonElement? report, CancellationToken ct)
    {
        var run = await Locked(runId, ct);
        if (run is null) return;
        if (report is not { ValueKind: JsonValueKind.Object } body || !Str(body, "runId").Equals(runId.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            await Close(run, "failed", AgentsCore.Stats(run.Stats), "The agent ended without closing its run.", [], ct);
            return;
        }
        var status = Str(body, "status");
        var counters = body.TryGetProperty("counters", out var c) ? c : default;
        var error = Str(body, "error");
        if (status is not ("succeeded" or "failed") || !ValidCounters(counters) || error.Length > ErrorMax)
        {
            await Close(run, "failed", AgentsCore.Stats(run.Stats), "invalid_runner_event", [], ct);
            return;
        }
        var refused = new List<string>();
        var filed = 0;
        if (body.TryGetProperty("proposals", out var proposals) && proposals.ValueKind == JsonValueKind.Array)
        {
            var own = run.TenantAgentId is not null && run.ResearchRequestId is { } rid
                && await db.ResearchRequests.AnyAsync(r => r.Id == rid && r.Kind == "scope_item", ct);
            var read = own ? await fetched.For(run.Id, null, ct) : FlaggedPages.None;
            var index = 0;
            foreach (var finding in proposals.EnumerateArray().Take(EventsMax))
            {
                index++;
                var refusal = own ? await File(run, index, finding, read, ct) : "not_own_record";
                if (refusal is null) filed++;
                else refused.Add(refusal);
            }
            if (proposals.GetArrayLength() > EventsMax) refused.Add("too_many_events");
        }
        var reported = JsonSerializer.Deserialize<AgentRunStats>(counters.ValueKind == JsonValueKind.Object ? counters.GetRawText() : "{}", JsonOptions.Api)!;
        var stats = reported with
        {
            ProposalsSubmitted = await db.Proposals.CountAsync(p => p.AgentRunId == run.Id, ct),
            ChangesRegistered = await db.RegulatoryChanges.CountAsync(x => x.AgentRunId == run.Id, ct),
        };
        await Close(run, status, stats, error, refused, ct);
    }

    /// <summary>Close the run as failed, unless it is already closed.</summary>
    public async Task Failed(Guid runId, string error, CancellationToken ct)
    {
        if (await Locked(runId, ct) is { } run) await Close(run, "failed", AgentsCore.Stats(run.Stats), error, [], ct);
    }

    private async Task<AgentRun?> Locked(Guid runId, CancellationToken ct)
    {
        var run = await db.AgentRuns.FromSql($"SELECT * FROM agent_run WHERE id = {runId} FOR UPDATE").AsTracking().Include(r => r.Agent).SingleOrDefaultAsync(ct);
        return run is { Status: "running" } ? run : null;
    }

    private async Task Close(AgentRun run, string status, AgentRunStats stats, string error, List<string> refused, CancellationToken ct)
    {
        run.Status = status;
        run.Stats = AgentsCore.StatsJson(stats);
        run.Error = error;
        run.FinishedAt = core.Now;
        await db.SaveChangesAsync(ct);
        // The error text is never audited or logged: it may carry what the agent read.
        await auditor.Record(new AuditEntry("agent_run.runner_event", "agent_run", run.Id, run.Agent.Key,
            $"The runner reported {run.Agent.Key}'s run as {status}.", Before: new { status = "running" },
            After: new { status, stats, refused = refused.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(), refusedCount = refused.Count },
            Actor: AgentsCore.Runner), ct);
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex StableKey();

    private static bool ValidCounters(JsonElement counters) =>
        counters.ValueKind == JsonValueKind.Undefined || counters.ValueKind == JsonValueKind.Object && counters.EnumerateObject()
            .All(p => Counters.Contains(p.Name) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var n) && n >= 0);

    private static string Str(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    /// <summary>
    /// File one finding as the organisation's own open proposal, once per run and event, and
    /// answer null; or answer why it was refused and store nothing. Only a new instrument or
    /// obligation, never one the organisation already holds as its own, every fact with an https
    /// source. The payload itself is checked again when a person decides the proposal. `riskFlags`
    /// beside the payload, when sent, is at most 50 keys of 1 to 40 characters.
    /// </summary>
    private async Task<string?> File(AgentRun run, int index, JsonElement finding, FlaggedPages read, CancellationToken ct)
    {
        var kind = Str(finding, "kind");
        if (!Kinds.Contains(kind)) return "not_own_record";
        if (!finding.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object) return "invalid_runner_event";
        var raw = payload.GetRawText();
        if (raw.Length > settings.FindingMaxChars) return "invalid_runner_event";
        if (payload.TryGetProperty("target", out _) || payload.TryGetProperty("targetId", out _)) return "not_own_record";
        var key = Str(payload, "key");
        var title = kind == "new_instrument" ? Str(payload, "shortName") : Str(payload, "refLabel");
        if (!StableKey().IsMatch(key) || key.Length > 120 || title.Trim().Length is 0 or > 200) return "invalid_runner_event";
        if (!payload.TryGetProperty("fieldSources", out var sources) || sources.ValueKind != JsonValueKind.Object) return "sources_required";
        var urls = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in sources.EnumerateObject())
        {
            if (source.Value.ValueKind != JsonValueKind.String || source.Value.GetString() is not { Length: <= 2000 } url
                || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0) return "sources_required";
            urls[source.Name] = url;
        }
        if (urls.Count == 0) return "sources_required";
        var reported = new List<string>();
        if (finding.TryGetProperty("riskFlags", out var flags))
        {
            if (flags.ValueKind != JsonValueKind.Array || flags.GetArrayLength() > 50
                || flags.EnumerateArray().Any(f => f.ValueKind != JsonValueKind.String || f.GetString() is not { Length: >= 1 and <= 40 })) return "invalid_runner_event";
            reported = [.. flags.EnumerateArray().Select(f => f.GetString()!)];
        }
        var retryKey = $"runner:{run.Id}:{index}";
        if (await db.Proposals.AnyAsync(p => p.AgentRunId == run.Id && p.IdempotencyKey == retryKey, ct)) return null;
        var reference = Str(payload, "officialRef");
        var held = kind == "new_instrument"
            ? await db.Instruments.AnyAsync(i => i.Private && (i.StableKey == key || i.OfficialRef == reference), ct)
            : await db.Obligations.AnyAsync(o => o.Private && o.StableKey == key, ct);
        if (held) return "already_in_our_library";
        var facts = JsonSerializer.Serialize(payload.EnumerateObject().Where(p => p.Name != "fieldSources").ToDictionary(p => p.Name, p => p.Value), JsonOptions.Api);
        var proposal = new Proposal
        {
            Id = Guid.CreateVersion7(), Kind = kind, TargetType = "", Title = title.Trim(), Payload = facts,
            FieldSources = JsonSerializer.Serialize(urls, JsonOptions.Api), SourceLabel = title.Trim(), SourceUrl = urls.Values.First(),
            RiskFlags = [.. ContentScreen.ScreenAll(payload.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).Select(p => p.Value.GetString()!))
                .Union(reported).Union(read.Of(urls.Values)).Order(StringComparer.Ordinal)],
            Origin = "agent", AgentRunId = run.Id, Model = run.Model.Length <= 200 ? run.Model : run.Model[..200], IdempotencyKey = retryKey,
            Status = "open", RejectionCode = "", ReviewNote = "", IsBatch = false, RowCount = 0, CreatedAt = core.Now,
            ProposedByAgentId = run.AgentId, Private = true,
        };
        db.Proposals.Add(proposal);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("proposal.created", "proposal", proposal.Id, proposal.Title, $"Proposed: {proposal.Title}",
            After: new { kind, origin = proposal.Origin, agentRun = run.Id, riskFlags = proposal.RiskFlags, @private = true },
            Actor: new Actor(ActorType.Agent, run.AgentId, run.Agent.Key)), ct);
        log.LogInformation("Agent run {RunId} filed proposal {ProposalId}", run.Id, proposal.Id);
        return null;
    }
}
