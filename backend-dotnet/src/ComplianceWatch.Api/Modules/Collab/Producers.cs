using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Register;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Collab;

/// <summary>
/// involved_item_changed (collab/producers.py, COL-02, D-25, D-97): a confirmed change-to-
/// obligation link and an applied obligation version tell the people involved in the register
/// entry: owner and owning team, entity-row owners and teams, live participants. The person
/// who confirmed or applied is left out; an agent is nobody's member.
/// </summary>
public sealed class InvolvedItemChanged(AppDb db, Notifier notifier) : IOutboxHandler
{
    public const string CurationConfirmed = "regulatory_change.curation_confirmed";
    public const string VersionApplied = "obligation.version_applied";

    public IReadOnlyCollection<string> Topics { get; } = [CurationConfirmed, VersionApplied];

    private sealed record Involved(Guid EntryId, Guid? UserId, Guid? TeamId, string Reason);

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var audit = await db.AuditEvents.SingleAsync(a => a.Id == evt.AuditEventId, ct);
        var obligationIds = evt.Topic == VersionApplied
            ? (audit.SubjectId is { } id ? [id] : [])
            : Confirmed(audit.After);
        if (obligationIds.Count == 0) return;
        var actorId = audit.ActorType == "user" ? audit.ActorId : null;
        var rows = await db.Query<Involved>(
            """
            SELECT e.id AS "EntryId", e.first_line_owner_id AS "UserId", e.owner_team_id AS "TeamId", 'owner' AS "Reason"
            FROM tenant_obligation e WHERE e.obligation_id = ANY(@ids)
            UNION ALL
            SELECT s.tenant_obligation_id, s.owner_id, s.owner_team_id, 'owner'
            FROM tenant_obligation_scope s JOIN tenant_obligation e ON e.id = s.tenant_obligation_id WHERE e.obligation_id = ANY(@ids)
            UNION ALL
            SELECT p.tenant_obligation_id, p.user_id, p.team_id, 'participant'
            FROM participant p JOIN tenant_obligation e ON e.id = p.tenant_obligation_id WHERE e.obligation_id = ANY(@ids) AND p.removed_at IS NULL
            """, ("ids", obligationIds.ToArray())).ToListAsync(ct);
        var teams = rows.Where(r => r.TeamId is not null).Select(r => r.TeamId!.Value).Distinct().ToList();
        var members = (await db.TeamMembers.Where(m => teams.Contains(m.TeamId)).Select(m => new { m.TeamId, m.UserId }).ToListAsync(ct))
            .ToLookup(m => m.TeamId, m => m.UserId);
        foreach (var entry in rows.GroupBy(r => r.EntryId).OrderBy(g => g.Key))
        {
            var candidates = entry.Where(r => r.UserId is not null).Select(r => (r.UserId!.Value, r.Reason))
                .Concat(entry.Where(r => r.TeamId is not null).SelectMany(r => members[r.TeamId!.Value].Select(u => (u, "team"))))
                .Where(c => c.Item1 != actorId);
            await notifier.Notify(NotificationKinds.InvolvedItemChanged, "tenant_obligation", entry.Key, candidates, null, ct);
        }
    }

    /// <summary>The obligations a confirmation's audit row names as "obligation:&lt;id&gt;" (watch/curation.py).</summary>
    private static List<Guid> Confirmed(string after)
    {
        using var doc = JsonDocument.Parse(after);
        if (!doc.RootElement.TryGetProperty("confirmed", out var confirmed) || confirmed.ValueKind != JsonValueKind.Array) return [];
        return confirmed.EnumerateArray().Select(e => e.GetString() ?? "")
            .Where(n => n.StartsWith("obligation:", StringComparison.Ordinal))
            .Select(n => Guid.TryParse(n["obligation:".Length..], out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty).ToList();
    }
}

/// <summary>
/// SEB edition (FBK-03): the product team's decision on a person's feedback tells its sender,
/// the way a participation tells the person added: one in-product notification titled by the
/// feedback's number, never by what anyone wrote. The person who decided is never told.
/// </summary>
public sealed class FeedbackTriaged(AppDb db, Notifier notifier) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = ["feedback.triaged"];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(evt.Payload);
        if (!doc.RootElement.TryGetProperty("feedbackId", out var feedback) || !doc.RootElement.TryGetProperty("recipientId", out var recipient)) return;
        var audit = await db.AuditEvents.SingleAsync(a => a.Id == evt.AuditEventId, ct);
        var actorId = audit.ActorType == "user" ? audit.ActorId : null;
        var recipientId = recipient.GetGuid();
        if (recipientId == actorId) return;
        await notifier.Notify(NotificationKinds.FeedbackTriaged, "feedback", feedback.GetGuid(), [(recipientId, "sender")], actorId, ct);
    }
}

