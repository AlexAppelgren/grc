using System.Globalization;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Collab;

/// <summary>
/// Everything a collab mail may say about its record, and nothing else (collab/mail.py
/// MailContext): a title, a date, a count, a name or a link. A comment, note or assessment
/// has nowhere to go. Titles and names fold to one line; a link must be a page of the product.
/// </summary>
public sealed record MailContext(string? Title = null, DateOnly? Date = null, int? Count = null, string? Name = null, string? Link = null);

/// <summary>The collab mails in the recipient's language: English and Swedish, any other language falls back to English.</summary>
public static class CollabMail
{
    public const string WeeklyDigest = "weekly_digest";
    public static readonly string[] Templates = ["due_soon", "overdue", "review_due", "escalation", WeeklyDigest];

    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Catalogs = new Dictionary<string, IReadOnlyDictionary<string, string>>
    {
        ["en"] = new Dictionary<string, string>
        {
            ["header"] = "Hello {recipient},",
            ["footer"] = "Sent by {product}. Replies to this address are not read.",
            ["due_soon.subject"] = "Due {date}: {title}",
            ["due_soon.body"] = "{title} is due on {date}.\nOpen it: {link}",
            ["overdue.subject"] = "Overdue since {date}: {title}",
            ["overdue.body"] = "{title} was due on {date} and is not done yet.\nOpen it: {link}",
            ["review_due.subject"] = "Review due {date}: {title}",
            ["review_due.body"] = "The next review of {title} is due on {date}.\nOpen it: {link}",
            ["escalation.subject"] = "Escalated to you: {title}",
            ["escalation.body"] = "{title}, owned by {name}, was due on {date} and is still not done.\nDays overdue: {count}\nOpen it: {link}",
            ["weekly_digest.subject"] = "Your open items, week of {date}: {count}",
            ["weekly_digest.body"] = "Your open items as of {date}: {count}\nSee them all: {link}",
            ["weekly_digest.overdue"] = "Overdue: {count}",
            ["weekly_digest.due_soon"] = "Due soon: {count}",
            ["weekly_digest.aware"] = "Changes on your items: {count}",
            ["weekly_digest.open"] = "Everything you're responsible for: {count}",
            ["weekly_digest.item"] = "- {title}\n  {link}",
            ["weekly_digest.more"] = "...and {count} more.",
        },
        ["sv"] = new Dictionary<string, string>
        {
            ["header"] = "Hej {recipient},",
            ["footer"] = "Skickat av {product}. Svar till den här adressen läses inte.",
            ["due_soon.subject"] = "Förfaller {date}: {title}",
            ["due_soon.body"] = "{title} ska vara klar den {date}.\nÖppna: {link}",
            ["overdue.subject"] = "Försenad sedan {date}: {title}",
            ["overdue.body"] = "{title} skulle ha varit klar den {date} och är inte klar än.\nÖppna: {link}",
            ["review_due.subject"] = "Granskning senast {date}: {title}",
            ["review_due.body"] = "Nästa granskning av {title} ska göras senast {date}.\nÖppna: {link}",
            ["escalation.subject"] = "Eskalerad till dig: {title}",
            ["escalation.body"] = "{title}, som ägs av {name}, skulle ha varit klar den {date} och är fortfarande inte klar.\nDagar försenad: {count}\nÖppna: {link}",
            ["weekly_digest.subject"] = "Dina öppna uppgifter, veckan från {date}: {count}",
            ["weekly_digest.body"] = "Dina öppna uppgifter per den {date}: {count}\nSe alla: {link}",
            ["weekly_digest.overdue"] = "Försenade: {count}",
            ["weekly_digest.due_soon"] = "Snart dags: {count}",
            ["weekly_digest.aware"] = "Ändringar på dina uppgifter: {count}",
            ["weekly_digest.open"] = "Allt du ansvarar för: {count}",
            ["weekly_digest.item"] = "- {title}\n  {link}",
            ["weekly_digest.more"] = "...och {count} till.",
        },
    };

    private static string Fold(string? text) => text is null ? "" : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Fill(string text, MailContext c, string recipient, string product) => text
        .Replace("{title}", Fold(c.Title), StringComparison.Ordinal)
        .Replace("{date}", c.Date is { } d ? Org.IsoDate(d) : "", StringComparison.Ordinal)
        .Replace("{count}", c.Count?.ToString(CultureInfo.InvariantCulture) ?? "", StringComparison.Ordinal)
        .Replace("{name}", Fold(c.Name), StringComparison.Ordinal)
        .Replace("{link}", c.Link ?? "", StringComparison.Ordinal)
        .Replace("{recipient}", recipient, StringComparison.Ordinal)
        .Replace("{product}", product, StringComparison.Ordinal);

    /// <summary>One recipient's copy in their language: header, body, the digest's sections and the footer, as plain text.</summary>
    public static (string Subject, string Text) Compose(string? language, string recipient, string product, string appBaseUrl, string template,
        MailContext context, IReadOnlyList<IReadOnlyList<(string Key, MailContext Values)>>? sections = null)
    {
        if (!Templates.Contains(template)) throw new ArgumentException($"unknown collab mail template {template}", nameof(template));
        if (context.Link is not null && !context.Link.StartsWith(appBaseUrl.TrimEnd('/') + "/", StringComparison.Ordinal))
            throw new ArgumentException("A mail's link must be a page of the product", nameof(context));
        var catalog = Catalogs.GetValueOrDefault(language ?? "en") ?? Catalogs["en"];
        string Render(string key, MailContext values) => Fill(catalog.GetValueOrDefault(key) ?? Catalogs["en"][key], values, recipient, product);
        var parts = new List<string> { Render("header", context), Render($"{template}.body", context) };
        foreach (var section in sections ?? [])
        {
            if (section.Any(s => !s.Key.StartsWith(template + ".", StringComparison.Ordinal)))
                throw new ArgumentException("A section uses another mail's strings", nameof(sections));
            parts.Add(string.Join("\n", section.Select(s => Render(s.Key, s.Values))));
        }
        parts.Add(Render("footer", context));
        return (Render($"{template}.subject", context), string.Join("\n\n", parts));
    }
}

