using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ComplianceWatch.Modules.Watch;

/// <summary>
/// The calendar subscription: one person's revocable address onto the roadmap (HOM-04, D-52,
/// ADR 0045). The token in the address is a credential, because a calendar client sends no
/// header: a 256-bit secret shown once and kept as a prefix beside its SHA-256; at most
/// CALENDAR_FEEDS_PER_USER working addresses; minting needs a recent sign-in or a fresh
/// step-up; unknown, malformed, revoked and expired tokens share one 404; every fetch
/// re-checks membership and roadmap.read, and an address idle for CALENDAR_FEED_IDLE_DAYS is
/// stopped wherever it is next read. No token, prefix or secret reaches a log, an audit row or
/// an error body. Events carry library facts only, never anything of the organisation's (AC-TEN1).
/// </summary>
public sealed class CalendarLogic(AppDb db, Caller caller, Auditor auditor, WatchSettings settings, Platform.Settings platform,
    TimeProvider clock, IMemoryCache cache)
{
    public const string IcsPath = "/api/v1/calendar/feed.ics";
    public const int TokenMaxLength = 128;
    private const int PrefixLength = 16;
    private const string Subject = "Calendar subscription";

    private static HomeCalendarFeed Out(CalendarFeed f) => new(f.Id, f.CreatedAt, f.LastUsedAt, f.RevokedAt);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>The caller's own subscriptions: every working one and the newest CALENDAR_FEED_REVOKED_SHOWN stopped ones. Idle ones are stopped first.</summary>
    public Task<List<HomeCalendarFeed>> List(CancellationToken ct) => db.InTransaction(async () =>
    {
        var user = caller.UserId!.Value;
        await Live(user, ct);
        var mine = db.CalendarFeeds.Where(f => f.UserId == user);
        var stopped = await mine.Where(f => f.RevokedAt != null).OrderByDescending(f => f.RevokedAt).ThenBy(f => f.Id)
            .Take(settings.CalendarFeedRevokedShown).ToListAsync(ct);
        var live = await mine.Where(f => f.RevokedAt == null).OrderByDescending(f => f.CreatedAt).ThenBy(f => f.Id).ToListAsync(ct);
        return live.Concat(stopped).Select(Out).ToList();
    }, ct);

    /// <summary>
    /// Mint one address and show it once. A session made within the step-up window, or one that
    /// has just confirmed with Entra ID, may subscribe: the address outlives the session. The
    /// membership row is locked before counting, so two calls cannot both mint the last one.
    /// </summary>
    public async Task<HomeCalendarFeedCreated> Create(HttpContext http, CancellationToken ct)
    {
        var stepUp = await RecentSignIn(ct) ? null : (Guid?)Gates.EnforceStepUp(http);
        var user = caller.UserId!.Value;
        await db.Database.ExecuteSqlAsync($"SELECT id FROM membership WHERE user_id = {user} FOR UPDATE", ct);
        if ((await Live(user, ct)).Count >= settings.CalendarFeedsPerUser)
            throw Problems.Of("feed_limit_reached",
                $"You already have {settings.CalendarFeedsPerUser} calendar subscriptions. Stop one you no longer use and then subscribe again.");
        var prefix = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(PrefixLength / 2));
        var secret = Base64Url(RandomNumberGenerator.GetBytes(32));
        var feed = new CalendarFeed { Id = Guid.CreateVersion7(), UserId = user, TokenPrefix = prefix, TokenHash = Hash(secret), CreatedAt = Now };
        db.CalendarFeeds.Add(feed);
        await auditor.Record(new AuditEntry("calendar_feed.created", "calendar_feed", feed.Id, Subject,
            "Subscribed a calendar client to the roadmap.", After: new { createdAt = feed.CreatedAt }, StepUpEventId: stepUp), ct);
        var url = $"{platform.AppBaseUrl.TrimEnd('/')}{IcsPath}?token={Uri.EscapeDataString($"{prefix}.{secret}")}";
        return new HomeCalendarFeedCreated(Out(feed), url);
    }

    private async Task<bool> RecentSignIn(CancellationToken ct)
    {
        if (caller.SessionId is not { } session) return false;
        var since = Now.AddMinutes(-platform.StepUpFreshnessMinutes);
        return await db.UserSessions.AnyAsync(s => s.Id == session && s.UserId == caller.UserId && s.RevokedAt == null && s.CreatedAt >= since, ct);
    }

    /// <summary>Stop one of the caller's own addresses. Another person's and an unknown id both answer 404; a second stop succeeds and is audited.</summary>
    public async Task Revoke(Guid feedId, CancellationToken ct)
    {
        var feed = await db.CalendarFeeds.FirstOrDefaultAsync(f => f.Id == feedId && f.UserId == caller.UserId, ct) ?? throw Problems.NotFound();
        var stopped = await Stop(feed, ct);
        await auditor.Record(new AuditEntry("calendar_feed.revoked", "calendar_feed", feed.Id, Subject, "Stopped a calendar subscription.",
            Before: new { revokedAt = stopped ? null : feed.RevokedAt }, After: new { revokedAt = feed.RevokedAt }), ct);
    }

    /// <summary>
    /// The subscribed roadmap as iCalendar. The address is the whole credential, so: shape,
    /// a per-prefix rate limit, prefix lookup, a constant-time compare of the secret's SHA-256;
    /// then still granted (an owner who left, lost roadmap.read or let it go idle stops it now,
    /// with a system-actor audit row); one 404 for all of it. A throttled feed_used security
    /// log row with no address and no IP.
    /// </summary>
    public async Task<string> Ics(string token, CancellationToken ct)
    {
        var parts = token.Trim().Split('.', 2);
        if (token.Length > TokenMaxLength || parts.Length != 2 || parts[0].Length != PrefixLength || parts[1].Length == 0)
            throw Problems.NotFound();
        RateLimit(parts[0]);
        var presented = Hash(parts[1]);
        var feed = await db.CalendarFeeds.AsTracking().FirstOrDefaultAsync(f => f.TokenPrefix == parts[0], ct);
        if (feed is null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(presented), Encoding.ASCII.GetBytes(feed.TokenHash))
            || feed.RevokedAt is not null)
            throw Problems.NotFound();
        var document = await db.InTransaction(async () =>
        {
            if (await Ended(feed, ct) is { } why)
            {
                await RevokeAutomatically(feed, why, ct);
                return null;
            }
            await StampUsed(feed, ct);
            return await Document(feed, ct);
        }, ct);
        return document ?? throw Problems.NotFound();
    }

    private void RateLimit(string prefix)
    {
        var key = ("calendar-feed", prefix);
        int count;
        lock (cache)
        {
            count = cache.GetOrCreate(key, e => { e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1); return new int[1]; })![0]++;
        }
        if (count >= settings.CalendarFeedRatePerMinute) throw Problems.Of("rate_limited", "Too many attempts. Try again later.");
    }

    private static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The person's working subscriptions, after stopping each idle one as a fetch would.</summary>
    private async Task<List<CalendarFeed>> Live(Guid user, CancellationToken ct)
    {
        var live = new List<CalendarFeed>();
        foreach (var feed in await db.CalendarFeeds.AsTracking().Where(f => f.UserId == user && f.RevokedAt == null).ToListAsync(ct))
        {
            if (Idle(feed)) await RevokeAutomatically(feed, IdleSummary, ct);
            else live.Add(feed);
        }
        return live;
    }

    private bool Idle(CalendarFeed feed) => Now - (feed.LastUsedAt ?? feed.CreatedAt) > TimeSpan.FromDays(settings.CalendarFeedIdleDays);

    private string IdleSummary => $"Calendar subscription stopped: nobody fetched it for {settings.CalendarFeedIdleDays} days.";

    /// <summary>Why this subscription has to stop, as its audit summary, or null.</summary>
    private async Task<string?> Ended(CalendarFeed feed, CancellationToken ct)
    {
        if (Idle(feed)) return IdleSummary;
        var membership = await db.Memberships
            .Where(m => m.UserId == feed.UserId && m.DeactivatedAt == null && m.User.DeactivatedAt == null && m.User.Status == "active")
            .Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (membership is null) return "Calendar subscription stopped: the person who made it is no longer a member.";
        var roleIds = db.MembershipRoles.Where(r => r.MembershipId == membership).Select(r => r.RoleId);
        var permissions = await db.TenantRoles.Where(r => r.Active && roleIds.Contains(r.Id)).Select(r => r.Permissions).ToListAsync(ct);
        if (!permissions.Any(p => p.Contains(Permissions.RoadmapRead)))
            return "Calendar subscription stopped: the person who made it lost access to the roadmap.";
        return null;
    }

    /// <summary>Stamp the row if it still works, conditional in the statement so the stop date never moves. Says whether this call stopped it.</summary>
    private async Task<bool> Stop(CalendarFeed feed, CancellationToken ct)
    {
        var now = Now;
        var stopped = await db.CalendarFeeds.Where(f => f.Id == feed.Id && f.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(f => f.RevokedAt, now), ct) == 1;
        feed.RevokedAt = stopped ? now : await db.CalendarFeeds.Where(f => f.Id == feed.Id).Select(f => f.RevokedAt).SingleAsync(ct);
        return stopped;
    }

    /// <summary>Stop the row with a system actor and a summary naming the rule. A row someone else just stopped is audited once, by them.</summary>
    private async Task RevokeAutomatically(CalendarFeed feed, string summary, CancellationToken ct)
    {
        if (!await Stop(feed, ct)) return;
        db.Entry(feed).State = EntityState.Unchanged;
        await auditor.Record(new AuditEntry("calendar_feed.revoked", "calendar_feed", feed.Id, Subject, summary,
            Before: new { revokedAt = (DateTime?)null }, After: new { revokedAt = feed.RevokedAt }, Actor: Actor.System()), ct);
    }

    /// <summary>Move last_used_at and write feed_used, at most once every CALENDAR_FEED_LAST_USED_THROTTLE_SECONDS, with no address and no IP.</summary>
    private async Task StampUsed(CalendarFeed feed, CancellationToken ct)
    {
        var now = Now;
        if (feed.LastUsedAt is { } last && now - last <= TimeSpan.FromSeconds(settings.CalendarFeedLastUsedThrottleSeconds)) return;
        await db.CalendarFeeds.Where(f => f.Id == feed.Id).ExecuteUpdateAsync(u => u.SetProperty(f => f.LastUsedAt, now), ct);
        var email = await db.AppUsers.Where(u => u.Id == feed.UserId).Select(u => u.Email).SingleAsync(ct);
        db.LoginEvents.Add(new LoginEvent
        {
            OccurredAt = now, Email = email, Method = "api_key", Event = "feed_used", Success = true, FailureReason = "", UserAgent = "", UserId = feed.UserId,
        });
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ the document (RFC 5545)

    /// <summary>
    /// The roadmap's regulatory branch alone, never the organisation's own deadlines, and only
    /// dates stated to the day: an all-day event must not pin a day nobody published. The UID
    /// is the change's stable key, so a client moves the event when its date moves.
    /// </summary>
    private async Task<string> Document(CalendarFeed feed, CancellationToken ct)
    {
        var today = await HomeLogic.Today(db, clock, ct);
        var events = await db.ChangeCases
            .Where(c => c.FootprintMatch && !HomeLogic.Finished.Contains(c.Status) && c.Change.KeyDatePrecision == "day" && c.Change.KeyDate >= today)
            .OrderBy(c => c.Change.KeyDate).ThenBy(c => c.Id)
            .Select(c => new { c.ChangeId, c.Change.StableKey, KeyDate = c.Change.KeyDate!.Value, c.Change.KeyDateLabel, c.Change.Title, c.Change.SourceLabel })
            .ToListAsync(ct);
        var baseUrl = platform.AppBaseUrl.TrimEnd('/');
        var host = Uri.TryCreate(platform.AppBaseUrl, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host : "bleqq";
        var stamp = clock.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var lines = new List<string> { "BEGIN:VCALENDAR", "VERSION:2.0", $"PRODID:-//bleqq//{settings.ProductName}//EN" };
        foreach (var e in events)
        {
            var summary = e.KeyDateLabel.Length > 0 ? $"{e.KeyDateLabel}: {e.Title}" : e.Title;
            lines.AddRange([
                "BEGIN:VEVENT",
                $"UID:{Escape(e.StableKey)}@{host}",
                $"DTSTAMP:{stamp}",
                $"DTSTART;VALUE=DATE:{e.KeyDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}",
                $"SUMMARY:{Escape(summary)}",
                $"DESCRIPTION:{Escape(e.SourceLabel)}",
                $"URL:{Escape($"{baseUrl}/watch/{e.ChangeId}")}",
                "END:VEVENT",
            ]);
        }
        lines.Add("END:VCALENDAR");
        var document = new StringBuilder();
        foreach (var line in lines)
            foreach (var piece in Fold(line))
                document.Append(piece).Append("\r\n");
        return document.ToString();
    }

    /// <summary>RFC 5545 section 3.3.11: a backslash, semicolon, comma or line break inside a text value is escaped.</summary>
    internal static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r\n", "\\n", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\n", StringComparison.Ordinal);

    /// <summary>RFC 5545 section 3.1: a content line is at most 75 octets; a longer one continues after one space, never inside a character.</summary>
    internal static List<string> Fold(string line)
    {
        var raw = Encoding.UTF8.GetBytes(line);
        if (raw.Length <= 75) return [line];
        var pieces = new List<string>();
        var at = 0;
        while (at < raw.Length)
        {
            var cut = Math.Min(pieces.Count == 0 ? 75 : 74, raw.Length - at);
            while (at + cut < raw.Length && (raw[at + cut] & 0xC0) == 0x80) cut--;
            var piece = Encoding.UTF8.GetString(raw, at, cut);
            pieces.Add(pieces.Count == 0 ? piece : " " + piece);
            at += cut;
        }
        return pieces;
    }
}
