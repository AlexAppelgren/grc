using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Register;

namespace ComplianceWatch.Modules.Collab;

/// <summary>
/// People and teams taking part in a register entry or a case (COL-04, CAS-03, D-18 to D-20).
/// Participation is attention, never access: it puts a record on My work and in notifications
/// and grants nothing. Ids only in the audit.
/// </summary>
public sealed class ParticipantsLogic(AppDb db, Caller caller, Auditor auditor, Notifier notifier, CollabSettings settings, TimeProvider clock)
{
    public static readonly IReadOnlyDictionary<string, string> ReadPermission = new Dictionary<string, string>
    {
        ["obligation"] = Permissions.RegisterRead, ["change"] = Permissions.CasesRead,
    };

    public static readonly IReadOnlyDictionary<string, string> EditPermission = new Dictionary<string, string>
    {
        ["obligation"] = Permissions.RegisterEdit, ["change"] = Permissions.CasesContribute,
    };

    /// <summary>The record a participation hangs on: the register entry or the case, its audit subject and title.</summary>
    private sealed record Target(Guid Id, bool OnCase, string AuditType, string Title)
    {
        public IQueryable<Participant> Rows(AppDb db) => OnCase
            ? db.Participants.Where(p => p.CaseId == Id && p.RemovedAt == null)
            : db.Participants.Where(p => p.TenantObligationId == Id && p.RemovedAt == null);
    }

    private sealed record CaseRow(Guid Id, string Status, string Title);

    private static string Kind(string subjectType) => subjectType is "obligation" or "change"
        ? subjectType
        : throw Problems.Invalid("subjectType", "enum", "subjectType must be obligation or change.");

    /// <summary>"{instrument short name}, {reference}" for the audit row; an obligation that does not exist is the one 404.</summary>
    public static async Task<string> Heading(AppDb db, Guid obligationId, CancellationToken ct)
    {
        var row = await db.Obligations.Where(o => o.Id == obligationId)
            .Select(o => new { o.RefLabel, o.Instrument.ShortName, o.Instrument.OfficialRef }).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();
        return $"{ShortNames.Shown(row.ShortName, row.OfficialRef)}, {row.RefLabel}";
    }

    private async Task<CaseRow> Case(Guid changeId, bool forUpdate, CancellationToken ct) =>
        await db.Query<CaseRow>(
            $"""SELECT cc.id AS "Id", cc.status AS "Status", c.title AS "Title" FROM change_case cc JOIN regulatory_change c ON c.id = cc.change_id WHERE cc.change_id = @change {(forUpdate ? "FOR UPDATE OF cc" : "")}""",
            ("change", changeId)).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();

