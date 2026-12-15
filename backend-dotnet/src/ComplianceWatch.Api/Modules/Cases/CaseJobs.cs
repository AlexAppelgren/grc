using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>The SQL twin of the footprint rule over a case's change: its own scope terms plus the terms its authority's jurisdiction reaches (D-28, D-29). A flag never scopes (WAT-03).</summary>
internal static class Footprint
{
    public const string Verdict = """
        taxonomy_in_footprint(array_cat(
            ARRAY(SELECT ct.term_id FROM change_term ct WHERE ct.change_id = c.change_id AND ct.term_id IS NOT NULL),
            ARRAY(SELECT t.id FROM regulatory_change rc JOIN authority a ON a.id = rc.authority_id
                  JOIN taxonomy_term t ON true LEFT JOIN jurisdiction j ON j.id = t.jurisdiction_id
                  WHERE rc.id = c.change_id AND (t.jurisdiction_id = a.jurisdiction_id OR j.parent_id = a.jurisdiction_id))))
        """;

    /// <summary>The verdict for one change, {0} its id.</summary>
    public const string ForChange = "SELECT " + Verdict + " AS \"Value\" FROM (SELECT {0}::uuid AS change_id) c";

    private const string Recompute = "UPDATE change_case c SET footprint_match = NOT c.footprint_match"
        + " WHERE c.status NOT IN ('closed', 'dismissed') AND c.footprint_match <> " + Verdict;

    /// <summary>Flips every open case whose verdict changed.</summary>
    public const string RecomputeAll = Recompute;

    /// <summary>Flips the open case of change {0} when its verdict changed.</summary>
    public const string RecomputeOne = Recompute + " AND c.change_id = {0}";
}

