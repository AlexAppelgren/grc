using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Cases;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Organisation;

[Description("What a member still holds, before they are removed.")]
public sealed record TenantMemberOpenWork(
    [property: Description("The member.")] NamedRef Member,
    [property: Description("One count per kind they hold; kinds they hold none of are left out.")] IReadOnlyList<TenantOpenWork> Items,
    [property: Description("The keys of their teams.")] IReadOnlyList<string> Teams);

[Description("How many of one kind of work a member holds.")]
public sealed record TenantOpenWork(
    [property: Description("register_entry, register_entity, gap, duty_occurrence, internal_item, case, action, participation or team_membership."), AllowedValues("register_entry", "register_entity", "gap", "duty_occurrence", "internal_item", "case", "action", "participation", "team_membership")] string Kind,
    [property: Description("How many.")] int Count);

[Description("A removal: the new owner of each kind of work the member holds.")]
public sealed record TenantMemberRemoveBody(
    [property: Description("At most 10, one per kind.")] IReadOnlyList<TenantRemovalOwner> Owners = null!);

[Description("The new owner of one kind of work: a person or a team.")]
public sealed record TenantRemovalOwner(
    [property: Description("register_entry, register_entity, gap, duty_occurrence, internal_item, case or action."), AllowedValues("register_entry", "register_entity", "gap", "duty_occurrence", "internal_item", "case", "action")] string Kind,
    [property: Description("The new owner, another active member; a case's must work cases.")] Guid? UserId = null,
    [property: Description("A team's key, at most 80 characters; never for a case or an action.")] string? TeamKey = null);

/// <summary>
/// Removing a member who owns open work (TEN-05, TEN-03, COL-04). The removal names one new
/// owner per kind, a person or a team, moves every row, ends the member's participations and
/// team memberships and deactivates the membership, in one transaction under the step-up.
/// What a team owns is never touched. Every check runs before the first write. The new owner
/// of each moved case and action is told, as a triage tells a case's owner.
/// </summary>
public sealed class RemovalLogic(AppDb db, Caller caller, Auditor auditor, MembersLogic members, SessionLogic sessions, TimeProvider clock)
{
    private static readonly string[] OwnedKinds = ["register_entry", "register_entity", "gap", "duty_occurrence", "internal_item", "case", "action"];
    private static readonly string[] PersonOnly = ["case", "action"];
    private static readonly string[] OpenDuty = ["upcoming", "in_progress", "missed"];
    private static readonly string[] ClosedCase = ["closed", "dismissed"];

    public async Task<TenantMemberOpenWork> OpenWork(Guid userId, CancellationToken ct)
    {
        var membership = await members.Current(userId, ct);
        var teams = await db.TeamMembers.Where(t => t.UserId == userId).OrderBy(t => t.Team.SortOrder).ThenBy(t => t.Team.Key).Select(t => t.Team.Key).ToListAsync(ct);
        return new TenantMemberOpenWork(new NamedRef(userId, membership.User.Name), await Counts(userId, ct), teams);
    }

    public async Task Remove(Guid userId, TenantMemberRemoveBody body, CancellationToken ct)
    {
        var membership = await db.Memberships.FromSql($"SELECT * FROM membership WHERE user_id = {userId} AND deactivated_at IS NULL FOR UPDATE")
            .AsTracking().Include(m => m.User).SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();
        var owners = body.Owners ?? [];
        if (owners.Count > 10) throw Problems.Invalid("owners", "length", "Name at most 10 new owners.");
        var targets = await Targets(userId, owners, ct);
        var missing = (await Counts(userId, ct)).Where(c => OwnedKinds.Contains(c.Kind) && !targets.ContainsKey(c.Kind)).ToList();
        if (missing.Count > 0) throw ReassignmentRequired(missing);
        await members.AssertNotLastAdmin(membership, false, ct);

        var name = membership.User.Name;
        foreach (var (kind, (person, team)) in targets) await Move(kind, userId, person, team, name, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var row in await db.Participants.AsTracking().Where(p => p.UserId == userId && p.RemovedAt == null).OrderBy(p => p.Id).ToListAsync(ct))
        {
            row.RemovedAt = now;
            row.RemovedById = caller.UserId;
            await db.SaveChangesAsync(ct);
            await auditor.Record(new AuditEntry("participant.removed", "participant", row.Id, name, "Participation ended with the member's removal.",
                After: new { participantId = row.Id, tenantObligationId = row.TenantObligationId, caseId = row.CaseId }), ct);
        }
        foreach (var row in await db.TeamMembers.Include(t => t.Team).Where(t => t.UserId == userId).OrderBy(t => t.Id).ToListAsync(ct))
        {
            await db.TeamMembers.Where(t => t.Id == row.Id).ExecuteDeleteAsync(ct);
            await auditor.Record(new AuditEntry("team_member.removed", "team", row.TeamId, row.Team.Key, $"{name} left the team with their removal.",
                new { userId = userId.ToString() }, new { userId = (string?)null }), ct);
        }
        membership.DeactivatedAt = now;
        await db.SaveChangesAsync(ct);
        var revoked = await sessions.RevokeAll(userId, "member_deactivated", ct);
        await auditor.Record(new AuditEntry("member.deactivated", "membership", membership.Id, name, $"Member deactivated; {revoked} session(s) revoked.",
            new { deactivatedAt = (DateTime?)null }, new { deactivatedAt = now }), ct);
    }

