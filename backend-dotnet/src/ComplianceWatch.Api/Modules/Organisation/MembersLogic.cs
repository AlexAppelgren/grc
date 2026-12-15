using System.ComponentModel;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Organisation;

[Description("A member of the organisation as an administrator sees them.")]
public sealed record MemberOut(
    [property: Description("The person's id.")] Guid UserId,
    [property: Description("Their address, from Entra ID.")] string Email,
    [property: Description("Their name, from Entra ID.")] string Name,
    [property: Description("active, or deactivated once removed.")] string Status,
    [property: Description("Their roles: system roles from Entra ID app roles and custom roles given here.")] IReadOnlyList<VocabRef> Roles,
    [property: Description("Their title here, at most 200 characters.")] string Title,
    [property: Description("When they last signed in, or null.")] DateTime? LastSeenAt,
    [property: Description("Always 0: people sign in with Entra ID, not with a passkey kept here.")] int PasskeyCount,
    [property: Description("How many live sessions they have.")] int ActiveSessions,
    [property: Description("The keys of their teams, in the team list's order.")] IReadOnlyList<string> Teams,
    [property: Description("Whether they also hold a library team role.")] bool PlatformStaff);

[Description("Changes to a member. A field left out or null keeps its value.")]
public sealed record MemberPatch(
    [property: Description("The keys of the custom roles they hold, replacing the ones they hold now; may be empty. System roles come from Entra ID and are refused here with system_role. Needs a fresh step-up.")] IReadOnlyList<string>? RoleKeys = null,
    [property: Description("Their title, at most 200 characters.")] string? Title = null);

[Description("The whole set of teams a member is in.")]
public sealed record MemberTeamsBody([property: Description("Team keys, at most 50, each at most 80 characters. An empty list takes them out of every team.")] IReadOnlyList<string> Teams);

[Description("One page of members.")]
public sealed record MembersPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<MemberOut> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("One page of teams.")]
public sealed record TenantTeamPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<TenantTeam> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("One page of the security log, newest first.")]
public sealed record SecurityLogPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<SecurityEventOut> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("A role of the organisation with its labels and permissions.")]
public sealed record RoleOut(
    [property: Description("The role's stable key.")] string Key,
    [property: Description("Its kind, or null.")] string? Kind,
    [property: Description("Its label in the reader's language.")] string Label,
    [property: Description("Its labels by language key.")] IReadOnlyDictionary<string, string> Labels,
    [property: Description("When to use it.")] string UsageNote,
    [property: Description("The permissions it grants, sorted.")] IReadOnlyList<string> Permissions,
    [property: Description("Whether it is a system role, assigned through an Entra ID app role.")] bool IsSystem,
    [property: Description("Whether it can still be given.")] bool Active);

[Description("A new custom role.")]
public sealed record RoleCreate(
    [property: Description("Its key, 1 to 80 characters, stored in lowercase and never changed.")] string Key,
    [property: Description("Its label in at least one active language, by language key.")] IReadOnlyDictionary<string, string> Labels,
    [property: Description("The organisation permissions it grants (GET /reference/permissions).")] IReadOnlyList<string> Permissions,
    [property: Description("When to use it, at most 1000 characters.")] string UsageNote = "");

[Description("Changes to a role. A field left out or null keeps its value.")]
public sealed record RolePatch(
    [property: Description("Labels to set, by language key.")] IReadOnlyDictionary<string, string>? Labels = null,
    [property: Description("The permissions it grants, replacing them. Refused for a system role. Needs a fresh step-up.")] IReadOnlyList<string>? Permissions = null,
    [property: Description("When to use it, at most 1000 characters.")] string? UsageNote = null);

[Description("A permission a role can grant.")]
public sealed record PermissionOut(
    [property: Description("Its key, for example cases.signoff.")] string Key,
    [property: Description("Its area: the part of the key before the dot.")] string Group,
    [property: Description("What it lets a person do.")] string Description);

[Description("A team with its department, mailbox and how many active members it has.")]
public sealed record TenantTeam(
    [property: Description("The team's key.")] string Key,
    [property: Description("Its label in the reader's language.")] string Label,
    [property: Description("The department it sits in, or null.")] Guid? OrgUnitId,
    [property: Description("Its shared mailbox, or empty.")] string Email,
    [property: Description("How many active members are in it.")] int MemberCount,
    [property: Description("Whether it is still in use.")] bool Active);

