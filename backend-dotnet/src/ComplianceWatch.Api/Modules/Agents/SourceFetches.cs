using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

// The source gateway's door (AGT-07, D-157, ADR 0077). An agent never reaches the internet: it
// asks here for a page under its own open run, and the worker's fetcher, which has no model in
// it, is the only code that goes out. The address is checked here, at the trust boundary, before
// anything is queued; a refused address is recorded as refused and never fetched. The run's
// fetch budget (max_fetches_per_run of the definition version the run is pinned to) is counted
// under the lock on the run, so two requests cannot both take the last fetch. Every request
// counts: refused ones and the ones answered from the cache too.
public sealed class SourceFetchLogic(AppDb db, Caller caller, Auditor auditor, AgentsSettings agents, FetchSettings settings, TimeProvider clock, ILogger<SourceFetchLogic> log)
{
    public const string Budget = "max_fetches_per_run";

    public async Task<SourceFetchOut> Request(SourceFetchInput body, string? idempotencyKey, CancellationToken ct)
    {
        var key = (idempotencyKey ?? "").Trim();
        if (key.Length > 64) throw Problems.Invalid("Idempotency-Key", "too_long", "An Idempotency-Key is at most 64 characters.");
        if (body.Url is null) throw Problems.Invalid("url", "required", "url is the address to fetch.");
        var run = await Watch.Runs.RequireOpen(db, caller, body.AgentRunId, ct);
        var machine = caller.MachineId!.Value;
        var (url, reason) = SourceAddress.Check(body.Url, settings.AllowedHosts);
        var stored = url ?? SourceAddress.Shown(body.Url);
        if (key.Length > 0 && await db.SourceFetches.FirstOrDefaultAsync(f => f.MachinePrincipalId == machine && f.IdempotencyKey == key, ct) is { } earlier)
        {
            if (earlier.AgentRunId != run.Id || earlier.Url != stored)
                throw Problems.Of("idempotency_conflict", "This Idempotency-Key was already used to ask for a different fetch.");
            await auditor.Record(new AuditEntry("source_fetch.replayed", "source_fetch", earlier.Id, SourceAddress.Host(earlier.Url),
                "A retried request answered the fetch it already asked for.", After: new { status = earlier.Status }), ct);
            return Out(earlier);
        }

        var allowed = await Allowed(run, ct);
        if (allowed is null)
            throw Problems.Of("fetch_budget_not_set", "The definition version this run is pinned to states no fetch budget, so the run fetches nothing.");
        if (await db.SourceFetches.CountAsync(f => f.AgentRunId == run.Id, ct) >= allowed)
            throw Problems.Of("fetch_budget_exhausted", $"This run has asked for its {allowed} fetches, the most one run may ask for. Work with what it has read.");

        var now = clock.GetUtcNow().UtcDateTime;
        var row = new SourceFetch
        {
            Id = Guid.CreateVersion7(), AgentRunId = run.Id, MachinePrincipalId = machine, Url = stored, Status = "queued", IdempotencyKey = key, RequestedAt = now,
        };
        if (url is null)
        {
            row.Status = "refused";
            row.ReasonCode = reason;
            row.FinishedAt = now;
        }
        else if (await Cached(url, now, ct) is { } hit)
        {
            row.Status = "done";
            row.ServedFromId = hit.Id;
            row.FinalUrl = hit.FinalUrl;
            row.HttpStatus = hit.HttpStatus;
            row.ContentType = hit.ContentType;
            row.Sha256 = hit.Sha256;
            row.Text = hit.Text;
            row.Links = hit.Links;
            row.RiskFlags = hit.RiskFlags;
            row.Truncated = hit.Truncated;
            row.StartedAt = now;
            row.FinishedAt = now;
        }
        db.SourceFetches.Add(row);
        await db.SaveChangesAsync(ct);
        var host = SourceAddress.Host(row.Url);
        // The address and what became of the request, never a page.
        await auditor.Record(new AuditEntry("source_fetch.requested", "source_fetch", row.Id, host, $"{caller.Label} asked the source gateway for a page: {row.Status}.",
            After: new { agentRunId = run.Id, url = row.Url, status = row.Status, reasonCode = row.ReasonCode, servedFromId = row.ServedFromId }), ct);
        log.LogInformation("Source fetch {Id} of {Host} requested: {Status} {Reason}", row.Id, LogSafe.OneLine(host), row.Status, row.ReasonCode);
        return Out(row);
    }

