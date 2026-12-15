using System.Net;
using System.Net.Sockets;
using System.Text;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Agents;

// Research requests (requests.py, AGT-05, D-98): the organisation asks one of its own agents to
// run now, check a registered source or a web address, or research a topic; the console asks
// the library's sweeper for a re-tag, answered by one batch proposal, never a direct edit. Every
// request opens a run (trigger `request`) through the one opener, and its status is its run's.
// Refusals come in Django's order and write nothing. What the organisation types stays with the
// request: screened, never logged or audited. A web address is untrusted (AGT-07).
public sealed class RequestsLogic(AppDb db, Caller caller, Auditor auditor, AgentsCore core, AgentsSettings settings, PageFetcher fetcher, ResearchUrlRate rate)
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
        var fetched = "";
        if (body.Url is { } url)
        {
            if (!rate.Take(core.Now, settings.UrlRatePerHour))
                throw Problems.Of("rate_limited", "Your organisation has checked many web addresses in the last hour. Try again later.");
            fetched = await fetcher.Fetch(url, ct);
        }
        await RefuseOverCap(true, ct);
        var request = new ResearchRequest
        {
            Id = Guid.CreateVersion7(), TenantAgentId = agent.Id, RequestedById = user.Id, Kind = body.Kind, Topic = body.Topic ?? "",
            SourceId = body.SourceId, Url = body.Url ?? "", FetchedText = fetched, ResultSummary = "", Status = "queued", CreatedAt = core.Now,
            RiskFlags = ContentScreen.ScreenAll([body.Topic ?? "", fetched]),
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

/// <summary>RESEARCH_URL_RATE_PER_HOUR web addresses an hour for the organisation, counted before the fetch.
/// Per instance: Redis is gone, and the research lock already lets one request through at a time.</summary>
public sealed class ResearchUrlRate
{
    private readonly Queue<DateTime> taken = new();

    public bool Take(DateTime now, int perHour)
    {
        lock (taken)
        {
            while (taken.Count > 0 && taken.Peek() <= now.AddHours(-1)) taken.Dequeue();
            if (taken.Count >= perHour) return false;
            taken.Enqueue(now);
            return true;
        }
    }
}

/// <summary>Fetches one web page for `check_url` (AGT-07): https on 443 to an all-public host, never a
/// standards publisher (D-45), each redirect checked as the first address was, connecting to the address
/// that was checked, the whole of it within RESEARCH_URL_TOTAL_SECONDS and RESEARCH_URL_MAX_BYTES.</summary>
public class PageFetcher(AgentsSettings settings)
{
    private static readonly int[] Redirects = [301, 302, 303, 307, 308];

    public async Task<string> Fetch(string url, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.UrlTotalSeconds));
        for (var hop = 0; hop <= settings.UrlMaxRedirects; hop++)
        {
            var (uri, address) = await Allowed(url, deadline.Token);
            (int Status, string Location, byte[] Body, string Charset) answer;
            try
            {
                answer = await Get(uri, address, deadline.Token);
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or SocketException)
            {
                ct.ThrowIfCancellationRequested();
                throw Problems.Of("url_unreachable", "That address could not be reached.");
            }
            if (Redirects.Contains(answer.Status) && answer.Location.Length > 0)
            {
                url = Uri.TryCreate(uri, answer.Location, out var next) ? next.ToString()
                    : throw NotAllowed("it redirects to an address that is not well formed.");
                continue;
            }
            if (answer.Status is < 200 or >= 300) throw Problems.Of("url_unreachable", "That address did not answer with a page.");
            Encoding encoding;
            try { encoding = Encoding.GetEncoding(answer.Charset); }
            catch (ArgumentException) { encoding = Encoding.UTF8; }
            return encoding.GetString(answer.Body).Replace("\0", "", StringComparison.Ordinal);
        }
        throw Problems.Of("url_unreachable", "That address redirects too many times.");
    }

    private static ProblemException NotAllowed(string reason) => Problems.Of("url_not_allowed", $"That address cannot be checked: {reason}");

    /// <summary>The address an address may be fetched at, or `url_not_allowed` / `url_unreachable`.</summary>
    public async Task<(Uri Uri, IPAddress Address)> Allowed(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) throw NotAllowed("it is not a well-formed address.");
        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        if (uri.Scheme != "https" || host.Length == 0 || uri.Port != 443 || uri.UserInfo.Length > 0)
            throw NotAllowed("only an https address on the standard port, with no user name, is checked.");
        if (settings.StandardsHosts.Any(listed => host == listed || host.EndsWith("." + listed, StringComparison.Ordinal)))
            throw NotAllowed("a standards publisher's pages are not fetched.");
        IPAddress[] addresses;
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal)) addresses = [literal];
        else
        {
            try { addresses = await Resolve(host, ct); }
            catch (SocketException) { addresses = []; }
        }
        if (addresses.Length == 0) throw Problems.Of("url_unreachable", "That address could not be reached.");
        if (!addresses.All(IsPublic)) throw NotAllowed("it is not on the public internet.");
        return (uri, addresses.OrderBy(a => a.ToString(), StringComparer.Ordinal).First());
    }

    protected virtual Task<IPAddress[]> Resolve(string host, CancellationToken ct) => Dns.GetHostAddressesAsync(host, ct);

    protected virtual async Task<(int Status, string Location, byte[] Body, string Charset)> Get(Uri uri, IPAddress address, CancellationToken ct)
    {
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(settings.UrlTimeoutSeconds),
            ConnectCallback = async (context, token) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(address, 443, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("seb-compliance-research/1");
        request.Headers.Accept.ParseAdd("text/html, text/plain");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var body = new MemoryStream();
        var buffer = new byte[64 * 1024];
        int read;
        while (body.Length < settings.UrlMaxBytes && (read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, settings.UrlMaxBytes - body.Length)), ct)) > 0)
            body.Write(buffer, 0, read);
        return ((int)response.StatusCode, response.Headers.Location?.ToString() ?? "", body.ToArray(), response.Content.Headers.ContentType?.CharSet ?? "utf-8");
    }

    /// <summary>Global unicast only, as Python's `is_global and not is_multicast`, with IPv4 inside IPv6 unwrapped.</summary>
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = ip.GetAddressBytes();
            var nat64 = b[0] == 0 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b && b[4..12].All(x => x == 0);
            var compatible = b[..12].All(x => x == 0);
            if (nat64 || compatible) ip = new IPAddress(b[12..]);
        }
        var bytes = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var (a, b1, c) = (bytes[0], bytes[1], bytes[2]);
            return !(a == 0 || a == 10 || a == 127 || a >= 224
                || (a == 100 && b1 >= 64 && b1 < 128) || (a == 169 && b1 == 254) || (a == 172 && b1 >= 16 && b1 < 32)
                || (a == 192 && b1 == 0 && (c == 0 || c == 2)) || (a == 192 && b1 == 168) || (a == 198 && (b1 == 18 || b1 == 19))
                || (a == 198 && b1 == 51 && c == 100) || (a == 203 && b1 == 0 && c == 113));
        }
        // IPv6: 2000::/3 only, less documentation (2001:db8::/32), IETF assignments (2001::/23) and 6to4 (2002::/16).
        return (bytes[0] & 0xe0) == 0x20
            && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8)
            && !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] < 0x02)
            && !(bytes[0] == 0x20 && bytes[1] == 0x02);
    }
}
