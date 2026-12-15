using ComplianceWatch.Platform.Db;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Home;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Collab;

/// <summary>
/// Next-review reminders on the organisation's own clock (collab/reminders.py, COL-02, COL-S11):
/// the job wakes every quarter hour and works only in the local REMINDER_SEND_HOUR; each entry
/// is reminded once a day (the day's mail row or notification is the key). Case and action
/// reminders and the escalation are written by the Cases module and reach people through
/// <see cref="CaseNotices"/>.
/// </summary>
public sealed class ReminderJob(AppDb db, Notifier notifier, MailDesk desk, Settings settings, CollabSettings collab, TimeProvider clock)
    : IScheduledJob
{
    public string Name => "collab.reminders";
    public TimeSpan Every => TimeSpan.FromMinutes(15);

    private sealed record ReviewRow(Guid EntryId, Guid ObligationId, DateOnly Day, Guid? OwnerId, Guid? TeamId);

    public async Task Run(CancellationToken ct)
    {
        var zone = await Org.Zone(db, ct);
        if (TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).Hour != collab.ReminderSendHour) return;
        await SendReminders(ct);
    }

    /// <summary>
    /// Each entry's notifications, mails and sent marks commit together and apart from the
    /// next entry's, so a failure further on never reminds an entry twice. The entry is checked
    /// again under the lock, so two overlapping runs remind it once.
    /// </summary>
    public async Task<List<Notification>> SendReminders(CancellationToken ct)
    {
        var org = await db.Organisations.SingleAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(org.Timezone);
        var today = Org.Today(zone, clock);
        var days = org.ReviewReminderDaysBefore.Select(lead => today.AddDays(lead)).ToArray();
        var rows = await db.Query<ReviewRow>(
            """
            SELECT e.id AS "EntryId", e.obligation_id AS "ObligationId", e.next_review_date AS "Day", e.first_line_owner_id AS "OwnerId", e.owner_team_id AS "TeamId"
            FROM tenant_obligation e WHERE e.next_review_date = ANY(@days)
            UNION ALL
            SELECT s.tenant_obligation_id, e.obligation_id, s.next_review_date, s.owner_id, s.owner_team_id
            FROM tenant_obligation_scope s JOIN tenant_obligation e ON e.id = s.tenant_obligation_id WHERE s.next_review_date = ANY(@days)
            """, ("days", days)).ToListAsync(ct);
        var from = Org.At(today, 0, zone);
        var teamIds = rows.Where(r => r.TeamId is not null).Select(r => r.TeamId!.Value).Distinct().ToList();
        var members = (await db.TeamMembers.Where(m => teamIds.Contains(m.TeamId)).Select(m => new { m.TeamId, m.UserId }).ToListAsync(ct))
            .ToLookup(m => m.TeamId, m => m.UserId);
        var sent = new List<Notification>();
        foreach (var entry in rows.GroupBy(r => r.EntryId).OrderBy(g => g.Key))
        {
            sent.AddRange(await db.InTransaction(async () =>
            {
                await db.Execute("SELECT pg_advisory_xact_lock(hashtext('collab-reminders'))", ct);
                if (await db.EmailMessages.AnyAsync(m => m.SentOn == today && m.Template == "review_due" && m.SubjectId == entry.Key, ct)
                    || await db.Notifications.AnyAsync(n => n.Kind == "review_due" && n.SubjectId == entry.Key && n.CreatedAt >= from, ct))
                    return [];
                var candidates = entry.Where(r => r.OwnerId is not null).Select(r => (r.OwnerId!.Value, "owner"))
                    .Concat(entry.Where(r => r.TeamId is not null).SelectMany(r => members[r.TeamId!.Value].Select(u => (u, "team"))));
                var notified = await notifier.Notify("review_due", "tenant_obligation", entry.Key, candidates, null, ct);
                var context = new MailContext(Date: entry.Min(r => r.Day), Link: $"{settings.AppBaseUrl.TrimEnd('/')}/inventory/obligations/{entry.First().ObligationId}");
                await desk.MailNotified(notified, "review_due", context, today, settings, collab, ct);
                return notified;
            }, ct));
        }
        return sent;
    }
}

/// <summary>
/// The weekly digest (collab/digest.py): one mail per member per week listing their open
/// items exactly as My work counts them, at most DIGEST_MAX_ITEMS rows, in their language, on
/// the organisation's digest_weekday at DIGEST_SEND_HOUR local. Nothing open, no mail.
/// </summary>
public sealed class DigestJob(AppDb db, MyWorkLogic work, MailDesk desk, Settings settings, CollabSettings collab, TimeProvider clock) : IScheduledJob
{
    public string Name => "collab.digest";
    public TimeSpan Every => TimeSpan.FromMinutes(15);

    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    public async Task Run(CancellationToken ct)
    {
        var org = await db.Organisations.SingleAsync(ct);
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(org.Timezone));
        if (local.Hour != collab.DigestSendHour || Weekdays[((int)local.DayOfWeek + 6) % 7] != org.DigestWeekday) return;
        await SendAll(ct);
    }

    public static DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private string Url(string path) => $"{settings.AppBaseUrl.TrimEnd('/')}/{path}";

    /// <summary>Each member's mail and its sent mark commit together and apart from the next member's, so a failure further on never sends a digest twice.</summary>
    public async Task SendAll(CancellationToken ct)
    {
        var today = await Org.Today(db, clock, ct);
        var members = await db.Memberships.Where(m => m.DeactivatedAt == null && m.User.Status == "active").OrderBy(m => m.UserId)
            .Select(m => new { m.UserId, m.NotificationPrefs }).ToListAsync(ct);
        foreach (var m in members)
        {
            if (!Notifier.PreferenceOn(m.NotificationPrefs, "weekly_digest")) continue;
            var page = await work.Read(await WorkReader.Of(db, m.UserId, ct), "mine", null, null, (collab.DigestMaxItems, 0), ct);
            if (page.Total == 0) continue;
            var sections = new List<IReadOnlyList<(string, MailContext)>>();
            foreach (var (bucket, count) in new[] { ("overdue", page.Counts.Overdue), ("due_soon", page.Counts.DueSoon), ("aware", page.Counts.Aware), ("open", page.Counts.Open) })
            {
                if (count == 0) continue;
                sections.Add([($"weekly_digest.{bucket}", new MailContext(Count: count)),
                    .. page.Items.Where(i => i.Bucket == bucket).Select(i => ("weekly_digest.item", new MailContext(i.Subject.Title, Link: Link(i))))]);
            }
            if (page.Total > page.Items.Count) sections.Add([("weekly_digest.more", new MailContext(Count: page.Total - page.Items.Count))]);
            await db.InTransaction(() => desk.SendCollab(m.UserId, CollabMail.WeeklyDigest, new MailContext(Date: today, Count: page.Total, Link: Url("work")), null, null,
                WeekOf(today), settings, collab, ct, sections), ct);
        }
    }

    private string Link(HomeWorkItem item) =>
        item.Subject.ObligationId is { } o ? Url($"inventory/obligations/{o}") : item.Subject.ChangeId is { } c ? Url($"watch/{c}") : Url("work");
}
