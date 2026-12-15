using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Cases;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform.Jobs;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ComplianceWatch.Tests;

/// <summary>COL scenarios of backend/apps/collab/app.md, on the SEB edition, and the notices other modules hand to collaboration.</summary>
public sealed class CollabTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Stockholm"));

    private Task<List<Notification>> NotificationsOf(Guid userId) => app.Db(db => db.Notifications.Where(n => n.UserId == userId).ToListAsync(Ct));

    /// <summary>Delivers the outbox events of a topic that name the record to one handler, in a transaction, as the worker does.</summary>
    private async Task Deliver<THandler>(string topic, Guid about) where THandler : IOutboxHandler
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().OfType<THandler>().Single();
        var subjects = db.AuditEvents.Where(a => a.SubjectId == about).Select(a => a.Id);
        var events = await db.OutboxEvents.Where(o => o.Topic == topic).Select(o => new { Event = o, Named = subjects.Contains(o.AuditEventId) }).ToListAsync(Ct);
        foreach (var evt in events.Where(e => e.Named || e.Event.Payload.Contains(about.ToString(), StringComparison.Ordinal)).Select(e => e.Event))
            await db.InTransaction(() => handler.Handle(evt, Ct), Ct);
    }

    private static Task<HttpResponseMessage> Comment(Person p, Guid obligation, string body, params Guid[] mentions) =>
        p.Post("/api/v1/comments", new { subjectType = "obligation", subjectId = obligation, body, mentionUserIds = mentions });

    [Fact]
    public async Task COL_S1_a_mention_notifies_the_mentioned_person_by_the_records_title_only()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var author = await app.Person("owner");
        var colleague = await app.Person("reader");
        var secret = $"secret {Guid.NewGuid():N}";
        var created = await Comment(author, obligation, $"Please look {secret}", colleague.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var told = Assert.Single(await NotificationsOf(colleague.Id));
        Assert.Equal("mention", told.Kind);
        Assert.Equal("Know your customer", told.Title);
        Assert.Empty(await NotificationsOf(author.Id));
        var listed = await colleague.Get("/api/v1/comments?subjectType=obligation&subjectId=" + obligation);
        Assert.Contains(secret, Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("body").GetString(), StringComparison.Ordinal);
        Assert.Equal("unknown_member", await (await Comment(author, obligation, "Hello", Guid.NewGuid())).Code());
    }

    [Fact]
    public async Task COL_S5_comment_text_never_reaches_the_audit_trail_or_a_notification()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var author = await app.Person("owner");
        var colleague = await app.Person("reader");
        var secret = $"secret{Guid.NewGuid():N}";
        var id = (await (await Comment(author, obligation, $"Text {secret}", colleague.Id)).Json()).GetProperty("id").GetGuid();
        using (var edit = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/comments/{id}") { Content = JsonContent.Create(new { body = $"Edited {secret}" }) })
            Assert.Equal(HttpStatusCode.OK, (await author.Client.SendAsync(edit, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await colleague.Send(HttpMethod.Delete, $"/api/v1/comments/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await author.Send(HttpMethod.Delete, $"/api/v1/comments/{id}")).StatusCode);

        var audits = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == obligation).ToListAsync(Ct));
        Assert.Equal(["comment.added", "comment.edited", "comment.deleted"], audits.OrderBy(a => a.Created).Select(a => a.Action));
        Assert.All(audits, a => Assert.DoesNotContain(secret, a.After + a.Summary + a.SubjectTitle, StringComparison.Ordinal));
        var outbox = await app.Db(db => db.OutboxEvents.Where(o => audits.Select(a => a.Id).Contains(o.AuditEventId)).Select(o => o.Payload).ToListAsync(Ct));
        Assert.All(outbox, p => Assert.DoesNotContain(secret, p, StringComparison.Ordinal));
        Assert.All(await NotificationsOf(colleague.Id), n => Assert.DoesNotContain(secret, n.Title, StringComparison.Ordinal));
    }

    [Fact]
    public async Task COL_S6_a_person_is_added_to_a_register_entry_audited_and_told_and_gains_no_access()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var owner = await app.Person("owner");
        var added = await app.Person("reader");
        var response = await owner.Post("/api/v1/participants", new { subjectType = "obligation", subjectId = obligation, userId = added.Id });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var participant = (await response.Json()).GetProperty("id").GetGuid();
        Assert.Equal("already_participant", await (await owner.Post("/api/v1/participants", new { subjectType = "obligation", subjectId = obligation, userId = added.Id })).Code());

        var listed = await added.Get($"/api/v1/participants?subjectType=obligation&subjectId={obligation}");
        Assert.Equal(added.Id, Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("person").GetProperty("id").GetGuid());
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "participant.added" && a.SubjectType == "tenant_obligation" && a.ActorId == owner.Id, Ct));
        Assert.Contains(participant.ToString(), audit.After, StringComparison.Ordinal);
        Assert.Equal("participant_added", Assert.Single(await NotificationsOf(added.Id)).Kind);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await added.Post("/api/v1/participants", new { subjectType = "obligation", subjectId = obligation, userId = owner.Id })).StatusCode);
    }

    [Fact]
    public async Task COL_S7_a_participant_leaves_a_register_entry_on_their_own()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var owner = await app.Person("owner");
        var added = await app.Person("reader");
        var participant = (await (await owner.Post("/api/v1/participants", new { subjectType = "obligation", subjectId = obligation, userId = added.Id })).Json())
            .GetProperty("id").GetGuid();
        var left = await added.Send(HttpMethod.Delete, $"/api/v1/participants/{participant}?subjectType=obligation&subjectId={obligation}");
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        Assert.Equal(0, (await added.Get($"/api/v1/participants?subjectType=obligation&subjectId={obligation}")).GetProperty("total").GetInt32());
        Assert.Contains(participant.ToString(), (await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "participant.left" && a.ActorId == added.Id, Ct))).After,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task COL_S8_participant_routes_refuse_people_who_cannot_read_and_unknown_records()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var owner = await app.Person("owner");
        var stranger = await app.Person(await app.Role("library.read"));
        var refused = await stranger.Client.GetAsync($"/api/v1/participants?subjectType=obligation&subjectId={obligation}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("register.read", (await refused.Json()).GetProperty("requiredPermission").GetString());
        Assert.Equal("participant_cannot_read",
            await (await owner.Post("/api/v1/participants", new { subjectType = "obligation", subjectId = obligation, userId = stranger.Id })).Code());
        Assert.Equal(HttpStatusCode.NotFound,
            (await owner.Post("/api/v1/participants", new { subjectType = "obligation", subjectId = Guid.NewGuid(), userId = stranger.Id })).StatusCode);
    }

    [Fact]
    public async Task COL_S11_a_review_reminder_reaches_the_owner_once_in_product_and_by_mail()
    {
        var owner = await app.Person("owner");
        var obligation = await app.Obligation("Banks verify customers");
        var entry = await app.Entry(obligation, owner.Id, Today.AddDays(7));
        async Task Run()
        {
            using var scope = app.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ReminderJob>().SendReminders(Ct);
        }
        await Run();
        await Run();
        var told = Assert.Single(await NotificationsOf(owner.Id));
        Assert.Equal(("review_due", entry), (told.Kind, told.SubjectId));
        Assert.NotNull(told.EmailedAt);
        var email = await app.Db(db => db.AppUsers.Where(u => u.Id == owner.Id).Select(u => u.Email).SingleAsync(Ct));
        var mailer = (MockMailer)app.Services.GetRequiredService<IMailer>();
        Assert.Single(mailer.Sent.ToList(), m => m.To == email);
    }

    private sealed class TimesOut : IMailer
    {
        public Task<string> Send(MailMessage message, CancellationToken ct) => throw new TaskCanceledException("The relay did not answer.");
    }

    /// <summary>Quality finding 3: a timeout is a failed mail, recorded once, and not a reason to stop the job that sends the next one.</summary>
    [Fact]
    public async Task A_mail_relay_that_times_out_leaves_a_failed_mail_and_no_exception()
    {
        var owner = await app.Person("owner");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var desk = ActivatorUtilities.CreateInstance<MailDesk>(scope.ServiceProvider, new TimesOut());

        await db.InTransaction(() => desk.SendCollab(owner.Id, CollabMail.WeeklyDigest, new MailContext(Date: Today, Count: 1), null, null, Today,
            scope.ServiceProvider.GetRequiredService<ComplianceWatch.Platform.Settings>(), scope.ServiceProvider.GetRequiredService<CollabSettings>(), Ct), Ct);

        var row = await app.Db(d => d.EmailMessages.SingleAsync(m => m.UserId == owner.Id && m.Template == CollabMail.WeeklyDigest, Ct));
        Assert.Equal(("failed", nameof(TaskCanceledException)), (row.Status, row.Error));
        Assert.True(await app.Db(d => d.AuditEvents.AnyAsync(a => a.Action == "mail.failed" && a.SubjectId == row.Id, Ct)));
    }

    [Fact]
    public async Task COL_S12_my_comments_and_mentions_are_found_and_limited_to_what_I_can_read()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var author = await app.Person("owner");
        var colleague = await app.Person("reader");
        await Comment(author, obligation, "Have a look", colleague.Id);
        var written = await author.Get("/api/v1/me/comments?about=written");
        Assert.Equal(obligation, Assert.Single(written.GetProperty("items").EnumerateArray()).GetProperty("subjectId").GetGuid());
        Assert.Equal(1, (await colleague.Get("/api/v1/me/comments?about=mentioned")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await author.Client.GetAsync("/api/v1/me/comments?about=all", Ct)).StatusCode);
    }

    [Fact]
    public async Task COL_S13_a_person_mutes_mentions_but_nobody_mutes_an_escalation()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var author = await app.Person("owner");
        var muted = await app.Person("reader");
        await app.Sql("UPDATE membership SET notification_prefs = '{\"mentions\": false, \"escalation\": false}' WHERE user_id = $1", null, muted.Id);
        await Comment(author, obligation, "Have a look", muted.Id);
        Assert.Empty(await NotificationsOf(muted.Id));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var notifier = scope.ServiceProvider.GetRequiredService<Notifier>();
        await db.InTransaction(() => notifier.Notify(NotificationKinds.Escalation, "obligation", obligation, [(muted.Id, "escalation_role")], null, Ct), Ct);
        Assert.Equal("escalation", Assert.Single(await NotificationsOf(muted.Id)).Kind);
    }

    [Fact]
    public async Task Notifications_are_listed_counted_on_me_and_marked_read()
    {
        var obligation = await app.Obligation("Banks verify customers");
        var author = await app.Person("owner");
        var reader = await app.Person("reader");
        await Comment(author, obligation, "One", reader.Id);
        await Comment(author, obligation, "Two", reader.Id);
        var page = await reader.Get("/api/v1/notifications?unread=true");
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(2, (await reader.Get("/api/v1/me")).GetProperty("counts").GetProperty("unreadNotifications").GetInt32());
        var first = page.GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await author.Post($"/api/v1/notifications/{first}/read")).StatusCode);
        Assert.True((await reader.Post($"/api/v1/notifications/{first}/read")).IsSuccessStatusCode);
        Assert.Equal(1, (await reader.Get("/api/v1/notifications?unread=true")).GetProperty("total").GetInt32());
        Assert.True((await reader.Post("/api/v1/notifications/read-all")).IsSuccessStatusCode);
        Assert.Equal(0, (await reader.Get("/api/v1/me")).GetProperty("counts").GetProperty("unreadNotifications").GetInt32());
    }

    [Fact]
    public async Task A_feedback_decision_tells_its_sender_and_never_the_person_who_decided()
    {
        var sender = await app.Person("reader");
        var admin = await app.Person("admin");
        var sent = await sender.Client.PostAsJsonAsync("/api/v1/feedback", new { categoryKey = "idea", title = "Dates as weeks", description = "Please." }, Ct);
        var id = (await sent.Json()).GetProperty("id").GetGuid();
        using var plan = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{id}") { Content = JsonContent.Create(new { statusKey = "planned", response = "Soon." }) };
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.SendAsync(plan.WithIfMatch(1), Ct)).StatusCode);

        await Deliver<FeedbackTriaged>("feedback.triaged", id);
        var notice = Assert.Single(await NotificationsOf(sender.Id));
        Assert.Equal(("feedback_triaged", "feedback", id), (notice.Kind, notice.SubjectType, notice.SubjectId));
        Assert.DoesNotContain("weeks", notice.Title, StringComparison.Ordinal);
        Assert.Empty(await NotificationsOf(admin.Id));
    }

    [Fact]
    public async Task A_case_assignment_carried_in_the_outbox_notifies_the_new_owner()
    {
        var officer = await app.Person("compliance_officer");
        var owner = await app.Person("owner");
        var change = Guid.CreateVersion7();
        await app.Sql("""
            INSERT INTO regulatory_change (id, stable_key, title, change_type_suggested, authority_label, published_precision, summary, so_what_draft,
                key_date_precision, key_date_label, recurrence_rule, source_label, source_url, status, origin, model, first_seen_at, change_type_id)
            VALUES ($1, $2, 'FI amends the reporting rules', true, 'FI', 'day', '', '', 'day', '', '', 'FI', 'https://www.fi.se/', 'published', 'manual', '', now(),
                (SELECT id FROM change_type WHERE key = 'adopted'))
            """, "watch", change, Taxonomy.Unique("chg"));
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var auditor = scope.ServiceProvider.GetRequiredService<Auditor>();
            await db.InTransaction(() => auditor.Record(new AuditEntry("change.registered", "regulatory_change", change, "FI amends the reporting rules",
                "A change was registered.", Actor: Actor.System("watch")), Ct), Ct);
        }
        await Deliver<CaseCreation>("change.registered", change);
        var version = await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.Version).SingleAsync(Ct));
        using var triage = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/changes/{change}/triage")
        { Content = JsonContent.Create(new { urgency = "within_3_months", ownerId = owner.Id }) };
        Assert.Equal(HttpStatusCode.OK, (await officer.Client.SendAsync(triage.WithIfMatch(version), Ct)).StatusCode);

        await Deliver<CaseNotices>("case.moved", change);
        var notice = Assert.Single(await NotificationsOf(owner.Id));
        Assert.Equal(("assigned", "change_case"), (notice.Kind, notice.SubjectType));
        Assert.Equal("FI amends the reporting rules", notice.Title);
        Assert.Empty(await NotificationsOf(officer.Id));
    }
}