    /// <summary>One fetch of the caller's own; any other reads as not found.</summary>
    public async Task<SourceFetchOut> Get(Guid id, CancellationToken ct)
    {
        var row = await db.SourceFetches.FirstOrDefaultAsync(f => f.Id == id && f.MachinePrincipalId == caller.MachineId, ct);
        return row is null ? throw Problems.NotFound() : Out(row);
    }

    /// <summary>The fetches the run's pinned definition version allows, or null when it states none or the build does not ship it.</summary>
    private async Task<int?> Allowed(AgentRun run, CancellationToken ct)
    {
        var pinned = await db.AgentVersions.Where(v => v.Id == run.AgentVersionId).Select(v => new { v.Agent.Key, v.VersionNumber }).FirstOrDefaultAsync(ct);
        if (pinned is null) return null;
        var budgets = DefinitionReader.Budgets(Path.Combine(agents.DefinitionsDir, pinned.Key, $"v{pinned.VersionNumber}", "definition.yaml"));
        return budgets.TryGetValue(Budget, out var allowed) ? allowed : null;
    }

    /// <summary>The newest fetch of this address that went out, ended done with an answer below 400 and is younger than
    /// FETCH_CACHE_MINUTES. A site's refusal or error (a 429, a 503) is no page: the next request asks the site again.</summary>
    private async Task<SourceFetch?> Cached(string url, DateTime now, CancellationToken ct)
    {
        if (settings.CacheMinutes == 0) return null;
        var since = now.AddMinutes(-settings.CacheMinutes);
        return await db.SourceFetches.Where(f => f.Url == url && f.Status == "done" && f.HttpStatus < 400 && f.ServedFromId == null && f.FinishedAt >= since)
            .OrderByDescending(f => f.FinishedAt).FirstOrDefaultAsync(ct);
    }

    private static SourceFetchOut Out(SourceFetch f) => new(
        f.Id, f.AgentRunId, f.Status, AgentsCore.Blank(f.ReasonCode), f.Url, f.FinalUrl, f.HttpStatus, f.ContentType, f.Sha256, f.RiskFlags, f.Truncated,
        JsonSerializer.Deserialize<List<string>>(f.Links) ?? [], f.Text, f.ServedFromId, f.RequestedAt, f.StartedAt, f.FinishedAt);
}

/// <summary>
/// What the gateway's screen found on the pages a filing cites (AGT-07, ADR 0077). The app reads its own
/// fetch rows for it and takes no agent's word: the agent that read a flagged page is the one a page may
/// have talked round. The pages are those the filing's agent read: the fetches of the run the filing names
/// or, when it names no run, the fetches its machine principal asked for within FETCH_RETENTION_DAYS.
/// A person's filing has neither and matches nothing.
/// </summary>
public sealed class FetchedFlags(AppDb db, FetchSettings settings, TimeProvider clock)
{
    public async Task<FlaggedPages> For(Guid? runId, Guid? machineId, CancellationToken ct)
    {
        if (runId is null && machineId is null) return FlaggedPages.None;
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-settings.RetentionDays);
        var fetches = runId is { } run
            ? db.SourceFetches.FromSql($"SELECT * FROM source_fetch WHERE agent_run_id = {run} AND cardinality(risk_flags) > 0")
            : db.SourceFetches.FromSql($"SELECT * FROM source_fetch WHERE machine_principal_id = {machineId} AND requested_at >= {since} AND cardinality(risk_flags) > 0");
        var flagged = await fetches.Select(f => new { f.Url, f.FinalUrl, f.RiskFlags }).ToListAsync(ct);
        return new FlaggedPages(flagged.SelectMany(f => new[] { f.Url, f.FinalUrl }.OfType<string>().Distinct(StringComparer.Ordinal)
            .SelectMany(address => f.RiskFlags.Select(flag => (address, flag)))).ToLookup(p => p.address, p => p.flag, StringComparer.Ordinal));
    }
}

/// <summary>The flagged pages an agent read, by the address a fetch asked for and the address it ended at.</summary>
public sealed class FlaggedPages(ILookup<string, string> byAddress)
{
    public static readonly FlaggedPages None = new(Array.Empty<string>().ToLookup(a => a));

    /// <summary>The flags on the pages these addresses name, sorted. An address is compared as the gateway stores one
    /// (SourceAddress.Normalised: https, lower-case host, no fragment); text that is no such address names no page.</summary>
    public List<string> Of(IEnumerable<string?> cited) =>
        [.. cited.Select(SourceAddress.Normalised).OfType<string>().SelectMany(address => byAddress[address]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
}
