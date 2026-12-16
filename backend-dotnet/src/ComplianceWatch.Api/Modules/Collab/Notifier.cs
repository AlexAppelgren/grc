using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Collab;

/// <summary>Tier-one kinds: what a notification is about. Stored as its key.</summary>
public static class NotificationKinds
{
    public const string Assigned = "assigned";
    public const string Mention = "mention";
    public const string SignoffRequested = "signoff_requested";
    public const string ApprovalRequested = "approval_requested";
    public const string DueSoon = "due_soon";
    public const string Overdue = "overdue";
    public const string Escalation = "escalation";
    public const string ProposalWaiting = "proposal_waiting";
    public const string SavedSearchHit = "saved_search_hit";
    public const string ParticipantAdded = "participant_added";
    public const string InvolvedItemChanged = "involved_item_changed";
    public const string ReviewDue = "review_due";
    /// <summary>SEB edition: the product team decided on a person's feedback (FBK-03).</summary>
    public const string FeedbackTriaged = "feedback_triaged";

    /// <summary>The kinds a person may switch off, and the preference that does (COL-02). An escalation never mutes.</summary>
    public static readonly IReadOnlyDictionary<string, string> Mutable = new Dictionary<string, string>
    {
        [Mention] = "mentions",
        [DueSoon] = "reminders",
        [Overdue] = "reminders",
        [ReviewDue] = "reminders",
        [Assigned] = "assignments",
    };

    /// <summary>The kinds that follow an away person to their delegate (TEN-04): work waiting on someone.</summary>
    public static readonly IReadOnlySet<string> Delegated = new HashSet<string> { DueSoon, Overdue, ReviewDue, Escalation, Assigned, SignoffRequested };
}

/// <summary>
/// The subject registry (collab/subjects.py): which records a notification or a comment may
/// name, the permission that reads each, and the title a person is shown, always the record's
/// own in the reader's language order and never text a person typed.
/// </summary>
public sealed record Subject(string ReadPermission, string TitleSql, bool TakesComments = true);

public static class Subjects
{
    public static readonly IReadOnlyDictionary<string, Subject> All = new Dictionary<string, Subject>
    {
        ["obligation"] = new(Permissions.LibraryRead,
            $"SELECT {CollabSql.ObligationTitle("o")} AS \"Value\" FROM obligation o WHERE o.id = @id"),
        ["change_case"] = new(Permissions.CasesRead,
            "SELECT c.title AS \"Value\" FROM change_case cc JOIN regulatory_change c ON c.id = cc.change_id WHERE cc.id = @id"),
        // An action's own title is typed by a person, so it is titled by its case's change.
        ["action"] = new(Permissions.CasesRead,
            "SELECT c.title AS \"Value\" FROM action a JOIN change_case cc ON cc.id = a.case_id JOIN regulatory_change c ON c.id = cc.change_id WHERE a.id = @id"),
        ["tenant_obligation"] = new(Permissions.RegisterRead,
            $"SELECT {CollabSql.ObligationTitle("o")} AS \"Value\" FROM tenant_obligation e JOIN obligation o ON o.id = e.obligation_id WHERE e.id = @id"),
        ["tenant_agent"] = new(Permissions.AgentsManage,
            "SELECT a.key AS \"Value\" FROM tenant_agent ta JOIN agent a ON a.id = ta.agent_id WHERE ta.id = @id"),
        // SEB edition: a person's own feedback, titled by its number, never by what they wrote.
        ["feedback"] = new(Permissions.FeedbackCreate,
            "SELECT 'Feedback ' || f.number AS \"Value\" FROM feedback f WHERE f.id = @id", TakesComments: false),
    };

    public static Subject Of(string kind, bool forComments = false) =>
        All.TryGetValue(kind, out var found) && (!forComments || found.TakesComments)
            ? found
            : throw Problems.Of("unsupported_subject", "This kind of record cannot be commented on or notified about.");

    /// <summary>The record's title in the language order, or null when there is no such record.</summary>
    public static async Task<string?> Title(AppDb db, Subject subject, Guid id, string[] order, CancellationToken ct) =>
        (await db.Query<string>(subject.TitleSql, ("id", id), ("order", order)).ToListAsync(ct)).FirstOrDefault();
}

/// <summary>
/// notify(): the only writer of a notification row (collab/logic.py). The recipient check:
/// active members whose roles read the subject, one row each, unless they switched the kind
/// off; the delegation hop for work waiting on someone. Runs in the caller's transaction.
/// </summary>
public sealed class Notifier(AppDb db, TimeProvider clock, ILogger<Notifier> log)
{
    private sealed record Reader(Guid UserId, string Prefs, Guid? DelegateId, DateOnly? OutOfOfficeUntil, string? Locale);

