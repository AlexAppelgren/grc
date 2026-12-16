using System.Net;
using System.Security.Cryptography;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

/// <summary>
/// The gateway's only way out (ADR 0077): an HTTP client that speaks through the egress proxy and
/// nothing else. It takes no proxy, credentials or certificates from the environment, follows no
/// redirect on its own, keeps no cookies and sends no trace header. The proxy resolves the name
/// and connects, so nothing in the app resolves or dials an outside address. Without a proxy
/// there is no client: a fetch fails rather than go out directly.
/// </summary>
public sealed class FetchEgress(HttpMessageHandler? handler) : IDisposable
{
    public HttpMessageInvoker? Client { get; } = handler is null ? null : new HttpMessageInvoker(handler);

    public static FetchEgress ThroughProxy(FetchSettings settings) => new(Handler(settings));

    internal static SocketsHttpHandler? Handler(FetchSettings settings) => settings.EgressProxyUrl.Length == 0 ? null : new SocketsHttpHandler
    {
        Proxy = new WebProxy(settings.EgressProxyUrl),
        UseProxy = true,
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        ActivityHeadersPropagator = null,
        ConnectTimeout = TimeSpan.FromSeconds(settings.TimeoutSeconds),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public void Dispose() => Client?.Dispose();
}

/// <summary>How one fetch ended: done, refused or failed, with the stable reason and what was read.</summary>
public sealed record FetchOutcome(string Status, string ReasonCode = "", string? FinalUrl = null, int? HttpStatus = null, string ContentType = "", string Sha256 = "", PageRead? Page = null);

/// <summary>
/// The fetcher (AGT-07, D-157, ADR 0077): the only code that fetches a page for an agent, and it
/// has no model in it. It runs in the worker. Each loop claims one queued row with SKIP LOCKED,
/// so two fetchers never take the same row, fetches it outside any transaction, and stores the
/// outcome with its audit row in one. Every redirect is checked as the first address was. A fetch
/// is never retried: the agent asks again if it wants to. A row left fetching longer than
/// FETCH_STUCK_MINUTES (a worker that stopped mid-fetch) is ended as failed by the fetcher itself.
/// A log line names the host and the outcome, never the page.
/// </summary>
public sealed class SourceFetcher(IServiceScopeFactory scopes, FetchSettings settings, FetchEgress egress, TimeProvider clock, ILogger<SourceFetcher> log) : BackgroundService
{
    public const string UserAgent = "ComplianceWatch-SourceGateway/1";
    public static readonly Actor Fetcher = Actor.System("source fetcher");
    private static readonly int[] Redirects = [301, 302, 303, 307, 308];
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StuckCheck = TimeSpan.FromSeconds(30);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var loops = Enumerable.Range(0, settings.Concurrency).Select(_ => Forever(FetchNext, Idle, stoppingToken)).ToList();
        loops.Add(Forever(async ct => { await FailStuck(ct); return false; }, StuckCheck, stoppingToken));
        return Task.WhenAll(loops);
    }

    private async Task Forever(Func<CancellationToken, Task<bool>> step, TimeSpan idle, CancellationToken stopping)
    {
        await Task.Yield();
        while (!stopping.IsCancellationRequested)
        {
            var worked = false;
            try
            {
                worked = await step(stopping);
            }
            catch (Exception e) when (!stopping.IsCancellationRequested)
            {
                // The database was out of reach: the loop waits and goes on, and a row it had claimed is ended by the stuck check.
                log.LogError("The source fetcher failed with {Error}", e.GetType().Name);
            }
            if (!worked) await Task.Delay(idle, clock, stopping);
        }
    }

    /// <summary>Claims the oldest queued fetch, carries it out and stores the outcome. False when nothing is queued.</summary>
    public async Task<bool> FetchNext(CancellationToken ct)
    {
        if (await Claim(ct) is not { } row) return false;
        var outcome = await Fetch(row.Url, ct);
        await Store(row.Id, outcome, ct);
        return true;
    }