/// <summary>
/// The one door a mail leaves through (collab/tasks.py deliver_mail, home deliver_briefing):
/// one email_message row per person, template, record and day, sent once; a refused send
/// keeps its row as failed with the error's type only, and is retried on that row. Each
/// outcome is audited as mail.{status} with ids only. Nothing logs an address, subject or body.
/// </summary>
public sealed class MailDesk(AppDb db, IMailer mailer, Auditor auditor, TimeProvider clock, ILogger<MailDesk> log)
{
    public static readonly string[] Unsent = ["queued", "failed"];

    /// <summary>The queued or existing row for the key; null when that mail already went.</summary>
    public async Task<EmailMessage?> Claim(Guid userId, string toEmail, string template, string subject, string? subjectType, Guid? subjectId,
        DateOnly sentOn, CancellationToken ct)
    {
        var row = await db.EmailMessages.FromSql(
                $"SELECT * FROM email_message WHERE user_id = {userId} AND template = {template} AND subject_type IS NOT DISTINCT FROM {subjectType} AND subject_id IS NOT DISTINCT FROM {subjectId} AND sent_on = {sentOn} FOR UPDATE")
            .AsTracking().OrderBy(m => m.Id).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            row = new EmailMessage
            {
                Id = Guid.CreateVersion7(), UserId = userId, ToEmail = toEmail, Template = template, Subject = subject, SubjectType = subjectType,
                SubjectId = subjectId, Status = "queued", ProviderMessageId = "", QueuedAt = clock.GetUtcNow().UtcDateTime, SentOn = sentOn, Error = "",
            };
            db.EmailMessages.Add(row);
            await db.SaveChangesAsync(ct);
        }
        return Unsent.Contains(row.Status) ? row : null;
    }

    /// <summary>Sends a claimed row's mail and records the outcome; <paramref name="after"/> replaces the audit values where a template keys its row otherwise.</summary>
    public async Task Send(EmailMessage row, string toEmail, string subject, string text, string auditActor, CancellationToken ct, Func<EmailMessage, object>? after = null)
    {
        row.ToEmail = toEmail;
        row.Subject = subject;
        try
        {
            row.ProviderMessageId = await mailer.Send(new MailMessage(toEmail, subject, text), ct);
            row.Status = "sent";
            row.Error = "";
            row.SentAt = clock.GetUtcNow().UtcDateTime;
        }
        // A relay that timed out is a failed mail like any other. Only the host stopping ends the send without an outcome.
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // The error's kind only: a relay's message can echo the address.
            row.Status = "failed";
            row.Error = e.GetType().Name;
            log.LogWarning("mail {MailId} ({Template}) failed: {Error}", row.Id, row.Template, row.Error);
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry($"mail.{row.Status}", "email_message", row.Id, row.Template,
            $"A {row.Template} mail to a member was {row.Status}.",
            After: after?.Invoke(row) ?? new { template = row.Template, status = row.Status, userId = row.UserId, sentOn = Org.IsoDate(row.SentOn) },
            Actor: Actor.System(auditActor)), ct);
    }

    /// <summary>One mail per notification in the recipient's language, titled by the notification, then the rows stamped as mailed.</summary>
    public async Task MailNotified(IReadOnlyList<Notification> rows, string template, MailContext context, DateOnly sentOn, Settings settings, CollabSettings collab, CancellationToken ct)
    {
        if (rows.Count == 0) return;
        foreach (var row in rows)
            await SendCollab(row.UserId, template, context with { Title = context.Title ?? row.Title }, row.SubjectType, row.SubjectId, sentOn, settings, collab, ct);
        var ids = rows.Select(r => r.Id).ToList();
        var now = clock.GetUtcNow().UtcDateTime;
        await db.Notifications.Where(n => ids.Contains(n.Id)).ExecuteUpdateAsync(u => u.SetProperty(n => n.EmailedAt, now), ct);
    }

    /// <summary>Composes and sends one collab mail to an active member once for its template, record and day.</summary>
    public async Task SendCollab(Guid userId, string template, MailContext context, string? subjectType, Guid? subjectId, DateOnly sentOn,
        Settings settings, CollabSettings collab, CancellationToken ct,
        IReadOnlyList<IReadOnlyList<(string, MailContext)>>? sections = null)
    {
        var person = await db.Memberships.Where(m => m.UserId == userId && m.DeactivatedAt == null && m.User.Status == "active")
            .Select(m => new { m.User.Email, m.User.Name, Locale = m.User.Locale == null ? null : m.User.Locale.Key }).FirstOrDefaultAsync(ct);
        if (person is null) return;
        var (subject, text) = CollabMail.Compose(person.Locale, person.Name, collab.ProductName, settings.AppBaseUrl, template, context, sections);
        var row = await Claim(userId, person.Email, template, subject, subjectType, subjectId, sentOn, ct);
        if (row is not null) await Send(row, person.Email, subject, text, "collab mail", ct);
    }
}