/// <summary>
/// A registered change opens the organisation's case for it (CAS-01): new, urgency the
/// agent's suggestion (else the default), the footprint verdict, the library's draft "So
/// what?" and a triage target of triage_target_hours. One case per change: a replay leaves
/// the case as it was. Nobody asked for it, so the actor is the system.
/// </summary>
public sealed class CaseCreation(AppDb db, Auditor auditor, TimeProvider clock) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = ["change.registered"];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var changeId = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.SubjectId).SingleAsync(ct);
        var change = await db.RegulatoryChanges.Where(r => r.Id == changeId)
            .Select(r => new { r.Id, r.Title, r.SoWhatDraft, r.SuggestedUrgencyId }).FirstOrDefaultAsync(ct);
        if (change is null) return;
        var urgency = change.SuggestedUrgencyId
                      ?? await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM urgency WHERE is_default AND active ORDER BY sort_order, key LIMIT 1").SingleAsync(ct);
        var hours = await db.Organisations.Select(o => o.TriageTargetHours).SingleAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var match = await db.Database.SqlQueryRaw<bool>(Footprint.ForChange, change.Id).SingleAsync(ct);
        var id = Guid.CreateVersion7();
        var inserted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO change_case (id, status, urgency_confirmed, footprint_match, so_what_text, so_what_confirmed, closed_note,
                                     triage_due_at, version, created_at, updated_at, change_id, urgency_id)
            VALUES ({id}, 'new', false, {match}, {change.SoWhatDraft}, false, '', {now.AddHours(hours)}, 1, {now}, {now}, {change.Id}, {urgency})
            ON CONFLICT (change_id) DO NOTHING
            """, ct);
        if (inserted == 0) return;
        await auditor.Record(new AuditEntry("case.created", CaseCore.SubjectType, id, change.Title,
            "A registered change opened a case that needs triage.",
            After: new { status = Category.New, footprintMatch = match, urgencyConfirmed = false },
            Actor: Actor.System("change-registered")), ct);
    }
}

/// <summary>
/// Re-decides the footprint verdict of open cases when the regulatory scope moves (every open
/// case) or a change's facts move (that change's open case). Only rows whose verdict changed
/// are written, with one audit row naming how many moved. A finished case is never re-decided.
/// </summary>
public sealed class FootprintMatching(AppDb db, Auditor auditor) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = ["footprint.change_approved", "regulatory_change.facts_updated"];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        Guid? changeId = evt.Topic == "regulatory_change.facts_updated"
            ? await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.SubjectId).SingleAsync(ct)
            : null;
        if (evt.Topic == "regulatory_change.facts_updated" && changeId is null) return;
        var moved = changeId is null
            ? await db.Database.ExecuteSqlRawAsync(Footprint.RecomputeAll, ct)
            : await db.Database.ExecuteSqlRawAsync(Footprint.RecomputeOne, [changeId.Value], ct);
        if (moved == 0) return;
        var organisation = await db.Organisations.Select(o => o.Id).SingleAsync(ct);
        await auditor.Record(new AuditEntry("case.footprint_match_recomputed", "footprint", organisation, "Regulatory scope",
            "The regulatory scope moved, so open cases were re-checked against it.",
            After: new { casesMoved = moved, changeId = changeId?.ToString() }, Actor: Actor.System("footprint-recompute")), ct);
    }
}

/// <summary>
/// Reminders before and after a due date on the organisation's own clock (COL-02), run once
/// its local time reaches REMINDER_SEND_HOUR. A new case whose triage target falls on today
/// plus a reminder_days_before is due_soon, and one that passed since the previous send is
/// overdue: the members who triage cases are candidates. An open action due on today plus a
/// lead day is due_soon, and one due yesterday is overdue: its owner and the owner's teams are
/// candidates. Each reminder is an audit row whose outbox event carries the notice for the
/// collaboration module; today's audit row is the once key, and an advisory lock serialises
/// overlapping runs.
/// </summary>
public sealed class CaseReminders(AppDb db, Auditor auditor, CaseCore core, CasesSettings settings, Settings platform) : IScheduledJob
{
    public string Name => "cases.reminders";
    public TimeSpan Every => TimeSpan.FromMinutes(15);

    public Task Run(CancellationToken ct) => db.InTransaction(async () =>
    {
        var org = await db.Organisations.Select(o => new { o.ReminderDaysBefore }).SingleAsync(ct);
        var (zone, today) = await core.OrgClock(ct);
        if (TimeZoneInfo.ConvertTimeFromUtc(core.Now, zone).Hour != settings.ReminderSendHour) return;
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext('collab-reminders:organisation'))", ct);
        var midnight = At(today, 0, zone);
        var sent = await db.AuditEvents.Where(a => a.Created >= midnight && (a.Action == DueSoon || a.Action == Overdue))
            .Select(a => new { a.Action, a.SubjectId }).ToListAsync(ct);
        bool Already(string action, Guid id) => sent.Any(s => s.Action == action && s.SubjectId == id);

        // Triage
        var moment = At(today, settings.ReminderSendHour, zone);
        var previous = At(today.AddDays(-1), settings.ReminderSendHour, zone);
        var leadDays = org.ReminderDaysBefore.Select(d => (From: At(today.AddDays(d), 0, zone), To: At(today.AddDays(d + 1), 0, zone))).ToList();
        var newCases = await db.ChangeCases.Where(c => c.Status == Category.New && c.TriageDueAt != null)
            .OrderBy(c => c.Id).Select(c => new { c.Id, c.ChangeId, Due = c.TriageDueAt!.Value, c.Change.Title }).ToListAsync(ct);
        var dueCases = newCases.Where(c => (c.Due > previous && c.Due <= moment) || leadDays.Any(l => c.Due >= l.From && c.Due < l.To)).ToList();
        if (dueCases.Count > 0)
        {
            var triagers = await core.Holding(Permissions.CasesTriage).Distinct().OrderBy(id => id).ToListAsync(ct);
            foreach (var c in dueCases)
            {
                var action = c.Due <= moment ? Overdue : DueSoon;
                if (Already(action, c.Id)) continue;
                var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(c.Due, zone));
                await Remind(action, CaseCore.SubjectType, c.Id, c.Title, triagers.Select(id => new NoticeCandidate(id, "triage")).ToList(), date, c.ChangeId, ct);
            }
        }

        // Actions
        var yesterday = today.AddDays(-1);
        var days = org.ReminderDaysBefore.Select(d => today.AddDays(d)).Append(yesterday).ToList();
        var actions = await db.CaseActions.Where(a => a.DoneAt == null && a.RemovedAt == null && days.Contains(a.DueDate))
            .OrderBy(a => a.Id).Select(a => new { a.Id, a.OwnerId, a.DueDate, a.Case.ChangeId, a.Case.Change.Title }).ToListAsync(ct);
        if (actions.Count == 0) return;
        var owners = actions.Select(a => a.OwnerId).Distinct().ToList();
        var teamsOf = await db.TeamMembers.Where(t => owners.Contains(t.UserId)).Select(t => new { t.UserId, t.TeamId }).ToListAsync(ct);
        var teamIds = teamsOf.Select(t => t.TeamId).Distinct().ToList();
        var members = await db.TeamMembers.Where(t => teamIds.Contains(t.TeamId)).Select(t => new { t.TeamId, t.UserId }).ToListAsync(ct);
        foreach (var a in actions)
        {
            var action = a.DueDate == yesterday ? Overdue : DueSoon;
            if (Already(action, a.Id)) continue;
            var candidates = new List<NoticeCandidate> { new(a.OwnerId, "owner") };
            foreach (var team in teamsOf.Where(t => t.UserId == a.OwnerId))
                candidates.AddRange(members.Where(m => m.TeamId == team.TeamId).Select(m => new NoticeCandidate(m.UserId, "team")));
            await Remind(action, "action", a.Id, a.Title, candidates, a.DueDate, a.ChangeId, ct);
        }
    }, ct);

    public const string DueSoon = "case.reminder_due_soon";
    public const string Overdue = "case.reminder_overdue";

    private Task Remind(string action, string subjectType, Guid id, string title, IReadOnlyList<NoticeCandidate> candidates, DateOnly date, Guid changeId, CancellationToken ct)
    {
        var kind = action == Overdue ? "overdue" : "due_soon";
        return auditor.Record(new AuditEntry(action, subjectType, id, title, $"A reminder that something is {kind.Replace('_', ' ')} was sent.",
            After: new { dueDate = date.ToString("yyyy-MM-dd"), candidateIds = candidates.Select(c => c.UserId.ToString()).Distinct().ToList() },
            Payload: new
            {
                notify = new Notice(kind, subjectType, id, candidates,
                    Mail: new { template = kind, date = date.ToString("yyyy-MM-dd"), link = $"{platform.AppBaseUrl}/watch/{changeId}" }),
            },
            Actor: Actor.System("collab reminders")), ct);
    }

    internal static DateTime At(DateOnly day, int hour, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, 0)), zone);
}

/// <summary>
/// Escalation of overdue actions, once (COL-02, D-21), at the organisation's local
/// REMINDER_SEND_HOUR. An open action overdue by at least the organisation's
/// escalate_after_days escalates to its owner, the heads of the owner's teams' departments
/// (org_unit.head_user) and every active holder of escalate_to_role (by key). With no head to
/// find the role holders alone are candidates, and the audit row says so. The action.escalated
/// audit row marks the action so it never escalates again; its outbox event carries the
/// notice. The audit row holds ids, dates and counts only.
/// </summary>
public sealed class CaseEscalation(AppDb db, Auditor auditor, CaseCore core, CasesSettings settings, Settings platform) : IScheduledJob
{
    public const string Escalated = "action.escalated";

    public string Name => "cases.escalation";
    public TimeSpan Every => TimeSpan.FromMinutes(15);

    public Task Run(CancellationToken ct) => db.InTransaction(async () =>
    {
        var org = await db.Organisations.Select(o => new { o.EscalateAfterDays, o.EscalateToRole }).SingleAsync(ct);
        var (zone, today) = await core.OrgClock(ct);
        if (TimeZoneInfo.ConvertTimeFromUtc(core.Now, zone).Hour != settings.ReminderSendHour) return;
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext('collab-escalation:organisation'))", ct);
        var cutoff = today.AddDays(-org.EscalateAfterDays);
        var escalated = db.AuditEvents.Where(a => a.Action == Escalated && a.SubjectType == "action" && a.SubjectId != null).Select(a => a.SubjectId!.Value);
        var actions = await db.CaseActions.Where(a => a.DoneAt == null && a.RemovedAt == null && a.DueDate <= cutoff && !escalated.Contains(a.Id))
            .OrderBy(a => a.Id).Select(a => new { a.Id, a.OwnerId, a.DueDate, a.Case.ChangeId, a.Case.Change.Title, Owner = a.Owner.Name }).ToListAsync(ct);
        if (actions.Count == 0) return;
        var owners = actions.Select(a => a.OwnerId).Distinct().ToList();
        var heads = await db.TeamMembers.Where(t => owners.Contains(t.UserId) && t.Team.OrgUnit != null && t.Team.OrgUnit.HeadUserId != null)
            .Select(t => new { t.UserId, Head = t.Team.OrgUnit!.HeadUserId!.Value }).ToListAsync(ct);
        var roleHolders = await core.ActiveMembers().Where(m => m.MembershipRoles.Any(r => r.Role.Key == org.EscalateToRole))
            .Select(m => m.UserId).Distinct().OrderBy(id => id).ToListAsync(ct);
        foreach (var a in actions)
        {
            var actionHeads = heads.Where(h => h.UserId == a.OwnerId).Select(h => h.Head).Distinct().Order().ToList();
            var candidates = new List<NoticeCandidate> { new(a.OwnerId, "owner") };
            candidates.AddRange(actionHeads.Select(id => new NoticeCandidate(id, "department_head")));
            candidates.AddRange(roleHolders.Select(id => new NoticeCandidate(id, "escalation_role")));
            var overdue = today.DayNumber - a.DueDate.DayNumber;
            var due = a.DueDate.ToString("yyyy-MM-dd");
            await auditor.Record(new AuditEntry(Escalated, "action", a.Id, a.Title, $"An action {overdue} days overdue was escalated.",
                After: new
                {
                    dueDate = due,
                    daysOverdue = overdue,
                    departmentHeadIds = actionHeads.Select(id => id.ToString()).ToList(),
                    departmentHeadMissing = actionHeads.Count == 0,
                    escalateToRole = org.EscalateToRole,
                    candidateIds = candidates.Select(c => c.UserId.ToString()).Distinct().ToList(),
                },
                Payload: new
                {
                    notify = new Notice("escalation", "action", a.Id, candidates,
                        Mail: new { template = "escalation", date = due, count = overdue, name = a.Owner, link = $"{platform.AppBaseUrl}/watch/{a.ChangeId}" }),
                },
                Actor: Actor.System("collab escalation")), ct);
        }
    }, ct);
}

/// <summary>The cases counts behind Today's "Decide now" panel: every key present, 0 for what the caller may not do.</summary>
public sealed class CaseCounts(AppDb db) : IMeCounter
{
    public async Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct)
    {
        var me = caller.RequireUserId();
        return new Dictionary<string, int>
        {
            ["triage"] = caller.Has(Permissions.CasesTriage) ? await db.ChangeCases.CountAsync(c => c.Status == Category.New, ct) : 0,
            ["assignedToMe"] = await db.ChangeCases.CountAsync(c => c.OwnerId == me && c.Status != Category.Closed && c.Status != Category.Dismissed, ct),
            ["signoffs"] = caller.Has(Permissions.CasesSignoff)
                ? await db.ChangeCases.CountAsync(c => c.Status == Category.Signoff && c.SignoffRequestedById != me, ct)
                : 0,
        };
    }
}
