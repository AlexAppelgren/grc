using System.Globalization;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Watch;

/// <summary>
/// The weekly briefing (HOM-02, AUD-01). Hourly; once the organisation's own clock has passed
/// BRIEFING_SEND_WEEKDAY and BRIEFING_SEND_HOUR it snapshots the week that just ended, once
/// (unique week_start): the briefing row, its ranked items, each case's first-week stamp, one
/// queued email_message per watch.read holder and the audit row, in one transaction. It keeps
/// trying until the week is over, so a missed run still gets the week out (H21). A quiet week
/// writes nothing. Each copy is then sent and marked in its own transaction; a refusing relay
/// fails only that row and a sent row is never sent again. Nothing logs an address, subject or
/// body; audit rows carry the week, counts, status and the person's id.
/// </summary>
public sealed class BriefingJob(AppDb db, Auditor auditor, ReadingLogic reading, WatchSettings settings, Platform.Settings platform,
    TimeProvider clock, IMailer mailer, ILogger<BriefingJob> log) : IScheduledJob
{
    private const string Template = "weekly_briefing";
    private const string SubjectType = "briefing";
    private static readonly Actor System = Actor.System("weekly briefing");

    public string Name => "weekly-briefing";
    public TimeSpan Every => TimeSpan.FromHours(1);

    public async Task Run(CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), await ReadingLogic.Zone(db, ct));
        if ((((int)local.DayOfWeek + 6) % 7, local.Hour).CompareTo((settings.BriefingSendWeekday, settings.BriefingSendHour)) < 0) return;
        var weekStart = HomeLogic.WeekStartOf(DateOnly.FromDateTime(local.DateTime)).AddDays(-7);
        var briefingId = await db.InTransaction(async () =>
            await db.Briefings.Where(b => b.WeekStart == weekStart).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct) ?? await Snapshot(weekStart, ct), ct);
        if (briefingId is not { } id) return;
        var eligible = await Eligible(ct);
        var unsent = await db.EmailMessages
            .Where(m => m.Template == Template && m.SubjectType == SubjectType && m.SubjectId == id && (m.Status == "queued" || m.Status == "failed")
                && m.UserId != null && eligible.Contains(m.UserId.Value))
            .Select(m => m.Id).ToListAsync(ct);
        foreach (var messageId in unsent) await db.InTransaction(() => Deliver(messageId, ct), ct);
    }

    /// <summary>Store the week, queue one mail per recipient and audit it; null for a quiet week.</summary>
    private async Task<Guid?> Snapshot(DateOnly weekStart, CancellationToken ct)
    {
        var cases = await HomeLogic.WeekCases(db, reading, weekStart, settings.BriefingMaxItems, ct);
        if (cases.Count == 0) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var briefing = new Briefing { Id = Guid.CreateVersion7(), WeekStart = weekStart, GeneratedAt = now };
        db.Briefings.Add(briefing);
        for (var rank = 0; rank < cases.Count; rank++)
            db.BriefingItems.Add(new BriefingItem { Id = Guid.CreateVersion7(), BriefingId = briefing.Id, CaseId = cases[rank].CaseId, Rank = rank + 1 });
        await db.SaveChangesAsync(ct);
        var caseIds = cases.Select(c => c.CaseId).ToList();
        await db.ChangeCases.Where(c => caseIds.Contains(c.Id) && c.BriefingWeek == null).ExecuteUpdateAsync(u => u.SetProperty(c => c.BriefingWeek, weekStart), ct);
        var eligible = await Eligible(ct);
        var today = await HomeLogic.Today(db, clock, ct);
        foreach (var user in await db.AppUsers.Where(u => eligible.Contains(u.Id)).ToListAsync(ct))
        {
            var mail = await Compose(briefing, user, ct);
            db.EmailMessages.Add(new EmailMessage
            {
                Id = Guid.CreateVersion7(), UserId = user.Id, ToEmail = mail.To, Template = Template, Subject = mail.Subject, SubjectType = SubjectType,
                SubjectId = briefing.Id, Status = "queued", ProviderMessageId = "", QueuedAt = now, SentOn = today, Error = "",
            });
        }
        var week = weekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await auditor.Record(new AuditEntry("briefing.sent", SubjectType, briefing.Id, week,
            $"The weekly briefing for the week of {week} was stored and its mail queued.",
            After: new { weekStart, items = cases.Count, recipients = eligible.Count }, Actor: System), ct);
        return briefing.Id;
    }

    /// <summary>Send one person's copy once and record whether it went. The row is locked, so a second worker finds it sent; a person who left, lost watch.read or switched the briefing off is sent nothing.</summary>
    private async Task Deliver(Guid messageId, CancellationToken ct)
    {
        var row = await db.EmailMessages.FromSql($"SELECT * FROM email_message WHERE id = {messageId} AND template = {Template} FOR UPDATE")
            .AsTracking().SingleOrDefaultAsync(ct);
        if (row is null || row.Status is not ("queued" or "failed") || row.UserId is not { } userId || row.SubjectId is not { } briefingId) return;
        if (!(await Eligible(ct)).Contains(userId)) return;
        var user = await db.AppUsers.SingleAsync(u => u.Id == userId, ct);
        var briefing = await db.Briefings.AsTracking().SingleAsync(b => b.Id == briefingId, ct);
        var mail = await Compose(briefing, user, ct);
        row.ToEmail = mail.To;
        row.Subject = mail.Subject;
        try
        {
            row.ProviderMessageId = await mailer.Send(mail, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            row.Status = "sent";
            row.Error = "";
            row.SentAt = now;
            briefing.EmailSentAt ??= now;
        }
        // A relay that timed out is a failed mail like any other. Only the host stopping ends the send without an outcome.
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            row.Status = "failed";
            row.Error = e.GetType().Name;
            log.LogWarning("Briefing mail {Id} failed: {Error}", row.Id, row.Error);
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry($"mail.{row.Status}", "email_message", row.Id, Template, $"A {Template} mail to a member was {row.Status}.",
            After: new { template = Template, status = row.Status, userId = userId.ToString(), weekStart = briefing.WeekStart }, Actor: System), ct);
    }

    /// <summary>Who the briefing goes to: active members of active accounts whose roles carry watch.read, by permission and never role name, unless they switched weeklyBriefing off (COL-02).</summary>
    private Task<List<Guid>> Eligible(CancellationToken ct) => db.Database.SqlQuery<Guid>($$"""
        SELECT m.user_id AS "Value" FROM membership m JOIN app_user u ON u.id = m.user_id
        WHERE m.deactivated_at IS NULL AND u.deactivated_at IS NULL AND u.status = 'active'
          AND EXISTS (SELECT 1 FROM membership_role mr JOIN tenant_role r ON r.id = mr.role_id
                      WHERE mr.membership_id = m.id AND r.active AND {{Permissions.WatchRead}} = ANY(r.permissions))
          AND NOT m.notification_prefs @> '{"weeklyBriefing": false}'::jsonb
        """).ToListAsync(ct);

    private static readonly Dictionary<string, Dictionary<string, string>> Texts = new()
    {
        ["en"] = new()
        {
            ["subject"] = "This week in regulation: {0} to {1}", ["opening"] = "Here is what reached {2} between {0} and {1}.",
            ["lead"] = "Leading this week", ["so_what"] = "What it means for us", ["also"] = "Also this week",
            ["quiet"] = "Nothing new matched your regulatory scope this week.", ["closing"] = "Read the full briefing",
        },
        ["sv"] = new()
        {
            ["subject"] = "Veckans regelnyheter: {0} till {1}", ["opening"] = "Det här nådde {2} mellan {0} och {1}.",
            ["lead"] = "Veckans viktigaste", ["so_what"] = "Vad det betyder för oss", ["also"] = "Också den här veckan",
            ["quiet"] = "Inget nytt matchade er regulatoriska omfattning den här veckan.", ["closing"] = "Läs hela sammanfattningen",
        },
    };

    /// <summary>
    /// One recipient's copy in their language (I18N-02), English for any other. Library facts
    /// and a confirmed judgement only: the lead's So what travels only once a person confirmed
    /// it, because a mail carries no AI label (WAT-05). The link points at the snapshot.
    /// </summary>
    private async Task<MailMessage> Compose(Briefing briefing, AppUser user, CancellationToken ct)
    {
        var locale = user.LocaleId is { } l ? await db.Languages.Where(x => x.Id == l).Select(x => x.Key).SingleAsync(ct) : null;
        var texts = Texts[locale is not null && Texts.ContainsKey(locale) ? locale : "en"];
        var org = await db.Organisations.Select(o => o.Name).SingleAsync(ct);
        var cases = await db.BriefingItems.Where(i => i.BriefingId == briefing.Id).OrderBy(i => i.Rank)
            .Select(i => new { i.Case.Change.Title, i.Case.SoWhatText, i.Case.SoWhatConfirmed }).ToListAsync(ct);
        string Format(string key) => string.Format(CultureInfo.InvariantCulture, texts[key],
            briefing.WeekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), briefing.WeekStart.AddDays(6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), org);
        var lines = new List<string> { Format("opening"), "" };
        if (cases.Count > 0)
        {
            lines.Add($"{texts["lead"]}: {cases[0].Title}");
            if (cases[0].SoWhatConfirmed && cases[0].SoWhatText.Length > 0) lines.Add($"{texts["so_what"]}: {cases[0].SoWhatText}");
            if (cases.Count > 1) lines.AddRange(["", $"{texts["also"]}:", .. cases.Skip(1).Select(c => $"- {c.Title}")]);
        }
        else lines.Add(texts["quiet"]);
        lines.AddRange(["", $"{texts["closing"]}: {platform.AppBaseUrl.TrimEnd('/')}/briefing/{briefing.WeekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"]);
        return new MailMessage(user.Email, Format("subject"), string.Join("\n", lines));
    }
}
