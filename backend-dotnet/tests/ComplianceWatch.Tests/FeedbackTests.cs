using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Tests;

/// <summary>FBK-S1 to FBK-S5 (docs/seb/SPEC.md section 9).</summary>
public sealed class FeedbackTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> Send(Person p, string category = "bug", string title = "The roadmap shows no dates", string? page = "/roadmap?q=secret#x") =>
        p.Client.PostAsJsonAsync("/api/v1/feedback", new { categoryKey = category, title, description = "Nothing under Q3.", pagePath = page, appVersion = "1.2.3" }, Ct);

    [Fact]
    public async Task FBK_S1_anyone_sends_feedback_and_the_audit_row_holds_no_text_they_wrote()
    {
        var reader = await app.Person("reader");
        var response = await Send(reader);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("bug", body.GetProperty("categoryKey").GetString());
        Assert.Equal("new", body.GetProperty("statusKey").GetString());
        Assert.Equal("open", body.GetProperty("statusKind").GetString());
        Assert.Equal("/roadmap", body.GetProperty("pagePath").GetString());
        var id = body.GetProperty("id").GetGuid();
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.SubjectId == id, Ct));
        Assert.Equal("feedback.created", audit.Action);
        Assert.Equal(reader.Id, audit.ActorId);
        Assert.DoesNotContain("roadmap", audit.After + audit.Summary + audit.SubjectTitle, StringComparison.OrdinalIgnoreCase);
        Assert.True(await app.Db(db => db.OutboxEvents.AnyAsync(o => o.AuditEventId == audit.Id, Ct)));
    }

    [Fact]
    public async Task A_field_the_contract_does_not_name_is_refused()
    {
        var reader = await app.Person("reader");
        var response = await reader.Client.PostAsJsonAsync("/api/v1/feedback", new { categoryKey = "bug", title = "t", description = "d", statusKey = "done" }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task FBK_S2_the_sender_sees_their_own_and_nobody_elses()
    {
        var alice = await app.Person("reader");
        var bob = await app.Person("reader");
        var id = (await (await Send(alice)).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var mine = await alice.Client.GetFromJsonAsync<JsonElement>("/api/v1/feedback/mine", Ct);
        Assert.Contains(mine.GetProperty("items").EnumerateArray(), f => f.GetProperty("id").GetGuid() == id);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.Client.GetAsync($"/api/v1/feedback/{id}", Ct)).StatusCode);
        var list = await bob.Client.GetAsync("/api/v1/feedback", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal("feedback.manage", (await list.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task FBK_S3_the_product_team_answers_and_a_stale_version_is_refused()
    {
        var sender = await app.Person("owner");
        var admin = await app.Person("admin");
        var id = (await (await Send(sender, "idea", "Show dates as weeks")).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        using var close = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{id}") { Content = JsonContent.Create(new { statusKey = "declined" }) };
        var noReason = await admin.Client.SendAsync(close.WithIfMatch(1), Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noReason.StatusCode);

        using var plan = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{id}") { Content = JsonContent.Create(new { statusKey = "planned", response = "In the next release." }) };
        var planned = await admin.Client.SendAsync(plan.WithIfMatch(1), Ct);
        Assert.Equal(HttpStatusCode.OK, planned.StatusCode);
        var body = await planned.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("planned", body.GetProperty("statusKey").GetString());
        Assert.Equal(2, body.GetProperty("version").GetInt32());

        using var stale = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{id}") { Content = JsonContent.Create(new { statusKey = "done", response = "Shipped." }) };
        var conflict = await admin.Client.SendAsync(stale.WithIfMatch(1), Ct);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("stale_write", (await conflict.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        var seen = await sender.Client.GetFromJsonAsync<JsonElement>($"/api/v1/feedback/{id}", Ct);
        Assert.Equal("In the next release.", seen.GetProperty("response").GetString());
        var outbox = await app.Db(db => db.OutboxEvents.Where(o => o.Topic == "feedback.triaged").Select(o => o.Payload).ToListAsync(Ct));
        Assert.Contains(outbox, p => p.Contains(sender.Id.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Of_two_answers_sent_with_the_same_version_only_one_is_stored()
    {
        var sender = await app.Person("owner");
        var first = await app.Person("admin");
        var second = await app.Person("admin");
        var id = (await (await Send(sender, "idea", "Sort by owner")).Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        async Task<HttpStatusCode> Answer(Person admin, string response)
        {
            using var patch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/feedback/{id}") { Content = JsonContent.Create(new { statusKey = "planned", response }) };
            return (await admin.Client.SendAsync(patch.WithIfMatch(1), Ct)).StatusCode;
        }
        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Answer(i % 2 == 0 ? first : second, $"Answer {i}.")));
        Assert.Single(answers, a => a == HttpStatusCode.OK);
        Assert.Equal(7, answers.Count(a => a == HttpStatusCode.Conflict));
        Assert.Equal(2, await app.Db(db => db.Feedbacks.Where(f => f.Id == id).Select(f => f.Version).SingleAsync(Ct)));
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "feedback.triaged" && a.SubjectId == id, Ct)));
    }

    [Fact]
    public async Task FBK_S1_a_person_who_holds_only_a_library_team_role_sends_feedback_too()
    {
        foreach (var role in new[] { "library_editor", "platform_admin" })
        {
            var person = await app.Person(role);
            Assert.Equal(HttpStatusCode.Created, (await Send(person, "idea", $"From a {role}")).StatusCode);
        }
        Assert.All(await app.Db(db => db.PlatformRoles.Where(r => r.IsSystem).ToListAsync(Ct)), r => Assert.Contains("feedback.create", r.Permissions));
    }

    [Fact]
    public async Task FBK_S4_an_unknown_category_and_an_empty_title_are_refused_and_store_nothing()
    {
        var reader = await app.Person("reader");
        var unknown = await Send(reader, category: "complaint");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        var empty = await Send(reader, title: "  ");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty.StatusCode);
        Assert.Equal(0, await app.Db(db => db.Feedbacks.CountAsync(f => f.CreatedById == reader.Id, Ct)));
    }

    [Fact]
    public async Task FBK_S5_a_person_sends_at_most_FEEDBACK_PER_HOUR_in_an_hour()
    {
        var reader = await app.Person("reader");
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Created, (await Send(reader)).StatusCode);
        var sixth = await Send(reader);
        Assert.Equal(HttpStatusCode.TooManyRequests, sixth.StatusCode);
        Assert.Equal("rate_limited", (await sixth.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }
}