    /// <summary>One statement takes the row and marks it, so a second fetcher skips it.</summary>
    public async Task<SourceFetch?> Claim(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var now = clock.GetUtcNow().UtcDateTime;
        var claimed = await db.SourceFetches.FromSql($"""
            UPDATE source_fetch SET status = 'fetching', started_at = {now}
            WHERE id = (SELECT id FROM source_fetch WHERE status = 'queued' ORDER BY requested_at, id LIMIT 1 FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).ToListAsync(ct);
        return claimed.SingleOrDefault();
    }

    /// <summary>Ends every fetch that has been under way longer than FETCH_STUCK_MINUTES as failed, each with its audit row.</summary>
    public async Task<int> FailStuck(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var auditor = scope.ServiceProvider.GetRequiredService<Auditor>();
        var cutoff = clock.GetUtcNow().UtcDateTime.AddMinutes(-settings.StuckMinutes);
        return await db.InTransaction(async () =>
        {
            var stuck = await db.SourceFetches.FromSql($"SELECT * FROM source_fetch WHERE status = 'fetching' AND started_at < {cutoff} ORDER BY started_at, id FOR UPDATE SKIP LOCKED")
                .AsTracking().ToListAsync(ct);
            foreach (var row in stuck) await End(db, auditor, row, new FetchOutcome("failed", "stuck"), ct);
            return stuck.Count;
        }, ct);
    }

    private async Task Store(Guid id, FetchOutcome outcome, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var auditor = scope.ServiceProvider.GetRequiredService<Auditor>();
        await db.InTransaction(async () =>
        {
            // A fetch the stuck check already ended keeps that ending.
            var row = await db.SourceFetches.FromSql($"SELECT * FROM source_fetch WHERE id = {id} AND status = 'fetching' FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct);
            if (row is not null) await End(db, auditor, row, outcome, ct);
        }, ct);
    }

    private async Task End(AppDb db, Auditor auditor, SourceFetch row, FetchOutcome outcome, CancellationToken ct)
    {
        var page = outcome.Page ?? PageRead.Nothing;
        row.Status = outcome.Status;
        row.ReasonCode = outcome.ReasonCode;
        row.FinalUrl = outcome.FinalUrl;
        row.HttpStatus = outcome.HttpStatus;
        row.ContentType = outcome.ContentType;
        row.Sha256 = outcome.Sha256;
        row.Text = page.Text;
        row.Links = PageReader.LinksJson(page.Links);
        row.RiskFlags = [.. page.RiskFlags];
        row.Truncated = page.Truncated;
        row.FinishedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        var host = SourceAddress.Host(row.Url);
        // The address and the outcome, never the page: its length and its hash stand for it.
        await auditor.Record(new AuditEntry("source_fetch.finished", "source_fetch", row.Id, host, $"The source gateway ended a fetch of {host}: {row.Status}.",
            Before: new { status = "fetching" },
            After: new
            {
                agentRunId = row.AgentRunId, url = row.Url, finalUrl = row.FinalUrl, status = row.Status, reasonCode = row.ReasonCode, httpStatus = row.HttpStatus,
                contentType = row.ContentType, sha256 = row.Sha256, riskFlags = row.RiskFlags, truncated = row.Truncated, characters = page.Text.Length, links = page.Links.Count,
            },
            Actor: Fetcher), ct);
        log.LogInformation("Source fetch {Id} of {Host} ended {Status} {Reason}", row.Id, LogSafe.OneLine(host), row.Status, row.ReasonCode);
    }

    /// <summary>Fetches one address through the proxy: GET only, at most FETCH_MAX_REDIRECTS redirects each checked as the first address was, the whole of it within FETCH_TIMEOUT_SECONDS and FETCH_MAX_BYTES.</summary>
    public async Task<FetchOutcome> Fetch(string requested, CancellationToken stopping)
    {
        if (egress.Client is not { } client) return new FetchOutcome("failed", "egress_not_configured");
        // The allowlist may have changed since the request was queued.
        var (current, reason) = SourceAddress.Check(requested, settings.AllowedHosts);
        if (current is null) return new FetchOutcome("refused", reason);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try
        {
            for (var hop = 0; hop <= settings.MaxRedirects; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                request.Headers.UserAgent.ParseAdd(UserAgent);
                request.Headers.Accept.ParseAdd("*/*");
                using var response = await client.SendAsync(request, deadline.Token);
                var status = (int)response.StatusCode;
                if (Redirects.Contains(status) && response.Headers.TryGetValues("Location", out var locations))
                {
                    var next = Uri.TryCreate(new Uri(current), locations.First(), out var joined) ? joined.AbsoluteUri : null;
                    var from = current;
                    (current, reason) = SourceAddress.Check(next, settings.AllowedHosts);
                    if (current is null) return new FetchOutcome("refused", "redirect_" + reason, from, status);
                    continue;
                }
                // A site that meets an automated client with a browser challenge sends a script in place of the page. AWS WAF and
                // Cloudflare each mark that answer with a header. An agent must not read it as a page that says nothing.
                if (response.Headers.Contains("x-amzn-waf-action") || (response.Headers.TryGetValues("cf-mitigated", out var mitigated) && mitigated.Contains("challenge")))
                    return new FetchOutcome("failed", "bot_challenge", current, status);
                var header = response.Content.Headers.TryGetValues("Content-Type", out var types) ? types.First() : "";
                if (header.Length > 200) header = header[..200];
                if (await Body(response, deadline.Token) is not { } body) return new FetchOutcome("refused", "body_too_large", current, status, PageReader.MediaType(header));
                return await Read(current, status, header, body, stopping);
            }
            return new FetchOutcome("refused", "too_many_redirects", current);
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return new FetchOutcome("failed", "timeout");
        }
        catch (HttpRequestException e)
        {
            return new FetchOutcome("failed", e.HttpRequestError switch
            {
                HttpRequestError.ProxyTunnelError => "proxy_refused",
                HttpRequestError.NameResolutionError => "dns_failed",
                HttpRequestError.SecureConnectionError => "tls_failed",
                HttpRequestError.ConnectionError => "connect_failed",
                _ => "fetch_error",
            });
        }
        catch (IOException)
        {
            return new FetchOutcome("failed", "connection_lost");
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException)
        {
            // The handler undoes gzip and deflate (InvalidDataException) and brotli (InvalidOperationException) as the
            // body is read: a body that is not what its encoding says is a failed fetch, not an error of the fetcher.
            return new FetchOutcome("failed", "decode_failed", current);
        }
    }

    /// <summary>The body, or null when it is larger than FETCH_MAX_BYTES. Reading stops at the cap, so a body that never ends costs no more than the cap.</summary>
    private async Task<byte[]?> Body(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var body = new MemoryStream();
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (body.Length + read > settings.MaxBytes) return null;
            body.Write(buffer, 0, read);
        }
        return body.ToArray();
    }

    /// <summary>Reduces the body to what an agent may read, on a thread of its own and within FETCH_PARSE_SECONDS. An answer of 400 or above keeps its status and no text.</summary>
    private async Task<FetchOutcome> Read(string finalUrl, int status, string contentType, byte[] body, CancellationToken stopping)
    {
        var done = new FetchOutcome("done", "", finalUrl, status, PageReader.MediaType(contentType), Convert.ToHexStringLower(SHA256.HashData(body)));
        if (status >= 400) return done;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.ParseSeconds));
        var token = deadline.Token;
        try
        {
            var page = await Task.Factory.StartNew(() => PageReader.Read(finalUrl, contentType, body, settings, token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return done with { Page = page };
        }
        catch (FetchRefusedException refused)
        {
            return done with { Status = "refused", ReasonCode = refused.Code };
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            return done with { Status = "failed", ReasonCode = "parse_timeout" };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A parser's error on a document it could not read. Its type is logged; its message may quote the page.
            log.LogWarning("A fetched body from {Host} could not be read: {Error}", LogSafe.OneLine(SourceAddress.Host(finalUrl)), e.GetType().Name);
            return done with { Status = "failed", ReasonCode = "parse_error" };
        }
    }
}

/// <summary>
/// The gateway's table is a queue and a cache, not a record (ADR 0077): once a day whole rows
/// older than FETCH_RETENTION_DAYS are deleted. The audit rows of each fetch stay.
/// </summary>
public sealed class SourceFetchRetention(AppDb db, Auditor auditor, FetchSettings settings, TimeProvider clock) : IScheduledJob
{
    public string Name => "agents.source_fetch_retention";
    public TimeSpan Every => TimeSpan.FromDays(1);

    public async Task Run(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-settings.RetentionDays);
        // The scheduler runs a job with no transaction around it: the deletion and its audit row share this one.
        await db.InTransaction(async () =>
        {
            var deleted = await db.SourceFetches.Where(f => f.RequestedAt < cutoff).ExecuteDeleteAsync(ct);
            if (deleted == 0) return;
            await auditor.Record(new AuditEntry("source_fetch.purged", "source_fetch", null, "Source fetches", $"{deleted} source fetches older than {settings.RetentionDays} days were deleted.",
                After: new { deleted, olderThan = cutoff, retentionDays = settings.RetentionDays }, Actor: SourceFetcher.Fetcher), ct);
        }, ct);
    }
}
