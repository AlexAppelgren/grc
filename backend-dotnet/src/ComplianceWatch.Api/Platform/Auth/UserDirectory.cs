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
/// SEB's identity governance, never in the app. A person with no app role is refused.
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

        var oid = Guid.Parse(token.FindFirst("oid")!.Value);
        var email = token.FindFirst("email")?.Value ?? token.FindFirst("preferred_username")?.Value ?? "";
        var name = token.FindFirst("name")?.Value ?? email;
        var appRoles = token.FindAll("roles").Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        var http = ctx.HttpContext;
        var now = clock.GetUtcNow().UtcDateTime;

        var outcome = await db.InTransaction(async () =>
        {
            var user = await db.AppUsers.AsTracking().FirstOrDefaultAsync(u => u.EntraOid == oid)
                       ?? await db.AppUsers.AsTracking().FirstOrDefaultAsync(u => u.EntraOid == null && u.Email == email);
            var tenantRoles = await db.TenantRoles.Where(r => r.Active && r.EntraAppRole != null && appRoles.Contains(r.EntraAppRole)).ToListAsync();
            var platformRoles = await db.PlatformRoles.Where(r => r.Active && r.EntraAppRole != null && appRoles.Contains(r.EntraAppRole)).ToListAsync();
            if (tenantRoles.Count == 0 && platformRoles.Count == 0) return ("no_access", (AppUser?)null);
            if (user is { DeactivatedAt: not null }) return ("no_access", user);

            if (user is null)
            {
                user = new AppUser { Id = Guid.CreateVersion7(), Email = email, Name = name, Status = "active", CreatedAt = now, EntraOid = oid };
                db.AppUsers.Add(user);
            }
            user.EntraOid = oid;
            user.Name = name;
            user.Email = email;
            user.LastSeenAt = now;
            var membership = await db.Memberships.AsTracking().FirstOrDefaultAsync(m => m.UserId == user.Id);
            if (membership is null)
            {
                membership = new Membership { Id = Guid.CreateVersion7(), UserId = user.Id, Title = "", NotificationPrefs = "{}", CreatedAt = now };
                db.Memberships.Add(membership);
            }
            else if (membership.DeactivatedAt is not null)
            {
                return ("no_access", user);
            }
            await db.SaveChangesAsync();

            var auditor = http.RequestServices.GetRequiredService<Auditor>();
            var actor = Actor.System("Entra ID");
            // Only the system roles follow Entra ID; a custom role an admin gave here survives sign-in.
            var held = await db.MembershipRoles.Where(mr => mr.MembershipId == membership.Id && mr.Role.EntraAppRole != null).ToListAsync();
            var want = tenantRoles.Select(r => r.Id).ToHashSet();
            var heldIds = held.Select(h => h.RoleId).ToHashSet();
            if (!want.SetEquals(heldIds))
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
            var wantPlatform = platformRoles.Select(r => r.Id).ToHashSet();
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
            return ("ok", user);
        });

        await LogSignIn(http, outcome.Item2?.Id, email, outcome.Item1 == "ok", outcome.Item1 == "ok" ? "" : outcome.Item1, "sign_in");
        if (outcome.Item1 != "ok")
        {
            Refuse(ctx, outcome.Item1);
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

    /// <summary>
    /// The person proved themselves again under the authentication context. The step-up is
    /// stored and put on the existing session; no new session is made.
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
        if (caller.Kind != CallerKind.Person) return Results.Unauthorized();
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
        if (caller.Kind != CallerKind.Person) return Results.Unauthorized();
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
