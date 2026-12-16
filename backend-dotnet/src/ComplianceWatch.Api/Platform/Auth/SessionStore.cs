using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Platform.Auth;

/// <summary>
/// Server-side sessions (ID-04, ID-08). The cookie holds only the session id; the
/// authentication ticket lives in user_session, encrypted with data protection. A session
/// can be listed and revoked, ends after SESSION_IDLE_MINUTES without use and always after
/// SESSION_ABSOLUTE_HOURS, whatever the cookie says.
/// </summary>
public sealed class SessionStore(IServiceScopeFactory scopes, IDataProtectionProvider protection, Settings settings, TimeProvider clock) : ITicketStore
{
    private readonly IDataProtector protector = protection.CreateProtector("ComplianceWatch.Session.v1");

    public const string SessionIdClaim = "cw_sid";
    public const string UserIdClaim = "cw_uid";
    public const string StepUpIdClaim = "cw_stepup";
    public const string StepUpAtClaim = "cw_stepup_at";

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var now = clock.GetUtcNow();
        var id = Guid.Parse(ticket.Principal.FindFirst(SessionIdClaim)!.Value);
        var userId = Guid.Parse(ticket.Principal.FindFirst(UserIdClaim)!.Value);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var http = scope.ServiceProvider.GetService<IHttpContextAccessor>()?.HttpContext;
        db.UserSessions.Add(new UserSession
        {
            Id = id,
            UserId = userId,
            Ticket = protector.Protect(TicketSerializer.Default.Serialize(ticket)),
            CreatedAt = now.UtcDateTime,
            LastSeenAt = now.UtcDateTime,
            ExpiresAt = now.AddHours(settings.SessionAbsoluteHours).UtcDateTime,
            Ip = http?.Connection.RemoteIpAddress is { } ip ? ip : null,
            UserAgent = Truncate(http?.Request.Headers.UserAgent.ToString() ?? "", 400),
        });
        await db.SaveChangesAsync();
        return id.ToString();
    }

    public async Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        if (!Guid.TryParse(key, out var id)) return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var bytes = protector.Protect(TicketSerializer.Default.Serialize(ticket));
        var now = clock.GetUtcNow().UtcDateTime;
        await db.UserSessions.Where(s => s.Id == id && s.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Ticket, bytes).SetProperty(s => s.LastSeenAt, now));
    }

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!Guid.TryParse(key, out var id)) return null;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var session = await db.UserSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        var now = clock.GetUtcNow().UtcDateTime;
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now) return null;
        // The organisation's security policy, when set, replaces the platform's limits (ID-08).
        var policy = await db.SecurityPolicies.AsNoTracking().OrderBy(p => p.Id).Select(p => new { p.SessionIdleMinutes, p.SessionAbsoluteHours }).FirstOrDefaultAsync();
        var idle = policy?.SessionIdleMinutes ?? settings.SessionIdleMinutes;
        var absolute = policy?.SessionAbsoluteHours ?? settings.SessionAbsoluteHours;
        var reason = session.CreatedAt.AddHours(absolute) <= now ? "expired" : session.LastSeenAt.AddMinutes(idle) <= now ? "idle" : null;
        if (reason is not null)
        {
            await db.UserSessions.Where(s => s.Id == id && s.RevokedAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAt, now).SetProperty(s => s.RevokedReason, reason));
            return null;
        }
        if (session.LastSeenAt.AddMinutes(1) <= now) // one write a minute at most
            await db.UserSessions.Where(s => s.Id == id).ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, now));
        try
        {
            return TicketSerializer.Default.Deserialize(protector.Unprotect(session.Ticket));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null; // keys rotated away: the person signs in again
        }
    }

    public async Task RemoveAsync(string key)
    {
        if (!Guid.TryParse(key, out var id)) return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var now = clock.GetUtcNow().UtcDateTime;
        await db.UserSessions.Where(s => s.Id == id && s.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAt, now).SetProperty(s => s.RevokedReason, "signed_out"));
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

public static class SessionCookie
{
    /// <summary>__Host- prefix: Secure, path /, no Domain, so no other host can set or read it.</summary>
    public const string Name = "__Host-cw-session";
    public const string LocalName = "cw-session";

    public static void Configure(CookieAuthenticationOptions options, Settings settings, ITicketStore store)
    {
        var secure = settings.AppBaseUrl.StartsWith("https://", StringComparison.Ordinal);
        options.Cookie.Name = secure ? Name : LocalName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = secure ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(settings.SessionAbsoluteHours);
        options.SlidingExpiration = false;
        options.SessionStore = store;
        // An API answers 401 or 403 with a problem body; it never redirects a fetch to a sign-in page.
        options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    }
}
