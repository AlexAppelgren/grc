using System.Security.Claims;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Platform.Auth;

/// <summary>
/// People come from Entra ID (ADR 0072). On every sign-in the person's account is found by
/// Entra object id (or created on first sign-in), and the roles they hold here are set from
/// the app roles SEB assigned them in Entra ID. Access is granted and reviewed in Entra ID,
/// SEB's identity governance, never in the app. A person with no app role is refused, and
/// loses the roles Entra ID gave them and every open session.
/// </summary>
public sealed class UserDirectory(AppDb db, Settings settings, SessionStore store, TimeProvider clock, ILogger<UserDirectory> log)
{
    public async Task OnEntraSignIn(TokenValidatedContext ctx)
    {
        var token = ctx.Principal!;
        if (token.FindFirst("tid")?.Value != settings.EntraTenantId)
        {
            Refuse(ctx, "no_access");
            return;
        }
        if (ctx.Properties!.Items.ContainsKey(EntraAuth.StepUpItem))
        {
            await CompleteStepUp(ctx, token);
            return;
        }

        var http = ctx.HttpContext;
        var email = token.FindFirst("email")?.Value ?? token.FindFirst("preferred_username")?.Value ?? "";
        if (!Guid.TryParse(token.FindFirst("oid")?.Value, out var oid) || email.Length == 0)
        {
            // Without an object id nobody is named, and without an address no notice reaches them.
            await LogSignIn(http, null, email, false, "claims_missing", "sign_in");
            Refuse(ctx, "signin_failed");
            return;
        }
        var name = token.FindFirst("name")?.Value ?? email;
        var appRoles = token.FindAll("roles").Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var now = clock.GetUtcNow().UtcDateTime;

        var outcome = await db.InTransaction(async () =>
        {
            // Only the Entra object id names a person. An address can change hands, so it never
            // links a sign-in to an account that is already here.
            var user = await db.AppUsers.AsTracking().FirstOrDefaultAsync(u => u.EntraOid == oid);
            var membership = user is null ? null : await db.Memberships.AsTracking().FirstOrDefaultAsync(m => m.UserId == user.Id);
            if (user is { DeactivatedAt: not null } || membership is { DeactivatedAt: not null }) return ("no_access", user);
            var (tenantRoles, platformRoles) = await RolesFor(appRoles);
            if (tenantRoles.Count == 0 && platformRoles.Count == 0)
            {
                if (user is not null) await DropAccess(http, user, membership, now);
                return ("no_access", user);
            }
            var emailTaken = await db.AppUsers.AnyAsync(u => u.Email == email && u.EntraOid != oid);
            if (user is null)
            {
                if (emailTaken) return ("email_in_use", (AppUser?)null);
                user = new AppUser { Id = Guid.CreateVersion7(), Email = email, Name = name, Status = "active", CreatedAt = now, EntraOid = oid };
                db.AppUsers.Add(user);
            }
            else if (!emailTaken)
            {
                user.Email = email;
            }
            user.Name = name;
            user.LastSeenAt = now;
            if (membership is null)
            {
                membership = new Membership { Id = Guid.CreateVersion7(), UserId = user.Id, Title = "", NotificationPrefs = "{}", CreatedAt = now };
                db.Memberships.Add(membership);
            }
            await db.SaveChangesAsync();
            await SetRoles(http, user, membership, tenantRoles, platformRoles, now);
            return ("ok", user);
        });

        await LogSignIn(http, outcome.Item2?.Id, email, outcome.Item1 == "ok", outcome.Item1 == "ok" ? "" : outcome.Item1, "sign_in");
        if (outcome.Item1 != "ok")
        {
            Refuse(ctx, outcome.Item1 == "no_access" ? "no_access" : "signin_failed");
            return;
        }
        var identity = new ClaimsIdentity(
            [
                new Claim(SessionStore.UserIdClaim, outcome.Item2!.Id.ToString()),
                new Claim(SessionStore.SessionIdClaim, Guid.CreateVersion7().ToString()),
                new Claim("name", outcome.Item2.Name),
            ],
            EntraAuth.Cookie, "name", "role");
        ctx.Principal = new ClaimsPrincipal(identity);
    }

    /// <summary>The roles here that the token's app roles name: the organisation's system roles and the library team's.</summary>
    private async Task<(HashSet<Guid> Tenant, HashSet<Guid> Platform)> RolesFor(HashSet<string> appRoles) => (
        (await db.TenantRoles.Where(r => r.Active && r.EntraAppRole != null && appRoles.Contains(r.EntraAppRole)).Select(r => r.Id).ToListAsync()).ToHashSet(),
        (await db.PlatformRoles.Where(r => r.Active && r.EntraAppRole != null && appRoles.Contains(r.EntraAppRole)).Select(r => r.Id).ToListAsync()).ToHashSet());