[Description("One entry of the security log: a sign-in, a refusal, a step-up, a session ended, a machine identity added, revoked or held back, or a calendar feed read.")]
public sealed record SecurityEventOut(
    [property: Description("The entry's number.")] long Id,
    [property: Description("When it happened.")] DateTime OccurredAt,
    [property: Description("How the caller proved who it was: `entra` (a person's sign-in or step-up, or an Entra ID workload identity), `google` (a Google workload identity), `workload` (a call by a registered machine identity, whichever issued it) or `feed_address` (a calendar client that read a private feed address).")] string Method,
    [property: Description("What happened: `sign_in`, `step_up`, `session_revoked` (a session ended before its time; `failureReason` says why), `principal_registered` and `principal_revoked` (a machine identity was added or taken away), `credential_rate_limited` (a machine identity passed its calls per minute) or `feed_used` (a calendar feed was read). A refused sign-in or step-up is the same event with `success` false.")] string Event,
    [property: Description("Whether it succeeded.")] bool Success,
    [property: Description("Why it failed or why the session ended, or empty.")] string FailureReason,
    [property: Description("The person, or null.")] Guid? UserId,
    [property: Description("The address used.")] string Email,
    [property: Description("The address it came from, or null.")] string? Ip,
    [property: Description("The browser, at most 400 characters.")] string UserAgent);