    public async Task<CollabParticipantPage> List(string subjectType, Guid subjectId, (int Limit, int Offset) page, CancellationToken ct)
    {
        Refuse.Unless(caller, ReadPermission[Kind(subjectType)]);
        Target? target;
        if (subjectType == "obligation")
        {
            var title = await Heading(db, subjectId, ct);
            var entry = await db.TenantObligations.Where(e => e.ObligationId == subjectId).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct);
            target = entry is null ? null : new Target(entry.Value, false, "tenant_obligation", title);
        }
        else
        {
            var row = await Case(subjectId, false, ct);
            target = new Target(row.Id, true, "change_case", row.Title);
        }
        if (target is null) return new CollabParticipantPage([], 0);
        var rows = target.Rows(db).OrderBy(p => p.AddedAt).ThenBy(p => p.Id);
        var ids = await rows.Skip(page.Offset).Take(page.Limit).Select(p => p.Id).ToListAsync(ct);
        var order = await Org.LanguageOrder(db, caller.UserId, ct);
        var items = new List<CollabParticipant>();
        foreach (var id in ids) items.Add(await Out(id, order, ct));
        return new CollabParticipantPage(items, await rows.CountAsync(ct));
    }

    private sealed record ParticipantRow(Guid Id, Guid? UserId, string? UserName, string? TeamKey, string? TeamKind, string? TeamLabel,
        Guid AddedById, string AddedByName, DateTime AddedAt);

    private async Task<CollabParticipant> Out(Guid id, string[] order, CancellationToken ct)
    {
        var r = await db.Query<ParticipantRow>(
            $"""
            SELECT p.id AS "Id", p.user_id AS "UserId", u.name AS "UserName", t.key AS "TeamKey", t.kind AS "TeamKind",
                   CASE WHEN t.id IS NULL THEN NULL ELSE {CollabSql.Label("team", "t")} END AS "TeamLabel",
                   p.added_by_id AS "AddedById", a.name AS "AddedByName", p.added_at AS "AddedAt"
            FROM participant p LEFT JOIN app_user u ON u.id = p.user_id LEFT JOIN team t ON t.id = p.team_id
            JOIN app_user a ON a.id = p.added_by_id WHERE p.id = @id
            """, ("id", id), ("order", order)).SingleAsync(ct);
        return new CollabParticipant(r.Id, r.UserId is { } u ? new NamedRef(u, r.UserName!) : null,
            r.TeamKey is null ? null : new VocabRef(r.TeamKey, r.TeamKind, r.TeamLabel!), new NamedRef(r.AddedById, r.AddedByName), r.AddedAt);
    }

    public async Task<CollabParticipant> Add(CollabParticipantInput body, CancellationToken ct)
    {
        var kind = Kind(body.SubjectType);
        Refuse.Unless(caller, EditPermission[kind]);
        Refuse.ReadOnly(caller);
        if ((body.UserId is null) == (body.TeamKey is null))
            throw Problems.Invalid("userId", "one_of", "Name either a person or a team.");
        Target target;
        if (kind == "obligation")
        {
            var title = await Heading(db, body.SubjectId, ct);
            var (person, team) = await Who(body.UserId, body.TeamKey, Permissions.RegisterRead, ct);
            var entryId = await EnsureRegisterEntry(db, auditor, body.SubjectId, title, ct);
            await db.Execute("SELECT 1 FROM tenant_obligation WHERE id = @id FOR UPDATE", ct, ("id", entryId));
            target = new Target(entryId, false, "tenant_obligation", title);
            return await AddTo(target, person, team, ct);
        }
        var row = await Case(body.SubjectId, true, ct);
        if (row.Status is "closed" or "dismissed")
            throw Problems.Of("invalid_transition", "This case is closed, so nobody new can take part in it.");
        var who = await Who(body.UserId, body.TeamKey, Permissions.CasesRead, ct);
        return await AddTo(new Target(row.Id, true, "change_case", row.Title), who.Person, who.Team, ct);
    }

    private async Task<(Guid? Person, Team? Team)> Who(Guid? userId, string? teamKey, string readPermission, CancellationToken ct)
    {
        Guid? person = null;
        if (userId is { } uid)
        {
            var granted = await db.Query<string[]>(
                """
                SELECT COALESCE(r.permissions, '{}') AS "Value" FROM membership m JOIN app_user u ON u.id = m.user_id
                LEFT JOIN membership_role mr ON mr.membership_id = m.id LEFT JOIN tenant_role r ON r.id = mr.role_id AND r.active
                WHERE m.user_id = @user AND m.deactivated_at IS NULL AND u.status = 'active'
                """, ("user", uid)).ToListAsync(ct);
            if (granted.Count == 0) throw Problems.Of("unknown_member", "That person is not a member here.");
            if (!granted.Any(p => p.Contains(readPermission)))
                throw Problems.Of("participant_cannot_read", "That person cannot open this record, so they cannot take part in it.");
            person = uid;
        }
        Team? team = null;
        if (teamKey is not null)
        {
            var key = teamKey.Trim().ToLowerInvariant();
            team = await db.Teams.FirstOrDefaultAsync(t => t.Key == key && t.Active, ct) ?? throw Problems.Of("unknown_key", "There is no such team.");
        }
        return (person, team);
    }

    private async Task<CollabParticipant> AddTo(Target target, Guid? person, Team? team, CancellationToken ct)
    {
        var live = target.Rows(db);
        if (await (person is not null ? live.Where(p => p.UserId == person) : live.Where(p => p.TeamId == team!.Id)).AnyAsync(ct))
            throw Problems.Of("already_participant", "They already take part in this.");
        if (await live.CountAsync(ct) >= settings.MaxParticipantsPerRecord)
            throw Problems.Of("too_many_participants", $"A record holds at most {settings.MaxParticipantsPerRecord} participants.");
        var adder = caller.RequireUserId();
        var row = new Participant
        {
            Id = Guid.CreateVersion7(), TenantObligationId = target.OnCase ? null : target.Id, CaseId = target.OnCase ? target.Id : null,
            UserId = person, TeamId = team?.Id, AddedById = adder, AddedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.Participants.Add(row);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("participant.added", target.AuditType, target.Id, target.Title, "Participant added.",
            After: new { participantId = row.Id, userId = person, teamId = team?.Id }), ct);
        // participant_added (collab/producers.py): the person, or the team's members; never the adder.
        var candidates = person is { } p
            ? [(p, "participant")]
            : (await db.TeamMembers.Where(m => m.TeamId == team!.Id).Select(m => m.UserId).ToListAsync(ct)).Select(u => (u, "team")).ToList();
        await notifier.Notify(NotificationKinds.ParticipantAdded, target.AuditType, target.Id, candidates.Where(c => c.Item1 != adder), null, ct);
        return await Out(row.Id, await Org.LanguageOrder(db, caller.UserId, ct), ct);
    }

    public async Task Remove(string subjectType, Guid subjectId, Guid participantId, CancellationToken ct)
    {
        var kind = Kind(subjectType);
        if (kind == "obligation") Refuse.Unless(caller, Permissions.RegisterRead);
        Refuse.ReadOnly(caller);
        var canEdit = caller.Has(EditPermission[kind]);
        Target? target;
        if (kind == "obligation")
        {
            var title = await Heading(db, subjectId, ct);
            var entry = await db.TenantObligations.Where(e => e.ObligationId == subjectId).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct);
            target = entry is null ? null : new Target(entry.Value, false, "tenant_obligation", title);
        }
        else
        {
            var row = await Case(subjectId, true, ct);
            target = new Target(row.Id, true, "change_case", row.Title);
        }
        var participant = target is null ? null : await db.Participants
            .FromSql($"SELECT * FROM participant WHERE id = {participantId} AND removed_at IS NULL FOR UPDATE").AsTracking()
            .FirstOrDefaultAsync(p => target.OnCase ? p.CaseId == target.Id : p.TenantObligationId == target.Id, ct);
        if (target is null || participant is null) throw Problems.NotFound();
        var leaving = participant.UserId == caller.UserId;
        if (!leaving && !canEdit) throw Refuse.Permission(EditPermission[kind]);
        participant.RemovedAt = clock.GetUtcNow().UtcDateTime;
        participant.RemovedById = caller.RequireUserId();
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(leaving ? "participant.left" : "participant.removed", target.AuditType, target.Id, target.Title,
            leaving ? "Participant left." : "Participant removed.", After: new { participantId = participant.Id }), ct);
    }

    /// <summary>
    /// The register entry on the obligation, created on the first write that needs it with its
    /// register.entry_created event (register/logic.py ensure_register_entry). A read never calls this.
    /// </summary>
    public static async Task<Guid> EnsureRegisterEntry(AppDb db, Auditor auditor, Guid obligationId, string heading, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        var created = await db.Execute(
            """
            INSERT INTO tenant_obligation (id, applicability, applicability_reason, status_note, process, system, evidence_location,
                version, updated_at, compliance_status_id, obligation_id)
            SELECT @id, 'not_assessed', '', '', '', '', '', 1, now(), s.id, @obligation
            FROM compliance_status s WHERE s.is_default AND s.active ORDER BY s.sort_order LIMIT 1
            ON CONFLICT (obligation_id) DO NOTHING
            """, ct, ("id", id), ("obligation", obligationId));
        if (created == 0) return await db.TenantObligations.Where(e => e.ObligationId == obligationId).Select(e => e.Id).SingleAsync(ct);
        await auditor.Record(new AuditEntry("register.entry_created", "tenant_obligation", id, heading, "Register entry created.",
            After: new { obligationId, applicability = "not_assessed" }), ct);
        return id;
    }
}
