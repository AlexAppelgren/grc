using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Tests;

/// <summary>ID-S11 and ID-S32 (backend/apps/identity/app.md), TEN-S4 (backend/apps/tenants/app.md), and the person's own profile.</summary>
public sealed class MeTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ID_S11_a_person_sees_and_revokes_their_own_sessions_and_never_another_persons()
    {
        var me = await app.Person("reader");
        await me.StepUp();
        var sessions = await me.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/sessions", Ct);
        var session = Assert.Single(sessions.EnumerateArray());
        var id = session.GetProperty("id").GetGuid();

        var other = await app.Person("reader");
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.DeleteAsync($"/api/v1/me/sessions/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await me.Client.DeleteAsync($"/api/v1/me/sessions/{id}", Ct)).StatusCode);
        Assert.Empty((await me.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/sessions", Ct)).EnumerateArray());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "session.revoked" && a.SubjectId == id, Ct)));
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.UserId == me.Id && e.Event == "session_revoked", Ct)));
    }

    [Fact]
    public async Task ID_S11_ending_a_session_from_the_sign_in_routes_writes_the_security_log_and_audit_rows()
    {
        var me = await app.Person("reader");
        await me.StepUp();
        var sessions = await me.Client.GetFromJsonAsync<JsonElement>("/api/v1/auth/sessions", Ct);
        var id = Assert.Single(sessions.EnumerateArray()).GetProperty("id").GetGuid();

        var other = await app.Person("reader");
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.DeleteAsync($"/api/v1/auth/sessions/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await me.Client.DeleteAsync($"/api/v1/auth/sessions/{id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await me.Client.DeleteAsync($"/api/v1/auth/sessions/{id}", Ct)).StatusCode);
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "session.revoked" && a.SubjectId == id && a.ActorId == me.Id, Ct)));
        Assert.Equal(1, await app.Db(db => db.LoginEvents.CountAsync(e => e.UserId == me.Id && e.Event == "session_revoked", Ct)));
    }

    [Fact]
    public async Task ID_S32_a_member_marks_the_library_as_seen_and_only_their_own_bookmark_moves()
    {
        var me = await app.Person("reader");
        var other = await app.Person("reader");
        Assert.Equal(HttpStatusCode.NoContent, (await me.Client.PostAsync("/api/v1/me/visit", null, Ct)).StatusCode);
        var read = await me.Client.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        Assert.NotEqual(JsonValueKind.Null, read.GetProperty("lastVisitAt").ValueKind);
        var theirs = await other.Client.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        Assert.Equal(JsonValueKind.Null, theirs.GetProperty("lastVisitAt").ValueKind);
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "member.visited" && a.ActorId == me.Id, Ct)));
    }

    [Fact]
    public async Task A_person_changes_their_own_name_and_switches_with_one_audit_event_and_an_unknown_switch_is_refused()
    {
        var me = await app.Person("reader");
        var empty = await me.Client.PatchAsJsonAsync("/api/v1/me", new { name = " " }, Ct);
        Assert.Equal("name_required", (await empty.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var unknown = await me.Client.PatchAsJsonAsync("/api/v1/me", new { notificationPrefs = new { pigeons = true } }, Ct);
        Assert.Equal("unknown_key", (await unknown.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        var changed = await me.Client.PatchAsJsonAsync("/api/v1/me", new { name = "Ada Berg", notificationPrefs = new { weeklyDigest = false } }, Ct);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var body = await changed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Ada Berg", body.GetProperty("user").GetProperty("name").GetString());
        Assert.False(body.GetProperty("notificationPrefs").GetProperty("weeklyDigest").GetBoolean());
        Assert.True(body.GetProperty("notificationPrefs").GetProperty("mentions").GetBoolean());
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "user.updated" && a.SubjectId == me.Id, Ct)));
    }

    [Fact]
    public async Task I18N_S3_a_person_switches_the_language_they_read_in_and_back()
    {
        var me = await app.Person("reader");
        foreach (var locale in new[] { "sv", "en" })
        {
            var changed = await me.Client.PatchAsJsonAsync("/api/v1/me", new { locale }, Ct);
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            Assert.Equal(locale, (await changed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("user").GetProperty("locale").GetString());
        }
        var audit = await app.Db(db => db.AuditEvents.Where(a => a.Action == "user.updated" && a.SubjectId == me.Id).OrderBy(a => a.Id).Select(a => a.After).ToListAsync(Ct));
        Assert.Equal(2, audit.Count);
        Assert.Contains("\"sv\"", audit[0]);
    }

    [Fact]
    public async Task TEN_S4_an_out_of_office_delegate_must_hold_every_approval_of_the_absent_person()
    {
        var away = await app.Person("approver");
        var reader = await app.Person("reader");
        var colleague = await app.Person("approver");
        var until = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)).ToString("yyyy-MM-dd");

        var cannot = await away.Client.PutAsJsonAsync("/api/v1/me/out-of-office", new { untilDate = until, delegateId = reader.Id }, Ct);
        Assert.Equal("delegate_cannot_approve", (await cannot.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var self = await away.Client.PutAsJsonAsync("/api/v1/me/out-of-office", new { untilDate = until, delegateId = away.Id }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, self.StatusCode);
        var half = await away.Client.PutAsJsonAsync("/api/v1/me/out-of-office", new { untilDate = until, delegateId = (Guid?)null }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, half.StatusCode);

        var set = await away.Client.PutAsJsonAsync("/api/v1/me/out-of-office", new { untilDate = until, delegateId = colleague.Id }, Ct);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        var state = await away.Client.GetFromJsonAsync<JsonElement>("/api/v1/me/out-of-office", Ct);
        Assert.True(state.GetProperty("away").GetBoolean());
        Assert.Equal(colleague.Id, state.GetProperty("delegate").GetProperty("id").GetGuid());

        var again = await away.Client.PutAsJsonAsync("/api/v1/me/out-of-office", new { untilDate = until, delegateId = colleague.Id }, Ct);
        Assert.Equal("already_delegated", (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var end = await away.Client.PutAsJsonAsync("/api/v1/me/out-of-office", new { untilDate = (string?)null, delegateId = (Guid?)null }, Ct);
        Assert.False((await end.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("away").GetBoolean());
        var actions = await app.Db(db => db.AuditEvents.Where(a => a.ActorId == away.Id && a.Action.StartsWith("out_of_office.")).Select(a => a.Action).ToListAsync(Ct));
        Assert.Equal(["out_of_office.ended", "out_of_office.set"], actions.Order());
    }
}