    private async Task<List<TenantOpenWork>> Counts(Guid userId, CancellationToken ct)
    {
        var counts = new List<TenantOpenWork>
        {
            new("register_entry", await db.TenantObligations.CountAsync(o => o.FirstLineOwnerId == userId || o.ComplianceContactId == userId, ct)),
            new("register_entity", await db.TenantObligationScopes.CountAsync(s => s.OwnerId == userId, ct)),
            new("gap", await db.Gaps.CountAsync(g => g.OwnerId == userId && g.Status.Kind != "closed", ct)),
            new("duty_occurrence", await db.DutyOccurrences.CountAsync(d => d.OwnerId == userId && OpenDuty.Contains(d.Status), ct)),
            new("internal_item", await db.InternalItems.CountAsync(i => i.OwnerUserId == userId && i.Active, ct)),
            new("case", await db.ChangeCases.CountAsync(c => c.OwnerId == userId && !ClosedCase.Contains(c.Status), ct)),
            new("action", await db.CaseActions.CountAsync(a => a.OwnerId == userId && a.DoneAt == null && a.RemovedAt == null, ct)),
            new("participation", await db.Participants.CountAsync(p => p.UserId == userId && p.RemovedAt == null, ct)),
            new("team_membership", await db.TeamMembers.CountAsync(t => t.UserId == userId, ct)),
        };
        return counts.Where(c => c.Count > 0).ToList();
    }

    private async Task<Dictionary<string, (Guid? Person, Team? Team)>> Targets(Guid userId, IReadOnlyList<TenantRemovalOwner> owners, CancellationToken ct)
    {
        if (owners.Any(o => !OwnedKinds.Contains(o.Kind))) throw Problems.Invalid("owners", "unknown_kind", "Name a kind of work the member can own.");
        if (owners.Select(o => o.Kind).Distinct().Count() != owners.Count) throw Problems.Invalid("owners", "duplicate", "Name each kind of work once.");
        if (owners.Any(o => (o.UserId is null) == (o.TeamKey is null)))
            throw Problems.Invalid("owners", "one_owner", "Name a person or a team as each new owner, not both.");
        var people = owners.Where(o => o.UserId is not null).Select(o => o.UserId!.Value).Distinct().ToList();
        var active = await db.Memberships.Where(m => people.Contains(m.UserId) && m.UserId != userId && m.DeactivatedAt == null).Select(m => m.UserId).ToListAsync(ct);
        if (people.Except(active).Any()) throw Problems.Of("unknown_member", "A new owner must be another current member of your organisation.");
        if (owners.Any(o => o.TeamKey is not null && PersonOnly.Contains(o.Kind)))
            throw Problems.Invalid("owners", "person_only", "Cases and actions pass to a person, never to a team.");
        if (owners.FirstOrDefault(o => o.Kind == "case")?.UserId is { } caseOwner
            && !await db.Memberships.AnyAsync(m => m.UserId == caseOwner && m.DeactivatedAt == null && m.MembershipRoles.Any(mr => RoleQueries.Granting(db, Permissions.CasesWork).Contains(mr.RoleId)), ct))
            throw Problems.Of("unknown_member", "A case's new owner must be a member who works cases.");
        var keys = owners.Where(o => o.TeamKey is not null).Select(o => o.TeamKey!).Distinct().ToList();
        var teams = await db.Teams.Where(t => keys.Contains(t.Key) && t.Active).ToListAsync(ct);
        if (teams.Count != keys.Count) throw Problems.Of("unknown_key", "That is not one of your organisation's teams.");
        return owners.ToDictionary(o => o.Kind, o => (o.UserId, o.TeamKey is null ? null : teams.Single(t => t.Key == o.TeamKey)));
    }

