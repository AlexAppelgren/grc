using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using ComplianceWatch.Platform;

namespace ComplianceWatch.Modules.Agents;

// Research requests (requests.py, AGT-05, D-98): the organisation asks one of its own agents to
// run now, check a registered source or a web address, or research a topic; the console asks
// the library's sweeper for a re-tag, answered by one batch proposal, never a direct edit. Every
// request opens a run (trigger `request`) through the one opener, and its status is its run's.
// Refusals come in Django's order and write nothing. What the organisation types stays with the
// request: screened, never logged or audited. A web address is untrusted (AGT-07).
public sealed class RequestsLogic(AppDb db, Caller caller, Auditor auditor, AgentsCore core, AgentsSettings settings, FetchSettings fetch)
{
    public const string RetagAgent = "watch-sweeper";
    private static readonly Dictionary<string, string?> FieldOf = new()
    {
        ["run_now"] = null, ["check_source"] = "sourceId", ["check_url"] = "url", ["research_topic"] = "topic",
    };

    private IQueryable<ResearchRequest> Requests() => db.ResearchRequests.Include(r => r.RequestedBy).Include(r => r.AgentRuns);

    private static ResearchRequestOut Out(ResearchRequest r)
    {
        var run = r.AgentRuns.OrderByDescending(x => x.StartedAt).ThenByDescending(x => x.Id.ToString()).FirstOrDefault();
        var status = run is null ? r.Status : run.Status switch { "running" => "running", "succeeded" => "done", _ => "failed" };
        return new ResearchRequestOut(r.Id, r.Kind, r.TenantAgentId, AgentsCore.Blank(r.Topic), r.SourceId, AgentsCore.Blank(r.Url), status,
            new NamedRef(r.RequestedBy.Id, r.RequestedBy.Name), r.CreatedAt, run?.FinishedAt, r.BatchProposalId);
    }