    /// <summary>
    /// Makes the roles Entra ID gives exactly the wanted ones, with an audit row per change.
    /// Only the system roles follow Entra ID; a custom role an admin gave here stays.
    /// </summary>
    private async Task SetRoles(HttpContext http, AppUser user, Membership? membership, HashSet<Guid> want, HashSet<Guid> wantPlatform, DateTime now)
    {
        var auditor = http.RequestServices.GetRequiredService<Auditor>();
        var actor = Actor.System("Entra ID");
        var held = membership is null ? [] : await db.MembershipRoles.Where(mr => mr.MembershipId == membership.Id && mr.Role.EntraAppRole != null).ToListAsync();
        var heldIds = held.Select(h => h.RoleId).ToHashSet();
        if (membership is not null && !want.SetEquals(heldIds))
        {
            db.MembershipRoles.RemoveRange(held.Where(h => !want.Contains(h.RoleId)));
            db.MembershipRoles.AddRange(want.Where(id => !heldIds.Contains(id)).Select(id =>
                new MembershipRole { Id = Guid.CreateVersion7(), MembershipId = membership.Id, RoleId = id, CreatedAt = now }));
            await db.SaveChangesAsync();
            await auditor.Record(new AuditEntry("membership.roles_synced", "membership", membership.Id, user.Name,
                "Roles set from the app roles assigned in Entra ID",
                Before: new { roles = heldIds }, After: new { roles = want }, Actor: actor));
        }
        var heldPlatform = await db.PlatformRoleAssignments.Where(a => a.UserId == user.Id).ToListAsync();
        var heldPlatformIds = heldPlatform.Select(a => a.RoleId).ToHashSet();
        if (!wantPlatform.SetEquals(heldPlatformIds))
        {
            db.PlatformRoleAssignments.RemoveRange(heldPlatform.Where(a => !wantPlatform.Contains(a.RoleId)));
            db.PlatformRoleAssignments.AddRange(wantPlatform.Where(id => !heldPlatformIds.Contains(id)).Select(id =>
                new PlatformRoleAssignment { Id = Guid.CreateVersion7(), UserId = user.Id, RoleId = id, CreatedAt = now }));
            await db.SaveChangesAsync();
            await auditor.Record(new AuditEntry("platform_role.assignments_synced", "app_user", user.Id, user.Name,
                "Library roles set from the app roles assigned in Entra ID",
                Before: new { roles = heldPlatformIds }, After: new { roles = wantPlatform }, Actor: actor));
        }
    }