    public async Task<List<Notification>> Notify(string kind, string subjectType, Guid subjectId,
        IEnumerable<(Guid UserId, string Reason)> candidates, Guid? actorId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("notify() must run inside the transaction of the write that caused it");
        var subject = Subjects.Of(subjectType);
        var wanted = candidates.Select(c => c.UserId).Distinct().ToArray();
        if (wanted.Length == 0) return [];
        var order = await Org.LanguageOrder(db, null, ct);
        if (await Subjects.Title(db, subject, subjectId, order, ct) is null) return [];
        NotificationKinds.Mutable.TryGetValue(kind, out var preference);
        var passing = (await Readers(wanted, subject.ReadPermission, ct))
            .Where(r => preference is null || PreferenceOn(r.Prefs, preference)).ToList();
        var recipients = NotificationKinds.Delegated.Contains(kind)
            ? await Delegated(passing, subject.ReadPermission, actorId, ct)
            : passing.ToDictionary(r => r.UserId, r => (Reader: r, Absent: (Guid?)null));
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = new List<Notification>();
        foreach (var (userId, (reader, absent)) in recipients.OrderBy(r => r.Key))
        {
            var readerOrder = reader.Locale is null ? order : [reader.Locale, .. order];
            rows.Add(new Notification
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                Kind = kind,
                SubjectType = subjectType,
                SubjectId = subjectId,
                Title = await Subjects.Title(db, subject, subjectId, readerOrder, ct) ?? "",
                CreatedAt = now,
                OnBehalfOfId = absent,
            });
        }
        db.Notifications.AddRange(rows);
        await db.SaveChangesAsync(ct);
        log.LogInformation("notified {Kind} on {SubjectType} {SubjectId} to {Count} people", LogSafe.OneLine(kind), LogSafe.OneLine(subjectType), subjectId, rows.Count);
        return rows;
    }

    /// <summary>A person's switch for a kind: on unless they turned it off (MembershipNotificationPrefs).</summary>
    public static bool PreferenceOn(string prefs, string name)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrEmpty(prefs) ? "{}" : prefs);
        var parts = name.Split('_');
        var camel = parts[0] + string.Concat(parts.Skip(1).Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
        foreach (var key in new[] { name, camel })
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.False)
                return false;
        return true;
    }

    private Task<List<Reader>> Readers(Guid[] userIds, string permission, CancellationToken ct) => db.Query<Reader>(
        """
        SELECT DISTINCT m.user_id AS "UserId", m.notification_prefs::text AS "Prefs", m.delegate_id AS "DelegateId",
               m.out_of_office_until AS "OutOfOfficeUntil", l.key AS "Locale"
        FROM membership m
        JOIN app_user u ON u.id = m.user_id
        LEFT JOIN language l ON l.id = u.locale_id
        JOIN membership_role mr ON mr.membership_id = m.id
        JOIN tenant_role r ON r.id = mr.role_id AND r.active
        WHERE m.user_id = ANY(@ids) AND m.deactivated_at IS NULL AND u.status = 'active' AND @permission = ANY(r.permissions)
        """, ("ids", userIds), ("permission", permission)).OrderBy(r => r.UserId).ToListAsync(ct);

    /// <summary>The delegation hop (TEN-04): an away person with a delegate who passes the same check is replaced by them, one hop only.</summary>
    private async Task<Dictionary<Guid, (Reader Reader, Guid? Absent)>> Delegated(List<Reader> passing, string permission, Guid? actorId, CancellationToken ct)
    {
        var today = await Org.Today(db, clock, ct);
        var away = passing
            .Where(r => r.DelegateId is { } d && d != r.UserId && d != actorId && r.OutOfOfficeUntil is { } until && until >= today)
            .ToDictionary(r => r.UserId, r => r.DelegateId!.Value);
        var delegates = away.Count == 0 ? [] : (await Readers(away.Values.Distinct().ToArray(), permission, ct)).ToDictionary(r => r.UserId);
        var recipients = passing.Where(r => !away.ContainsKey(r.UserId)).ToDictionary(r => r.UserId, r => (Reader: r, Absent: (Guid?)null));
        foreach (var reader in passing)
        {
            if (away.TryGetValue(reader.UserId, out var delegateId) && delegates.TryGetValue(delegateId, out var stand))
                recipients.TryAdd(stand.UserId, (stand, reader.UserId));
            else
                recipients.TryAdd(reader.UserId, (reader, null));
        }
        return recipients;
    }
}
