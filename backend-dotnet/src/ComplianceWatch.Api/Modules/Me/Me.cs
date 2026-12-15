using System.ComponentModel;
using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Me;

/// <summary>A module's contribution to the counts behind Today's "Decide now" panel. Each module counts its own rows.</summary>
public interface IMeCounter
{
    Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct);
}

[Description("The signed-in person, the organisation, their roles and the permissions those roles grant.")]
public sealed record MeOut(
    MeUser User,
    MeOrganisation Organisation,
    [property: Description("The keys of the person's roles, set from their Entra ID app roles.")] IReadOnlyList<string> Roles,
    [property: Description("The keys of the person's library team roles, if any.")] IReadOnlyList<string> PlatformRoles,
    [property: Description("Every permission the roles grant. Screens decide what to offer from these, never from a role's key.")] IReadOnlyList<string> Permissions,
    [property: Description("Until when a step-up stays fresh, or null when there is none.")] DateTimeOffset? StepUpValidUntil,
    [property: Description("Counts for Today's decide-now panel, keyed by what they count.")] IReadOnlyDictionary<string, int> Counts,
    [property: Description("When the person last marked the library as seen, or null.")] DateTime? LastVisitAt);

public sealed record MeUser(Guid Id, string Email, string Name, string? Locale);

public sealed record MeOrganisation(Guid Id, string Name, string Timezone);

public sealed class MeModule : IModule
{
    public static void AddServices(IServiceCollection services) { }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        api.MapGet("/me", async (Caller caller, AppDb db, Settings settings, IEnumerable<IMeCounter> counters, CancellationToken ct) =>
            {
                var uid = caller.RequireUserId();
                var user = await db.AppUsers.Where(u => u.Id == uid)
                    .Select(u => new MeUser(u.Id, u.Email, u.Name, u.Locale == null ? null : u.Locale.Key))
                    .SingleAsync(ct);
                var org = await db.Organisations.Select(o => new MeOrganisation(o.Id, o.Name, o.Timezone)).SingleAsync(ct);
                var membership = await db.Memberships.Where(m => m.UserId == uid).Select(m => new { m.Id, m.LastVisitAt }).FirstOrDefaultAsync(ct);
                var roles = membership is null ? [] : await db.MembershipRoles.Where(mr => mr.MembershipId == membership.Id)
                    .Join(db.TenantRoles, mr => mr.RoleId, r => r.Id, (_, r) => r.Key).OrderBy(k => k).ToListAsync(ct);
                var platformRoles = await db.PlatformRoleAssignments.Where(a => a.UserId == uid)
                    .Join(db.PlatformRoles, a => a.RoleId, r => r.Id, (_, r) => r.Key).OrderBy(k => k).ToListAsync(ct);
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var counter in counters)
                    foreach (var (key, value) in await counter.Count(caller, ct)) counts[key] = value;
                var validUntil = caller.StepUpAt?.AddMinutes(settings.StepUpFreshnessMinutes);
                return new MeOut(user, org, roles, platformRoles, caller.Permissions.Order(StringComparer.Ordinal).ToList(),
                    validUntil > DateTimeOffset.UtcNow ? validUntil : null, counts, membership?.LastVisitAt);
            })
            .RequirePerson()
            .WithTags("Identity")
            .WithName("getMe")
            .WithSummary("Read who you are and what you may do")
            .WithDescription("The first call every screen makes after sign-in: the signed-in person, the organisation, their roles and the permissions those roles grant, whether a step-up is fresh, and the counts behind Today's decide-now panel. It changes nothing. Errors: `unauthenticated` (401) without a signed-in session.");
    }
}