    /// <summary>
    /// Entra ID holds no role for the person any more: the roles it gave go and every open
    /// session ends, so nothing they opened before keeps working.
    /// </summary>
    private async Task DropAccess(HttpContext http, AppUser user, Membership? membership, DateTime now)
    {
        await SetRoles(http, user, membership, [], [], now);
        var ended = await db.UserSessions.Where(s => s.UserId == user.Id && s.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAt, now).SetProperty(s => s.RevokedReason, "no_access"));
        if (ended == 0) return;
        await http.RequestServices.GetRequiredService<Auditor>().Record(new AuditEntry("session.revoked", "app_user", user.Id, user.Name,
            $"{ended} session(s) revoked (no_access).", After: new { reason = "no_access", sessions = ended }, Actor: Actor.System("Entra ID")));
    }

    /// <summary>
    /// The person proved themselves again under the authentication context. The step-up is
    /// stored and put on the existing session; no new session is made. The token of a step-up
    /// names the person's app roles as they are now, so the roles follow it here too.
    /// </summary>
    private async Task CompleteStepUp(TokenValidatedContext ctx, ClaimsPrincipal token)
    {
        var http = ctx.HttpContext;
        var current = await http.AuthenticateAsync(EntraAuth.Cookie);
        var uid = current.Principal?.FindFirst(SessionStore.UserIdClaim)?.Value;
        var sid = current.Principal?.FindFirst(SessionStore.SessionIdClaim)?.Value;
        var oid = token.FindFirst("oid")?.Value;
        var user = uid is null ? null : await db.AppUsers.FirstOrDefaultAsync(u => u.Id == Guid.Parse(uid));
        var acrs = token.FindAll("acrs").Select(c => c.Value).ToList();
        var authTime = long.TryParse(token.FindFirst("auth_time")?.Value, out var at) ? DateTimeOffset.FromUnixTimeSeconds(at) : DateTimeOffset.MinValue;
        var now = clock.GetUtcNow();
        var fresh = now - authTime <= TimeSpan.FromMinutes(settings.StepUpFreshnessMinutes);
        if (user is null || sid is null || user.EntraOid?.ToString() != oid || !acrs.Contains(settings.StepUpAuthContext) || !fresh)
        {
            await LogSignIn(http, user?.Id, user?.Email ?? "", false, "step_up_failed", "step_up");
            Redirect(ctx, "/step-up-done?error=step_up_failed");
            return;
        }
        var (tenantRoles, platformRoles) = await RolesFor(token.FindAll("roles").Select(c => c.Value).ToHashSet(StringComparer.Ordinal));
        var holdsRole = tenantRoles.Count > 0 || platformRoles.Count > 0;
        await db.InTransaction(async () =>
        {
            var membership = await db.Memberships.FirstOrDefaultAsync(m => m.UserId == user.Id);
            if (holdsRole) await SetRoles(http, user, membership, tenantRoles, platformRoles, now.UtcDateTime);
            else await DropAccess(http, user, membership, now.UtcDateTime);
        });
        db.ChangeTracker.Clear();
        if (!holdsRole)
        {
            await LogSignIn(http, user.Id, user.Email, false, "no_access", "step_up");
            Redirect(ctx, "/step-up-done?error=no_access");
            return;
        }
        var stepUp = new StepUpEvent
        {
            Id = Guid.CreateVersion7(), UserId = user.Id, SessionId = Guid.Parse(sid), Acrs = settings.StepUpAuthContext,
            AuthTime = authTime.UtcDateTime, Created = now.UtcDateTime,
        };
        db.StepUpEvents.Add(stepUp);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var identity = new ClaimsIdentity(
            current.Principal!.Claims.Where(c => c.Type is not (SessionStore.StepUpIdClaim or SessionStore.StepUpAtClaim))
                .Append(new Claim(SessionStore.StepUpIdClaim, stepUp.Id.ToString()))
                .Append(new Claim(SessionStore.StepUpAtClaim, authTime.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture))),
            EntraAuth.Cookie, "name", "role");
        await store.RenewAsync(sid, new AuthenticationTicket(new ClaimsPrincipal(identity), current.Properties, EntraAuth.Cookie));
        await LogSignIn(http, user.Id, user.Email, true, "", "step_up");
        Redirect(ctx, new Uri(ctx.Properties!.RedirectUri ?? "/", UriKind.RelativeOrAbsolute).IsAbsoluteUri
            ? new Uri(ctx.Properties.RedirectUri!).PathAndQuery
            : ctx.Properties.RedirectUri ?? "/");
    }

    private void Refuse(TokenValidatedContext ctx, string code)
    {
        log.LogInformation("Sign-in refused with {Code}", code);
        Redirect(ctx, $"/sign-in?error={code}");
    }

    private void Redirect(TokenValidatedContext ctx, string path)
    {
        ctx.HandleResponse();
        ctx.Response.Redirect(settings.AppBaseUrl + path);
    }

    /// <summary>The security log (ID-11): sign-ins, refusals and step-ups. Append-only by trigger.</summary>
    private async Task LogSignIn(HttpContext http, Guid? userId, string email, bool success, string failure, string evt)
    {
        db.LoginEvents.Add(new LoginEvent
        {
            OccurredAt = clock.GetUtcNow().UtcDateTime,
            Email = email,
            Method = "entra",
            Event = evt,
            Success = success,
            FailureReason = failure,
            Ip = http.Connection.RemoteIpAddress,
            UserAgent = http.Request.Headers.UserAgent.ToString() is { Length: > 400 } ua ? ua[..400] : http.Request.Headers.UserAgent.ToString(),
            UserId = userId,
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    public sealed record SessionOut(Guid Id, DateTime CreatedAt, DateTime LastSeenAt, DateTime ExpiresAt, string UserAgent, bool Current);

    public async Task<IResult> Sessions(Caller caller, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await db.UserSessions
            .Where(s => s.UserId == caller.UserId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastSeenAt)
            .Select(s => new SessionOut(s.Id, s.CreatedAt, s.LastSeenAt, s.ExpiresAt, s.UserAgent, s.Id == caller.SessionId))
            .ToListAsync(ct);
        return Results.Ok(rows);
    }

    /// <summary>
    /// Ends one of the caller's own sessions with a security log row and an audit row in the
    /// same transaction: one conditional update, so of two requests only one writes the rows.
    /// </summary>
    public async Task<IResult> Revoke(Caller caller, Auditor auditor, HttpContext http, Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var changed = await db.UserSessions.Where(s => s.Id == id && s.UserId == caller.UserId && s.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.RevokedAt, now).SetProperty(s => s.RevokedReason, "revoked"), ct);
        if (changed == 0) throw Problems.NotFound();
        var user = await db.AppUsers.Where(u => u.Id == caller.UserId).Select(u => new { u.Id, u.Name, u.Email }).SingleAsync(ct);
        await LogSignIn(http, user.Id, user.Email, true, "revoked", "session_revoked");
        await auditor.Record(new AuditEntry("session.revoked", "user_session", id, user.Name, "Session revoked (revoked).",
            After: new { reason = "revoked" }), ct);
        return Results.NoContent();
    }
}