/// <summary>
/// Members, roles and teams (ID-01, ID-09, ADM-01, TEN-03) as the SEB edition keeps them: a
/// person is created by their first Entra ID sign-in and their system roles follow their
/// Entra ID app roles; an administrator gives custom roles, teams and a title here. The
/// organisation always keeps one member holding members.manage (ID-S19).
/// </summary>
public sealed class MembersLogic(AppDb db, Caller caller, Auditor auditor, SessionLogic sessions, TimeProvider clock)
{
    public async Task<MembersPage> List((int Limit, int Offset) page, CancellationToken ct)
    {
        var order = await Labels.Order(db, caller.UserId, ct);
        var query = db.Memberships.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id);
        var ids = await query.Skip(page.Offset).Take(page.Limit).Select(m => m.UserId).ToListAsync(ct);
        var items = new List<MemberOut>(ids.Count);
        foreach (var id in ids) items.Add(await Out(id, order, ct));
        return new MembersPage(items, await query.CountAsync(ct));
    }

    public async Task<MemberOut> Get(Guid userId, CancellationToken ct)
    {
        if (!await db.Memberships.AnyAsync(m => m.UserId == userId, ct)) throw Problems.NotFound();
        return await Out(userId, await Labels.Order(db, caller.UserId, ct), ct);
    }

    public async Task<MemberOut> Update(Guid userId, MemberPatch body, Guid? stepUpEventId, CancellationToken ct)
    {
        var membership = await Current(userId, ct);
        var before = await Snapshot(membership, ct);
        if (body.Title is { Length: > 200 }) throw Problems.Invalid("title", "length", "Give a title of at most 200 characters.");
        if (body.RoleKeys is not null)
        {
            // Nobody decides what they may do themselves: another administrator gives the roles.
            if (userId == caller.UserId) throw Problems.Of("own_roles", "Another administrator changes your roles.");
            var wanted = body.RoleKeys.Select(k => k.Trim().ToLowerInvariant()).Distinct().ToList();
            var found = await db.TenantRoles.Where(r => r.Active && wanted.Contains(r.Key)).ToListAsync(ct);
            var unknown = wanted.Where(k => found.All(r => r.Key != k)).ToList();
            if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Unknown role: {string.Join(", ", unknown)}.");
            if (found.Any(r => r.EntraAppRole is not null))
                throw new ProblemException(422, "system_role", "System roles are assigned through Entra ID app roles, not here.");
            var held = await db.MembershipRoles.Include(mr => mr.Role).Where(mr => mr.MembershipId == membership.Id).ToListAsync(ct);
            var keeps = held.Where(h => h.Role.EntraAppRole is not null).Select(h => h.Role).Concat(found)
                .Any(r => r.Active && r.Permissions.Contains(Permissions.MembersManage));
            await AssertNotLastAdmin(membership, keeps, ct);
            var custom = held.Where(h => h.Role.EntraAppRole is null).ToList();
            db.MembershipRoles.RemoveRange(custom.Where(h => found.All(r => r.Id != h.RoleId)));
            db.MembershipRoles.AddRange(found.Where(r => custom.All(h => h.RoleId != r.Id)).Select(r => new MembershipRole
            {
                Id = Guid.CreateVersion7(), MembershipId = membership.Id, RoleId = r.Id, CreatedAt = clock.GetUtcNow().UtcDateTime,
            }));
        }
        if (body.Title is not null) membership.Title = body.Title.Trim();
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("member.updated", "membership", membership.Id, membership.User.Name, "Member roles or title changed.",
            before, await Snapshot(membership, ct), StepUpEventId: stepUpEventId), ct);
        return await Out(userId, await Labels.Order(db, caller.UserId, ct), ct);
    }

    /// <summary>The whole set of teams a member is in (TEN-03). A retired team takes nobody new but keeps who is in it.</summary>
    public async Task<MemberOut> SetTeams(Guid userId, MemberTeamsBody body, CancellationToken ct)
    {
        if (body.Teams.Count > 50 || body.Teams.Any(k => k.Length > 80))
            throw Problems.Invalid("teams", "length", "Give at most 50 team keys of at most 80 characters.");
        var membership = await db.Memberships.FromSql($"SELECT * FROM membership WHERE user_id = {userId} AND deactivated_at IS NULL FOR UPDATE")
            .AsTracking().Include(m => m.User).SingleOrDefaultAsync(ct)
            ?? throw Problems.Of("unknown_member", "That person is not a member of your organisation.");
        var current = await db.TeamMembers.Include(t => t.Team).Where(t => t.UserId == userId).ToListAsync(ct);
        var wanted = body.Teams.ToHashSet(StringComparer.Ordinal);
        var adding = wanted.Where(k => current.All(c => c.Team.Key != k)).ToList();
        var teams = await db.Teams.Where(t => adding.Contains(t.Key) && t.Active).ToListAsync(ct);
        if (teams.Count != adding.Count) throw Problems.Of("unknown_key", "That is not one of your organisation's teams.");
        var before = await TeamKeys(userId, ct);
        db.TeamMembers.RemoveRange(current.Where(c => !wanted.Contains(c.Team.Key)));
        db.TeamMembers.AddRange(teams.Select(t => new TeamMember { Id = Guid.CreateVersion7(), TeamId = t.Id, UserId = userId }));
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("member.teams_changed", "membership", membership.Id, membership.User.Name, "Member teams changed.",
            new { teams = before }, new { teams = await TeamKeys(userId, ct) }), ct);
        return await Out(userId, await Labels.Order(db, caller.UserId, ct), ct);
    }

    public async Task<IReadOnlyList<SessionOut>> Sessions(Guid userId, CancellationToken ct)
    {
        await Current(userId, ct);
        return await sessions.Live(userId, ct);
    }

    public async Task RevokeSessions(Guid userId, CancellationToken ct)
    {
        var membership = await Current(userId, ct);
        var revoked = await sessions.RevokeAll(userId, "revoked_by_admin", ct);
        await auditor.Record(new AuditEntry("member.sessions_revoked", "membership", membership.Id, membership.User.Name,
            $"{revoked} session(s) revoked by an administrator.", After: new { sessionsRevoked = revoked }), ct);
    }

    public async Task<IReadOnlyList<RoleOut>> Roles(CancellationToken ct)
    {
        var order = await Labels.Order(db, caller.UserId, ct);
        var roles = await db.TenantRoles.Include(r => r.TenantRoleLabels).Where(r => r.Active).OrderBy(r => r.SortOrder).ThenBy(r => r.Key).ToListAsync(ct);
        return roles.Select(r => RoleOutOf(r, order)).ToList();
    }

    public async Task<RoleOut> CreateRole(RoleCreate body, CancellationToken ct)
    {
        var key = body.Key.Trim().ToLowerInvariant();
        if (key.Length == 0) throw Problems.Of("key_required", "A role needs a key.");
        if (key.Length > 80) throw Problems.Invalid("key", "length", "Give a key of at most 80 characters.");
        if (body.UsageNote.Length > 1000) throw Problems.Invalid("usageNote", "length", "Write at most 1000 characters.");
        if (await db.TenantRoles.AnyAsync(r => r.Key == key, ct)) throw Problems.Of("duplicate_key", "A role with that key already exists.");
        var labels = await ValidLabels(body.Labels, ct);
        var granted = ValidPermissions(body.Permissions);
        var role = new TenantRole
        {
            Id = Guid.CreateVersion7(), Key = key, UsageNote = body.UsageNote.Trim(), SortOrder = await db.TenantRoles.CountAsync(ct),
            Active = true, Created = clock.GetUtcNow().UtcDateTime, Permissions = granted,
        };
        db.TenantRoles.Add(role);
        await db.SaveChangesAsync(ct);
        await WriteLabels(role.Id, labels, ct);
        await auditor.Record(new AuditEntry("role.created", "tenant_role", role.Id,
            labels.GetValueOrDefault(Labels.DefaultLanguage) ?? labels.Values.First(), $"Role {role.Key} created with {granted.Count} permissions.",
            After: new { key = role.Key, permissions = granted, labels }), ct);
        return await RoleByKey(key, ct);
    }

    public async Task<RoleOut> UpdateRole(string key, RolePatch body, Guid? stepUpEventId, CancellationToken ct)
    {
        var wanted = key.Trim().ToLowerInvariant();
        var role = await db.TenantRoles.AsTracking().Include(r => r.TenantRoleLabels).FirstOrDefaultAsync(r => r.Key == wanted, ct)
                   ?? throw Problems.NotFound();
        var before = RoleSnapshot(role);
        if (body.Permissions is not null && (role.IsSystem || role.EntraAppRole is not null))
            throw new ProblemException(422, "system_role", "A role granted through an Entra ID app role keeps its permissions; relabel it instead.");
        // The same rule as for a member's roles: nobody widens a role they hold themselves.
        if (body.Permissions is not null && await db.MembershipRoles.AnyAsync(mr => mr.RoleId == role.Id && mr.Membership.UserId == caller.UserId, ct))
            throw Problems.Of("own_roles", "Another administrator changes the permissions of a role you hold.");
        if (body.UsageNote is { Length: > 1000 }) throw Problems.Invalid("usageNote", "length", "Write at most 1000 characters.");
        if (body.Permissions is not null) role.Permissions = ValidPermissions(body.Permissions);
        if (body.UsageNote is not null) role.UsageNote = body.UsageNote.Trim();
        await db.SaveChangesAsync(ct);
        if (body.Labels is { Count: > 0 }) await WriteLabels(role.Id, await ValidLabels(body.Labels, ct), ct);
        db.ChangeTracker.Clear();
        role = await db.TenantRoles.Include(r => r.TenantRoleLabels).SingleAsync(r => r.Id == role.Id, ct);
        await auditor.Record(new AuditEntry("role.updated", "tenant_role", role.Id, role.Key, $"Role {role.Key} updated.",
            before, RoleSnapshot(role), StepUpEventId: stepUpEventId), ct);
        return await RoleByKey(role.Key, ct);
    }

    public async Task<RoleOut> RetireRole(string key, CancellationToken ct)
    {
        var wanted = key.Trim().ToLowerInvariant();
        var role = await db.TenantRoles.AsTracking().FirstOrDefaultAsync(r => r.Key == wanted, ct) ?? throw Problems.NotFound();
        if (role.IsSystem || role.EntraAppRole is not null)
            throw new ProblemException(422, "system_role", "Roles granted through Entra ID app roles can be relabelled, not retired.");
        var inUse = await db.MembershipRoles.CountAsync(mr => mr.RoleId == role.Id && mr.Membership.DeactivatedAt == null, ct);
        if (inUse > 0) throw Problems.Of("role_in_use", $"{inUse} member(s) hold this role. Reassign them first.");
        role.Active = false;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("role.retired", "tenant_role", role.Id, role.Key, $"Role {role.Key} retired.",
            new { active = true }, new { active = false }), ct);
        return await RoleByKey(role.Key, ct);
    }

    public async Task<TenantTeamPage> Teams((int Limit, int Offset) page, CancellationToken ct)
    {
        var order = await Labels.Order(db, caller.UserId, ct);
        var query = db.Teams.OrderBy(t => t.SortOrder).ThenBy(t => t.Key);
        var rows = await query.Skip(page.Offset).Take(page.Limit)
            .Select(t => new
            {
                t.Key, t.OrgUnitId, t.Email, t.Active,
                Labels = t.TeamLabels.Select(l => new { l.Language, l.Text, l.IsOriginal }).ToList(),
                Count = t.TeamMembers.Count(m => db.Memberships.Any(ms => ms.UserId == m.UserId && ms.DeactivatedAt == null)),
            }).ToListAsync(ct);
        var items = rows.Select(t => new TenantTeam(t.Key, Labels.Of(t.Labels.Select(l => (l.Language, l.Text, l.IsOriginal)), order, t.Key),
            t.OrgUnitId, t.Email, t.Count, t.Active)).ToList();
        return new TenantTeamPage(items, await query.CountAsync(ct));
    }

    /// <summary>The people picker (COL-04): active members as ids and names, optionally only those holding one permission.</summary>
    public async Task<IReadOnlyList<NamedRef>> People(string? permission, CancellationToken ct)
    {
        if (permission is { Length: > 64 }) throw Problems.Invalid("permission", "length", "Give a permission key of at most 64 characters.");
        if (permission is not null && !PermissionCatalog.IsTenantPermission(permission))
            throw Problems.Of("unknown_key", "That is not a permission your organisation's roles can hold.");
        var query = db.Memberships.Where(m => m.DeactivatedAt == null);
        if (permission is not null) query = query.Where(m => m.MembershipRoles.Any(mr => RoleQueries.Granting(db, permission).Contains(mr.RoleId)));
        return await query.OrderBy(m => m.User.Name).ThenBy(m => m.UserId).Select(m => new NamedRef(m.UserId, m.User.Name)).ToListAsync(ct);
    }

    public async Task<SecurityLogPage> SecurityLog((int Limit, int Offset) page, CancellationToken ct)
    {
        var events = await db.LoginEvents.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .Select(e => new SecurityEventOut(e.Id, e.OccurredAt, e.Method, e.Event, e.Success, e.FailureReason, e.UserId, e.Email,
                e.Ip == null ? null : e.Ip.ToString(), e.UserAgent))
            .ToPage(page, ct);
        return new SecurityLogPage(events.Items, events.Total);
    }

    public static IReadOnlyList<PermissionOut> PermissionList() =>
        PermissionCatalog.Descriptions.Select(p => new PermissionOut(p.Key, p.Key.Split('.')[0], p.Value)).ToList();

    public static VocabRef Ref(TenantRole role, IReadOnlyList<string> order) =>
        new(role.Key, role.Kind, Labels.Of(role.TenantRoleLabels.Select(l => (l.Language, l.Text, l.IsOriginal)), order, role.Key));

    /// <summary>
    /// Refuses a change that leaves the organisation without an active member holding
    /// members.manage. The organisation row is locked first, so two administrators demoting
    /// or removing each other at once are counted in turn and the second is refused.
    /// </summary>
    public async Task AssertNotLastAdmin(Membership membership, bool keepsMembersManage, CancellationToken ct)
    {
        var admins = RoleQueries.Granting(db, Permissions.MembersManage);
        var holds = await db.MembershipRoles.AnyAsync(mr => mr.MembershipId == membership.Id && admins.Contains(mr.RoleId), ct);
        if (!holds || keepsMembersManage) return;
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM organisation FOR UPDATE", ct);
        var others = await db.Memberships.CountAsync(m => m.Id != membership.Id && m.DeactivatedAt == null
            && m.MembershipRoles.Any(mr => admins.Contains(mr.RoleId)), ct);
        if (others == 0) throw Problems.Of("last_admin", "Your organisation always keeps one administrator.");
    }

    public async Task<Membership> Current(Guid userId, CancellationToken ct) =>
        await db.Memberships.AsTracking().Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == userId && m.DeactivatedAt == null, ct)
        ?? throw Problems.NotFound();

    public async Task<MemberOut> Out(Guid userId, IReadOnlyList<string> order, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var m = await db.Memberships.Include(x => x.User).SingleAsync(x => x.UserId == userId, ct);
        var roleIds = db.MembershipRoles.Where(mr => mr.MembershipId == m.Id).Select(mr => mr.RoleId);
        var roles = await db.TenantRoles.Where(r => roleIds.Contains(r.Id)).Include(r => r.TenantRoleLabels)
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Key).ToListAsync(ct);
        var live = await db.UserSessions.CountAsync(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now, ct);
        var staff = await db.PlatformRoleAssignments.AnyAsync(a => a.UserId == userId, ct);
        return new MemberOut(userId, m.User.Email, m.User.Name, m.DeactivatedAt is not null ? "deactivated" : m.User.Status,
            roles.Select(r => Ref(r, order)).ToList(), m.Title, m.User.LastSeenAt, 0, live, await TeamKeys(userId, ct), staff);
    }

    private Task<List<string>> TeamKeys(Guid userId, CancellationToken ct) =>
        db.TeamMembers.Where(t => t.UserId == userId).OrderBy(t => t.Team.SortOrder).ThenBy(t => t.Team.Key).Select(t => t.Team.Key).ToListAsync(ct);

    private async Task<object> Snapshot(Membership m, CancellationToken ct) => new
    {
        roles = await db.MembershipRoles.Where(mr => mr.MembershipId == m.Id).Select(mr => mr.Role.Key).OrderBy(k => k).ToListAsync(ct),
        title = m.Title,
    };

    private async Task<RoleOut> RoleByKey(string key, CancellationToken ct)
    {
        var role = await db.TenantRoles.Include(r => r.TenantRoleLabels).SingleAsync(r => r.Key == key, ct);
        return RoleOutOf(role, await Labels.Order(db, caller.UserId, ct));
    }

    private static RoleOut RoleOutOf(TenantRole role, IReadOnlyList<string> order)
    {
        var r = Ref(role, order);
        return new RoleOut(r.Key, r.Kind, r.Label, LabelMap(role), role.UsageNote, role.Permissions.Order(StringComparer.Ordinal).ToList(),
            role.IsSystem, role.Active);
    }

    private static Dictionary<string, string> LabelMap(TenantRole role) => role.TenantRoleLabels.ToDictionary(l => l.Language, l => l.Text);

    private static object RoleSnapshot(TenantRole role) => new
    {
        permissions = role.Permissions.Order(StringComparer.Ordinal).ToList(), usageNote = role.UsageNote, labels = LabelMap(role),
    };

    private static List<string> ValidPermissions(IEnumerable<string> values)
    {
        var wanted = values.Distinct().Order(StringComparer.Ordinal).ToList();
        var unknown = wanted.Where(v => !PermissionCatalog.IsTenantPermission(v)).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Unknown permission: {string.Join(", ", unknown)}.");
        return wanted;
    }

    private async Task<Dictionary<string, string>> ValidLabels(IReadOnlyDictionary<string, string> labels, CancellationToken ct)
    {
        var cleaned = labels.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToDictionary(l => l.Key, l => l.Value.Trim());
        if (cleaned.Count == 0) throw Problems.Of("label_required", "Give the role a label in at least one language.");
        var keys = cleaned.Keys.ToList();
        var known = await db.Languages.Where(l => keys.Contains(l.Key) && l.Active).Select(l => l.Key).ToListAsync(ct);
        var unknown = keys.Except(known).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Unknown language: {string.Join(", ", unknown)}.");
        return cleaned;
    }

    private async Task WriteLabels(Guid roleId, Dictionary<string, string> labels, CancellationToken ct)
    {
        var existing = await db.TenantRoleLabels.AsTracking().Where(l => l.VocabularyId == roleId).ToListAsync(ct);
        foreach (var (language, text) in labels)
        {
            if (existing.FirstOrDefault(l => l.Language == language) is { } row) row.Text = text;
            else db.TenantRoleLabels.Add(new TenantRoleLabel { Id = Guid.CreateVersion7(), VocabularyId = roleId, Language = language, Text = text });
        }
        await db.SaveChangesAsync(ct);
    }
}