    /// <summary>Hands every row of one kind to its new owner, with one audit event per row naming the owner columns before and after.</summary>
    private async Task Move(string kind, Guid userId, Guid? person, Team? team, string name, CancellationToken ct)
    {
        var summary = $"Reassigned on the removal of {name}.";
        switch (kind)
        {
            case "register_entry":
                foreach (var row in await db.TenantObligations.AsTracking().Where(o => o.FirstLineOwnerId == userId || o.ComplianceContactId == userId).OrderBy(o => o.Id).ToListAsync(ct))
                {
                    var before = new { firstLineOwnerId = row.FirstLineOwnerId, complianceContactId = row.ComplianceContactId, ownerTeamId = row.OwnerTeamId };
                    // To a team, the entry's owner becomes the team and the person columns the member held are cleared:
                    // a compliance contact is always a person (D-108).
                    if (team is not null) row.OwnerTeamId = team.Id;
                    if (row.FirstLineOwnerId == userId) row.FirstLineOwnerId = person;
                    if (row.ComplianceContactId == userId) row.ComplianceContactId = person;
                    row.Version += 1;
                    await Save("tenant_obligation", row.Id, await Heading(row.ObligationId, ct), summary, before,
                        new { firstLineOwnerId = row.FirstLineOwnerId, complianceContactId = row.ComplianceContactId, ownerTeamId = row.OwnerTeamId }, kind, ct);
                }
                break;
            case "register_entity":
                foreach (var row in await db.TenantObligationScopes.AsTracking().Include(s => s.TenantObligation).Where(s => s.OwnerId == userId).OrderBy(s => s.Id).ToListAsync(ct))
                {
                    var before = new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId };
                    (row.OwnerId, row.OwnerTeamId) = (person, team?.Id);
                    row.Version += 1;
                    await Save("tenant_obligation_scope", row.Id, await Heading(row.TenantObligation.ObligationId, ct), summary, before,
                        new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId }, kind, ct);
                }
                break;
            case "gap":
                foreach (var row in await db.Gaps.AsTracking().Where(g => g.OwnerId == userId && g.Status.Kind != "closed").OrderBy(g => g.Id).ToListAsync(ct))
                {
                    var before = new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId };
                    (row.OwnerId, row.OwnerTeamId) = (person, team?.Id);
                    row.Version += 1;
                    await Save("gap", row.Id, row.Title, summary, before, new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId }, kind, ct);
                }
                break;
            case "duty_occurrence":
                foreach (var row in await db.DutyOccurrences.AsTracking().Include(d => d.RecurringDuty).Where(d => d.OwnerId == userId && OpenDuty.Contains(d.Status)).OrderBy(d => d.Id).ToListAsync(ct))
                {
                    var before = new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId };
                    (row.OwnerId, row.OwnerTeamId) = (person, team?.Id);
                    row.Version += 1;
                    await Save("duty_occurrence", row.Id, row.RecurringDuty.Title, summary, before, new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId }, kind, ct);
                }
                break;
            case "internal_item":
                foreach (var row in await db.InternalItems.AsTracking().Where(i => i.OwnerUserId == userId && i.Active).OrderBy(i => i.Id).ToListAsync(ct))
                {
                    var before = new { ownerUserId = row.OwnerUserId, ownerTeamId = row.OwnerTeamId };
                    (row.OwnerUserId, row.OwnerTeamId) = (person, team?.Id);
                    await Save("internal_item", row.Id, row.Name, summary, before, new { ownerUserId = row.OwnerUserId, ownerTeamId = row.OwnerTeamId }, kind, ct);
                }
                break;
            case "case":
                // The team beside a case's owner is the team's and stays (TEN-S3).
                foreach (var row in await db.ChangeCases.AsTracking().Include(c => c.Change).Where(c => c.OwnerId == userId && !ClosedCase.Contains(c.Status)).OrderBy(c => c.Id).ToListAsync(ct))
                {
                    var before = new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId };
                    row.OwnerId = person;
                    row.Version += 1;
                    await Save("change_case", row.Id, row.Change.Title, summary, before, new { ownerId = row.OwnerId, ownerTeamId = row.OwnerTeamId }, kind, ct,
                        Assigned("change_case", row.Id, person!.Value));
                }
                break;
            case "action":
                foreach (var row in await db.CaseActions.AsTracking().Where(a => a.OwnerId == userId && a.DoneAt == null && a.RemovedAt == null).OrderBy(a => a.Id).ToListAsync(ct))
                {
                    var before = new { ownerId = row.OwnerId };
                    row.OwnerId = person!.Value;
                    row.Version += 1;
                    await Save("action", row.Id, row.Title, summary, before, new { ownerId = row.OwnerId }, kind, ct, Assigned("action", row.Id, row.OwnerId));
                }
                break;
        }
    }

    private async Task Save(string subjectType, Guid id, string title, string summary, object before, object after, string kind, CancellationToken ct, object? payload = null)
    {
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry($"{kind}.reassigned", subjectType, id, title, summary, before, after, Payload: payload), ct);
    }

    /// <summary>The outbox payload that tells a moved case's or action's new owner, in the shape a triage's move carries.</summary>
    private object Assigned(string subjectType, Guid id, Guid owner) =>
        new { notify = new Notice("assigned", subjectType, id, [new NoticeCandidate(owner, "owner")], caller.UserId) };

    private async Task<string> Heading(Guid obligationId, CancellationToken ct) =>
        await db.Obligations.Where(o => o.Id == obligationId)
            .Select(o => (o.Instrument.ShortName != "" ? o.Instrument.ShortName : o.Instrument.OfficialRef) + ", " + o.RefLabel)
            .FirstOrDefaultAsync(ct) ?? "";

    private static ProblemException ReassignmentRequired(IEnumerable<TenantOpenWork> counts) =>
        new(422, "reassignment_required", "This member still holds work. Name a new owner for each kind before removing them.")
        {
            Errors = counts.Select(c => new FieldError(c.Kind, "reassignment_required", $"{c.Count} need a new owner.", c.Count)).ToList(),
        };
}