    public async Task<ResearchRequestPage> List((int Limit, int Offset) page, CancellationToken ct)
    {
        var query = Requests().Where(r => r.Kind != "retag").OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id);
        var rows = await query.Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new ResearchRequestPage(rows.Select(Out).ToList(), await db.ResearchRequests.CountAsync(r => r.Kind != "retag", ct));
    }

    public async Task<ResearchRequestOut> GetRetag(Guid id, CancellationToken ct) =>
        Out(await Requests().FirstOrDefaultAsync(r => r.Id == id && r.Kind == "retag" && r.TenantAgentId == null, ct) ?? throw Problems.NotFound());

    public async Task<ResearchRequestOut> Create(ResearchRequestInput body, OwnAgentsLogic own, CancellationToken ct)
    {
        if (!await db.TenantAgents.AnyAsync(ct))
            throw new ProblemException(409, "no_tenant_agent", "Your organisation has no agent of its own to ask. Add one first: the library team's agents take no requests.");
        var agent = await own.Own(body.TenantAgentId, false, ct);
        CheckFields(body);
        if (body.SourceId is { } sourceId && !(await db.Sources.FirstOrDefaultAsync(s => s.Id == sourceId, ct) ?? throw Problems.NotFound()).Active)
            throw Problems.Of("source_not_checked", "The agents do not check that source, so an agent cannot check it now.");
        var user = await core.Person(caller.RequireUserId(), ct);
        if (!await core.TryLock("research_requests", ct))
            throw new ProblemException(429, "research_in_progress", "Your organisation's previous request is still being made. Try again when it has finished.");
        var (start, end) = await core.Month(ct);
        if (await db.ResearchRequests.CountAsync(r => r.Kind != "retag" && r.CreatedAt >= start && r.CreatedAt < end, ct) >= settings.ResearchPerMonth)
            throw new ProblemException(429, "plan_limit_reached", $"Your organisation has made its {settings.ResearchPerMonth} research requests for this month.");
        await core.EnsureAiEnabled(ct);
        OwnAgentsLogic.RefuseStopped(agent);
        await RefuseOverCap(false, ct);
        var url = body.Url is { } asked ? CheckedUrl(asked, fetch.AllowedHosts, settings.StandardsHosts) : "";
        await RefuseOverCap(true, ct);
        var request = new ResearchRequest
        {
            Id = Guid.CreateVersion7(), TenantAgentId = agent.Id, RequestedById = user.Id, Kind = body.Kind, Topic = body.Topic ?? "",
            SourceId = body.SourceId, Url = url, FetchedText = "", ResultSummary = "", Status = "queued", CreatedAt = core.Now,
            RiskFlags = ContentScreen.ScreenAll([body.Topic ?? ""]),
        };
        db.ResearchRequests.Add(request);
        await db.SaveChangesAsync(ct);
        var run = await core.Open(new AgentsCore.OpenRequest(await core.Pin(agent.Agent, ct), "request", AgentsCore.UserActor(user), agent, user.Id,
            core.RunBudgetLimit, Research: request), ct);
        await Opened(request, run, AgentsCore.UserActor(user), agent.Agent.Key, ct);
        return Out(await Requests().SingleAsync(r => r.Id == request.Id, ct));
    }

    public async Task<ResearchRequestOut> CreateRetag(RetagRequestInput body, CancellationToken ct)
    {
        if (body.Topic is null || body.Topic.Trim().Length == 0 || body.Topic.Length > settings.TopicMaxChars)
            throw Problems.Invalid("topic", "length", $"topic is between 1 and {settings.TopicMaxChars} characters.");
        var user = await core.Person(caller.RequireUserId(), ct);
        var sweeper = await db.Agents.SingleAsync(a => a.Key == RetagAgent && a.Scope == "platform", ct);
        var request = new ResearchRequest
        {
            Id = Guid.CreateVersion7(), RequestedById = user.Id, Kind = "retag", Topic = body.Topic, Url = "", FetchedText = "", ResultSummary = "",
            Status = "queued", CreatedAt = core.Now, RiskFlags = ContentScreen.ScreenAll([body.Topic]),
        };
        db.ResearchRequests.Add(request);
        await db.SaveChangesAsync(ct);
        var run = await core.OpenPlatformRun(sweeper, "request", AgentsCore.UserActor(user), user.Id, request, ct);
        await Opened(request, run, AgentsCore.UserActor(user), RetagAgent, ct);
        return await GetRetag(request.Id, ct);
    }

    /// <summary>Record the request: its kind, agent and flags, and never its text.</summary>
    public async Task Opened(ResearchRequest request, AgentRun run, Actor actor, string agentKey, CancellationToken ct)
    {
        await db.ResearchRequests.Where(r => r.Id == request.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, run.Status == "running" ? "running" : "failed"), ct);
        await auditor.Record(new AuditEntry("research_request.created", "research_request", request.Id, agentKey,
            $"{actor.Label} asked {agentKey} for a {request.Kind} request.",
            After: new { kind = request.Kind, tenantAgent = request.TenantAgentId, source = request.SourceId, scopeItem = request.ScopeItemId, run = run.Id, riskFlags = request.RiskFlags },
            Actor: actor), ct);
    }

    private async Task RefuseOverCap(bool lockSpend, CancellationToken ct)
    {
        if (!await core.FitsTheCap(core.RunBudgetLimit, lockSpend, ct))
            throw Problems.Of("budget_cap_reached", "This run could cost more than is left of this month's cap, or no cap is set.");
    }

    /// <summary>
    /// The address of a `check_url` request as the source gateway will fetch it (D-157, ADR 0077).
    /// The API fetches nothing itself: the agent asks the gateway for the page under its run, so
    /// the address passes the gateway's own rule here, before a run is opened, and a standards
    /// publisher's pages are never fetched (D-45).
    /// </summary>
    internal static string CheckedUrl(string asked, IReadOnlyList<string> allowedHosts, IReadOnlyList<string> standardsHosts)
    {
        var host = SourceAddress.Host(asked.Trim()).ToLowerInvariant().TrimEnd('.');
        if (standardsHosts.Any(listed => host == listed || host.EndsWith("." + listed, StringComparison.Ordinal)))
            throw Problems.Of("url_not_allowed", "That address cannot be checked: a standards publisher's pages are not fetched.");
        var (url, reason) = SourceAddress.Check(asked, allowedHosts);
        return url ?? throw Problems.Of("url_not_allowed", reason == "host_not_allowed"
            ? "That address cannot be checked: its site is not one of the sources this service fetches."
            : "That address cannot be checked: give an https address on the standard port, with a host name and no user name.");
    }

    private void CheckFields(ResearchRequestInput body)
    {
        if (!FieldOf.TryGetValue(body.Kind ?? "", out var wanted))
            throw Problems.Invalid("kind", "invalid", "kind is run_now, check_source, check_url or research_topic.");
        foreach (var (field, given) in new[] { ("sourceId", body.SourceId is not null), ("url", body.Url is not null), ("topic", body.Topic is not null) })
        {
            if (field == wanted && !given) throw Problems.Of("validation_error", $"A {body.Kind} request needs `{field}`.");
            if (field != wanted && given) throw Problems.Of("validation_error", $"A {body.Kind} request takes no `{field}`.");
        }
        if (body.Topic is { } topic && (topic.Length == 0 || topic.Length > settings.TopicMaxChars))
            throw Problems.Invalid("topic", "length", $"topic is between 1 and {settings.TopicMaxChars} characters.");
        if (body.Url is { Length: > 2000 }) throw Problems.Invalid("url", "length", "url is at most 2000 characters.");
    }
}
