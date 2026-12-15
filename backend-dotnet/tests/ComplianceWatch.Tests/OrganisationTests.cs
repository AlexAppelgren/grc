using ComplianceWatch.Modules.Organisation;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Tests;

/// <summary>TEN-S1, TEN-S5, TEN-S8, TEN-S9, ADM-S1, ADM-S3 (backend/apps/tenants/app.md) and ID-S17, ID-S18, ID-S22, ID-S26 (backend/apps/identity/app.md), in the one organisation.</summary>
public sealed class OrganisationTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string?> Code(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    [Fact]
    public async Task TEN_S1_the_profile_holds_timezone_languages_and_onboarding_and_a_change_is_audited()
    {
        var reader = await app.Person("reader");
        var profile = await reader.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant", Ct);
        Assert.Equal("Europe/Stockholm", profile.GetProperty("timezone").GetString());
        Assert.Equal(JsonValueKind.Array, profile.GetProperty("onboarding").GetProperty("steps").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Client.PatchAsJsonAsync("/api/v1/tenant", new { name = "X" }, Ct)).StatusCode);

        var admin = await app.Person("admin");
        Assert.Equal("unknown_key", await Code(await admin.Client.PatchAsJsonAsync("/api/v1/tenant", new { timezone = "Mars/Olympus" }, Ct)));
        Assert.Equal("name_required", await Code(await admin.Client.PatchAsJsonAsync("/api/v1/tenant", new { name = " " }, Ct)));
        var same = await admin.Client.PatchAsJsonAsync("/api/v1/tenant", new { name = profile.GetProperty("name").GetString(), timezone = "Europe/Stockholm" }, Ct);
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "tenant.updated" && a.ActorId == admin.Id, Ct)));
    }

    [Fact]
    public async Task ID_S17_session_limits_are_organisation_policy_within_the_platform_maximums_behind_a_step_up()
    {
        var admin = await app.Person("admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.PutAsJsonAsync("/api/v1/tenant/security-policy", new { sessionIdleMinutes = 60, sessionAbsoluteHours = 8 }, Ct)).StatusCode);
        await admin.StepUp();
        Assert.Equal("above_platform_maximum", await Code(await admin.Client.PutAsJsonAsync("/api/v1/tenant/security-policy", new { sessionIdleMinutes = 100_000, sessionAbsoluteHours = 8 }, Ct)));
        Assert.Equal("validation_error", await Code(await admin.Client.PutAsJsonAsync("/api/v1/tenant/security-policy", new { sessionIdleMinutes = 1, sessionAbsoluteHours = 8 }, Ct)));
        var set = await admin.Client.PutAsJsonAsync("/api/v1/tenant/security-policy", new { sessionIdleMinutes = 60, sessionAbsoluteHours = 8 }, Ct);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal(60, (await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/security-policy", Ct)).GetProperty("sessionIdleMinutes").GetInt32());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "security_policy.updated" && a.ActorId == admin.Id && a.StepUpEventId != null, Ct)));
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PutAsJsonAsync("/api/v1/tenant/security-policy", new { sessionIdleMinutes = (int?)null, sessionAbsoluteHours = (int?)null }, Ct)).StatusCode);
    }

    [Fact]
    public async Task ID_S18_a_custom_role_is_a_row_given_here_with_a_step_up_and_a_system_role_stays_with_Entra_ID()
    {
        var admin = await app.Person("admin");
        await admin.StepUp();
        var key = $"desk{Guid.NewGuid():N}"[..16];
        Assert.Equal("unknown_key", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key, labels = new Dictionary<string, string> { ["en"] = "Desk" }, permissions = new[] { "time.travel" } }, Ct)));
        Assert.Equal(HttpStatusCode.Created, (await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key, labels = new Dictionary<string, string> { ["en"] = "Desk" }, permissions = new[] { "library.read", "cases.read" } }, Ct)).StatusCode);
        Assert.Equal("duplicate_key", await Code(await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key, labels = new Dictionary<string, string> { ["en"] = "Desk" }, permissions = new[] { "library.read" } }, Ct)));

        var member = await app.Person("reader");
        Assert.Equal("system_role", await Code(await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { roleKeys = new[] { "admin" } }, Ct)));
        var given = await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { roleKeys = new[] { key }, title = "Desk lead" }, Ct);
        Assert.Equal(HttpStatusCode.OK, given.StatusCode);
        var roles = (await given.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("key").GetString()).ToList();
        Assert.Contains("reader", roles);
        Assert.Contains(key, roles);

        var noStepUp = await app.Person("admin");
        Assert.Equal("step_up_required", await Code(await noStepUp.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { roleKeys = Array.Empty<string>() }, Ct)));
        Assert.Equal(HttpStatusCode.OK, (await noStepUp.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { title = "Lead" }, Ct)).StatusCode);

        var cleared = await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { roleKeys = Array.Empty<string>() }, Ct);
        Assert.Equal(["reader"], (await cleared.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("key").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { roleKeys = new[] { key } }, Ct)).StatusCode);

        Assert.Equal("system_role", await Code(await admin.Client.PatchAsJsonAsync("/api/v1/tenant/roles/reader", new { permissions = new[] { "library.read" } }, Ct)));
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/roles/{key}", new { permissions = new[] { "library.read" } }, Ct)).StatusCode);
        Assert.Equal("system_role", await Code(await admin.Client.PostAsync("/api/v1/tenant/roles/admin/retire", null, Ct)));
        Assert.Equal("role_in_use", await Code(await admin.Client.PostAsync($"/api/v1/tenant/roles/{key}/retire", null, Ct)));
    }

    [Fact]
    public async Task Nobody_changes_their_own_roles_or_the_permissions_of_a_role_they_hold()
    {
        var admin = await app.Person("admin");
        await admin.StepUp();
        var other = await app.Person("admin");
        await other.StepUp();
        var key = $"desk{Guid.NewGuid():N}"[..16];
        Assert.Equal(HttpStatusCode.Created, (await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key, labels = new Dictionary<string, string> { ["en"] = "Desk" }, permissions = new[] { "library.read" } }, Ct)).StatusCode);

        var own = await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{admin.Id}", new { roleKeys = new[] { key } }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, own.StatusCode);
        Assert.Equal("own_roles", await Code(own));
        Assert.Equal("own_roles", await Code(await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{admin.Id}", new { roleKeys = Array.Empty<string>() }, Ct)));
        Assert.False(await app.Db(db => db.MembershipRoles.AnyAsync(mr => mr.Role.Key == key, Ct)));
        // Their own title is theirs to change, and another administrator gives the role.
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{admin.Id}", new { title = "Head of desk" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{admin.Id}", new { roleKeys = new[] { key } }, Ct)).StatusCode);

        // Holding the role now, the first administrator cannot widen it either.
        Assert.Equal("own_roles", await Code(await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/roles/{key}", new { permissions = new[] { "library.read", "cases.read" } }, Ct)));
        Assert.Equal(["library.read"], await app.Db(db => db.TenantRoles.Where(r => r.Key == key).Select(r => r.Permissions).SingleAsync(Ct)));
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/roles/{key}", new { usageNote = "For the desk." }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.Client.PatchAsJsonAsync($"/api/v1/tenant/roles/{key}", new { permissions = new[] { "library.read", "cases.read" } }, Ct)).StatusCode);
    }

    [Fact]
    public void The_register_lookups_leave_through_the_egress_proxy_when_one_is_set_and_never_follow_a_redirect()
    {
        using var proxied = LiveRegisters.Handler("http://10.20.0.5:8888");
        Assert.True(proxied.UseProxy);
        Assert.Equal(new Uri("http://10.20.0.5:8888/"), ((System.Net.WebProxy)proxied.Proxy!).Address);
        Assert.False(proxied.AllowAutoRedirect);
        using var direct = LiveRegisters.Handler("");
        Assert.Null(direct.Proxy);
        Assert.False(direct.AllowAutoRedirect);
    }

    [Fact]
    public async Task ADM_S1_and_ADM_S3_admin_surfaces_answer_a_structured_403_naming_the_permission()
    {
        var officer = await app.Person("compliance_officer");
        var members = await officer.Client.GetAsync("/api/v1/tenant/members", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, members.StatusCode);
        var problem = await members.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("permission_denied", problem.GetProperty("code").GetString());
        Assert.Equal("members.manage", problem.GetProperty("requiredPermission").GetString());
        Assert.Equal(HttpStatusCode.OK, (await officer.Client.PatchAsJsonAsync("/api/v1/tenant/workflow", new { triageTargetHours = 48 }, Ct)).StatusCode);
        var admin = await app.Person("admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.GetAsync("/api/v1/tenant/members", Ct)).StatusCode);
        // One member is read by id, behind the same permission; a person who was never a member is not found.
        Assert.Equal(HttpStatusCode.Forbidden, (await officer.Client.GetAsync($"/api/v1/tenant/members/{admin.Id}", Ct)).StatusCode);
        var one = await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/tenant/members/{officer.Id}", Ct);
        Assert.Equal(officer.Id, one.GetProperty("userId").GetGuid());
        Assert.Contains("compliance_officer", one.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("key").GetString()));
        Assert.Equal("not_found", await Code(await admin.Client.GetAsync($"/api/v1/tenant/members/{Guid.NewGuid()}", Ct)));
        Assert.Equal(HttpStatusCode.OK, (await officer.Client.GetAsync("/api/v1/reference/permissions", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_member_who_owns_work_is_removed_only_with_a_new_owner_and_the_refusal_counts_each_kind()
    {
        var admin = await app.Person("admin");
        var member = await app.Person("reader");
        var heir = await app.Person("reader");
        var item = Guid.CreateVersion7();
        await app.Db(async db =>
        {
            var kind = await db.LinkKinds.OrderBy(k => k.Key).Select(k => k.Id).FirstAsync(Ct);
            db.InternalItems.Add(new ComplianceWatch.Data.Entities.InternalItem { Id = item, Name = "Client asset policy", Reference = $"POL-{item:N}", Url = "", ExternalSystem = "", ExternalRef = "", Active = true, KindId = kind, OwnerUserId = member.Id });
            return await db.SaveChangesAsync(Ct);
        });
        await admin.StepUp();

        var refused = await admin.Client.PostAsJsonAsync($"/api/v1/tenant/members/{member.Id}/remove", new { }, Ct);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("reassignment_required", problem.GetProperty("code").GetString());
        var error = Assert.Single(problem.GetProperty("errors").EnumerateArray());
        Assert.Equal("internal_item", error.GetProperty("field").GetString());
        // The count is a number of its own, so the screen never reads it out of the sentence.
        Assert.Equal(1, error.GetProperty("count").GetInt32());
        Assert.True(await app.Db(db => db.Memberships.AnyAsync(m => m.UserId == member.Id && m.DeactivatedAt == null, Ct)));

        var removed = await admin.Client.PostAsJsonAsync($"/api/v1/tenant/members/{member.Id}/remove", new { owners = new[] { new { kind = "internal_item", userId = heir.Id } } }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(heir.Id, await app.Db(db => db.InternalItems.Where(i => i.Id == item).Select(i => i.OwnerUserId).SingleAsync(Ct)));
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "internal_item.reassigned" && a.SubjectId == item, Ct)));
    }

    [Fact]
    public async Task TEN_S8_and_TEN_S9_team_membership_is_set_on_the_member_and_removal_ends_it_and_signs_them_out()
    {
        var admin = await app.Person("admin");
        var member = await app.Person("reader");
        Assert.Equal("unknown_key", await Code(await admin.Client.PutAsJsonAsync($"/api/v1/tenant/members/{member.Id}/teams", new { teams = new[] { "no-such-team" } }, Ct)));
        var teams = await admin.Client.PutAsJsonAsync($"/api/v1/tenant/members/{member.Id}/teams", new { teams = new[] { "compliance" } }, Ct);
        Assert.Equal(HttpStatusCode.OK, teams.StatusCode);
        await member.StepUp();

        var work = await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/tenant/members/{member.Id}/open-work", Ct);
        Assert.Equal(["compliance"], work.GetProperty("teams").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.PostAsJsonAsync($"/api/v1/tenant/members/{member.Id}/remove", new { }, Ct)).StatusCode);
        await admin.StepUp();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.PostAsJsonAsync($"/api/v1/tenant/members/{member.Id}/remove", new { }, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await member.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.False(await app.Db(db => db.UserSessions.AnyAsync(s => s.UserId == member.Id && s.RevokedAt == null, Ct)));
        var actions = await app.Db(db => db.AuditEvents.Where(a => a.ActorId == admin.Id && a.Created > DateTime.UtcNow.AddMinutes(-5)).Select(a => a.Action).ToListAsync(Ct));
        Assert.Contains("member.teams_changed", actions);
        Assert.Contains("team_member.removed", actions);
        Assert.Contains("member.deactivated", actions);
    }

    [Fact]
    public async Task ID_S22_the_security_log_shows_session_revocations_to_security_managers()
    {
        var admin = await app.Person("admin");
        var member = await app.Person("reader");
        await member.StepUp();
        Assert.Single((await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/tenant/members/{member.Id}/sessions", Ct)).EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Client.DeleteAsync($"/api/v1/tenant/members/{member.Id}/sessions", Ct)).StatusCode);
        var log = await admin.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/security-log?limit=100", Ct);
        Assert.Contains(log.GetProperty("items").EnumerateArray(), e =>
            e.GetProperty("event").GetString() == "session_revoked" && e.GetProperty("userId").ToString() == member.Id.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await member.Client.GetAsync("/api/v1/tenant/security-log", Ct)).StatusCode);
    }

    [Fact]
    public async Task People_and_teams_are_listed_for_pickers_and_a_permission_filter_narrows_the_people()
    {
        var approver = await app.Person("approver");
        var reader = await app.Person("reader");
        var people = await reader.Client.GetFromJsonAsync<JsonElement>("/api/v1/reference/people?permission=cases.signoff", Ct);
        var ids = people.EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(approver.Id, ids);
        Assert.DoesNotContain(reader.Id, ids);
        var teams = await reader.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/teams", Ct);
        Assert.Contains(teams.GetProperty("items").EnumerateArray(), t => t.GetProperty("key").GetString() == "compliance");
    }
}