/// <summary>
/// A risk acceptance waits for a second person (REG-03): everyone who may approve it is told,
/// except the person who asked, because four eyes means they never can. The notification
/// names the register entry by its obligation's title, never by what anyone typed on the gap.
/// </summary>
public sealed class RiskAcceptanceRequested(AppDb db, Notifier notifier) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [GapsLogic.RiskAcceptanceRequested];

    public Task Handle(OutboxEvent evt, CancellationToken ct) => db.InTransaction(async () =>
    {
        var audit = await db.AuditEvents.SingleAsync(a => a.Id == evt.AuditEventId, ct);
        var requesterId = audit.ActorType == "user" ? audit.ActorId : null;
        // Only while the request still waits: a redelivery after the decision tells nobody.
        var entryId = await db.Gaps.Where(g => g.Id == audit.SubjectId && g.AcceptanceRequestedById != null && g.AcceptedById == null)
            .Select(g => (Guid?)g.TenantObligationId).FirstOrDefaultAsync(ct);
        if (entryId is null) return;
        var approvers = await db.Query<Guid>(
            """
            SELECT DISTINCT m.user_id AS "Value" FROM membership m
            JOIN membership_role mr ON mr.membership_id = m.id
            JOIN tenant_role r ON r.id = mr.role_id AND r.active
            WHERE m.deactivated_at IS NULL AND @permission = ANY(r.permissions)
            """, ("permission", Permissions.RiskAcceptApprove)).ToListAsync(ct);
        await notifier.Notify(NotificationKinds.ApprovalRequested, "tenant_obligation", entryId.Value,
            approvers.Where(id => id != requesterId).Select(id => (id, "approver")), requesterId, ct);
    }, ct);
}

/// <summary>
/// The monthly cap paused one of the organisation's own agents (AGT-06; agents/tasks.py
/// `_notify_cap`): everyone who manages agents is told, once. The pause names them in its
/// event, and the notifier checks again that each may still see the agent. A person's own
/// pause carries no one to tell.
/// </summary>
public sealed class AgentPaused(AppDb db, Notifier notifier) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = ["agents.tenant_agent_paused"];

    public Task Handle(OutboxEvent evt, CancellationToken ct) => db.InTransaction(async () =>
    {
        using var doc = JsonDocument.Parse(evt.Payload);
        if (!doc.RootElement.TryGetProperty("recipientIds", out var recipients) || recipients.ValueKind != JsonValueKind.Array) return;
        var agentId = doc.RootElement.GetProperty("tenantAgentId").GetGuid();
        var reason = doc.RootElement.GetProperty("reason").GetString() ?? "";
        // Delivered twice, told once.
        var pausedAt = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.Created).SingleAsync(ct);
        if (await db.Notifications.AnyAsync(n => n.SubjectType == "tenant_agent" && n.SubjectId == agentId && n.Kind == NotificationKinds.Escalation && n.CreatedAt >= pausedAt, ct))
            return;
        await notifier.Notify(NotificationKinds.Escalation, "tenant_agent", agentId, recipients.EnumerateArray().Select(r => (r.GetGuid(), reason)), null, ct);
    }, ct);
}

/// <summary>
/// The notifications the Cases module owes (collab/notify.py, COL-02, D-34): its writes carry a
/// `notify` block of kind, record, candidates with reasons, actor and mail facts in their
/// outbox payload, and this turns the block into notification rows through the recipient
/// check, preferences and delegation, then mails the reminders and escalations. The block holds
/// ids, dates and counts only; titles are read here, per reader. A member's removal carries the
/// same block on each case and action it moved, so the new owner is told.
/// </summary>
public sealed class CaseNotices(AppDb db, Notifier notifier, MailDesk desk, Settings settings, CollabSettings collab, TimeProvider clock) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = ["case.moved", "case.reassigned", "action.reassigned", "case.reminder_due_soon", "case.reminder_overdue", "action.escalated"];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(evt.Payload);
        if (!doc.RootElement.TryGetProperty("notify", out var notify) || notify.ValueKind != JsonValueKind.Object) return;
        var kind = notify.GetProperty("kind").GetString()!;
        var candidates = notify.GetProperty("candidates").EnumerateArray()
            .Select(c => (c.GetProperty("userId").GetGuid(), c.GetProperty("reason").GetString() ?? "")).ToList();
        Guid? actorId = notify.TryGetProperty("actorId", out var actor) && actor.ValueKind == JsonValueKind.String ? actor.GetGuid() : null;
        var rows = await notifier.Notify(kind, notify.GetProperty("subjectType").GetString()!, notify.GetProperty("subjectId").GetGuid(),
            candidates.Where(c => c.Item1 != actorId), actorId, ct);
        if (!notify.TryGetProperty("mail", out var mail) || mail.ValueKind != JsonValueKind.Object) return;
        string? Text(string name) => mail.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var context = new MailContext(Date: Text("date") is { } d ? DateOnly.Parse(d, System.Globalization.CultureInfo.InvariantCulture) : null,
            Count: mail.TryGetProperty("count", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : null, Name: Text("name"), Link: Text("link"));
        await desk.MailNotified(rows, Text("template") ?? kind, context, await Org.Today(db, clock, ct), settings, collab, ct);
    }
}
