using System.Security.Claims;
using ComplianceWatch.Data;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Platform.Auth;

/// <summary>
/// Turns the authenticated token or session into the <see cref="Caller"/> of the request,
/// from the database every time: a person removed in Entra ID, deactivated here or stripped
/// of a role loses access on the next request, not at the next sign-in.
/// </summary>
public static class CallerLoader
{
    public static void UseCallers(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            var user = http.User;
            var caller = Caller.Anonymous;
            if (user.Identity?.IsAuthenticated == true)
            {
                var db = http.RequestServices.GetRequiredService<AppDb>();
                var clock = http.RequestServices.GetRequiredService<TimeProvider>();
                caller = user.Identity.AuthenticationType switch
                {
                    EntraAuth.Cookie => await FromSession(db, user),
                    _ when user.FindFirst("iss")?.Value?.Contains("accounts.google.com", StringComparison.Ordinal) == true
                        => await FromMachine(db, clock, "google", user.FindFirst("email_verified")?.Value == "true" ? user.FindFirst("email")?.Value : null),
                    _ when user.FindFirst("scp") is null
                        => await FromMachine(db, clock, "entra", user.FindFirst("azp")?.Value ?? user.FindFirst("appid")?.Value),
                    _ => await FromPersonToken(db, user),
                } ?? Caller.Anonymous;
            }
            http.Items[typeof(Caller)] = caller;
            await next(http);
        });
    }

    private static async Task<Caller?> FromSession(AppDb db, ClaimsPrincipal user)
    {
        if (!Guid.TryParse(user.FindFirst(SessionStore.UserIdClaim)?.Value, out var uid)) return null;
        var person = await Person(db, uid);
        if (person is null) return null;
        Guid? stepUpId = Guid.TryParse(user.FindFirst(SessionStore.StepUpIdClaim)?.Value, out var s) ? s : null;
        DateTimeOffset? stepUpAt = long.TryParse(user.FindFirst(SessionStore.StepUpAtClaim)?.Value, out var at) ? DateTimeOffset.FromUnixTimeSeconds(at) : null;
        return new Caller
        {
            Kind = CallerKind.Person,
            UserId = uid,
            SessionId = Guid.TryParse(user.FindFirst(SessionStore.SessionIdClaim)?.Value, out var sid) ? sid : null,
            Label = person.Value.Name,
            Permissions = person.Value.Permissions,
            StepUpEventId = stepUpId,
            StepUpAt = stepUpAt,
        };
    }

    /// <summary>A person's own Entra ID token from a tool: their permissions, read-only, never a step-up (ACC-03 as amended).</summary>
    private static async Task<Caller?> FromPersonToken(AppDb db, ClaimsPrincipal user)
    {
        if (!Guid.TryParse(user.FindFirst("oid")?.Value, out var oid)) return null;
        var uid = await db.AppUsers.Where(u => u.EntraOid == oid).Select(u => (Guid?)u.Id).FirstOrDefaultAsync();
        if (uid is null) return null;
        var person = await Person(db, uid.Value);
        return person is null ? null : new Caller
        {
            Kind = CallerKind.PersonToken, UserId = uid, Label = person.Value.Name, Permissions = person.Value.Permissions,
        };
    }

    internal static async Task<(string Name, IReadOnlySet<string> Permissions)?> Person(AppDb db, Guid uid)
    {
        var row = await db.AppUsers
            .Where(u => u.Id == uid && u.DeactivatedAt == null && u.Status == "active")
            .Select(u => new { u.Name })
            .FirstOrDefaultAsync();
        if (row is null) return null;
        var membershipId = await db.Memberships.Where(m => m.UserId == uid && m.DeactivatedAt == null).Select(m => (Guid?)m.Id).FirstOrDefaultAsync();
        var permissions = new HashSet<string>(StringComparer.Ordinal);
        if (membershipId is not null)
        {
            var roleIds = db.MembershipRoles.Where(mr => mr.MembershipId == membershipId).Select(mr => mr.RoleId);
            foreach (var list in await db.TenantRoles.Where(r => r.Active && roleIds.Contains(r.Id)).Select(r => r.Permissions).ToListAsync())
                permissions.UnionWith(list);
        }
        var platformIds = db.PlatformRoleAssignments.Where(a => a.UserId == uid).Select(a => a.RoleId);
        foreach (var list in await db.PlatformRoles.Where(r => r.Active && platformIds.Contains(r.Id)).Select(r => r.Permissions).ToListAsync())
            permissions.UnionWith(list);
        if (membershipId is null && permissions.Count == 0) return null;
        return (row.Name, permissions);
    }

    private static async Task<Caller?> FromMachine(AppDb db, TimeProvider clock, string issuer, string? subject)
    {
        if (string.IsNullOrEmpty(subject)) return null;
        var machine = await db.MachinePrincipals.FirstOrDefaultAsync(m => m.Issuer == issuer && m.Subject == subject && m.RevokedAt == null);
        if (machine is null) return null;
        var label = machine.Name;
        if (machine.AgentId is { } agentId)
            label = await db.Agents.Where(a => a.Id == agentId).Select(a => a.Key).FirstOrDefaultAsync() ?? label;
        var now = clock.GetUtcNow().UtcDateTime;
        if (machine.LastUsedAt is null || machine.LastUsedAt.Value.AddMinutes(1) <= now)
            await db.MachinePrincipals.Where(m => m.Id == machine.Id).ExecuteUpdateAsync(u => u.SetProperty(m => m.LastUsedAt, now));
        return new Caller
        {
            Kind = CallerKind.Machine,
            MachineId = machine.Id,
            AgentId = machine.AgentId,
            AgentAccessId = machine.AgentAccessId,
            Label = label,
            Scopes = machine.Scopes.ToHashSet(StringComparer.Ordinal),
        };
    }
}
