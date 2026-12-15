using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComplianceWatch.Tests;

/// <summary>
/// Sign-in with Entra ID, step-up, sessions and tokens (docs/seb/SPEC.md section 4). Entra ID
/// itself is not here: a test hands the sign-in the claims of a token the OpenID Connect
/// handler would have validated, and from there everything is the real code, the real session
/// cookie and the real database. The signature, issuer and audience checks are the handler's.
/// </summary>
public sealed class IdentityTests(TestApp app)
{
    private const string Tenant = "7c9e6679-7425-40de-944b-e07fc1f90ae7";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Answer(string? Cookie, string? Location);

    private static string Role(string key) => $"ComplianceWatch.{key}";

    private static List<Claim> Token(Guid oid, string? email, params string[] roles) =>
    [
        new("tid", Tenant), new("oid", oid.ToString()), new("name", "Asta Berg"),
        .. email is null ? Array.Empty<Claim>() : [new Claim("email", email)],
        .. roles.Select(r => new Claim("roles", Role(r))),
    ];

    private static List<Claim> StepUpToken(Guid oid, DateTimeOffset authTime, string? acrs, params string[] roles) =>
    [
        .. Token(oid, null, roles), new("auth_time", authTime.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)),
        .. acrs is null ? Array.Empty<Claim>() : [new Claim("acrs", acrs)],
    ];

    /// <summary>What the OpenID Connect handler does once Entra ID's token is valid: the sign-in runs, and a session is made unless it answered itself.</summary>
    private async Task<Answer> Entra(IEnumerable<Claim> claims, string? cookie = null, bool stepUp = false)
    {
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Scheme = "http";
        http.Request.Host = new HostString("localhost");
        if (cookie is not null) http.Request.Headers.Cookie = cookie;
        var directory = new UserDirectory(services.GetRequiredService<AppDb>(), services.GetRequiredService<Settings>() with { EntraTenantId = Tenant },
            services.GetRequiredService<SessionStore>(), services.GetRequiredService<TimeProvider>(), services.GetRequiredService<ILogger<UserDirectory>>());
        var properties = new AuthenticationProperties { RedirectUri = "http://localhost:3000/step-up-done" };
        if (stepUp) properties.Items[EntraAuth.StepUpItem] = "1";
        var ctx = new TokenValidatedContext(http, new AuthenticationScheme(EntraAuth.Oidc, null, typeof(OpenIdConnectHandler)), new OpenIdConnectOptions(),
            new ClaimsPrincipal(new ClaimsIdentity(claims, "entra")), properties);
        await directory.OnEntraSignIn(ctx);
        if (ctx.Result is not null) return new Answer(null, http.Response.Headers.Location.ToString());
        await http.SignInAsync(EntraAuth.Cookie, ctx.Principal!, ctx.Properties);
        return new Answer(http.Response.Headers.SetCookie.ToString().Split(';')[0], null);
    }

    private HttpClient Browser(string cookie)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client;
    }

    private async Task<(Guid Oid, string Email, HttpClient Client, string Cookie)> SignedIn(params string[] roles)
    {
        var oid = Guid.NewGuid();
        var email = $"{oid:N}@seb.test";
        var cookie = (await Entra(Token(oid, email, roles))).Cookie!;
        return (oid, email, Browser(cookie), cookie);
    }

    private Task<Guid> UserId(Guid oid) => app.Db(db => db.AppUsers.Where(u => u.EntraOid == oid).Select(u => u.Id).SingleAsync(Ct));

    private static async Task<string?> Code(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();
    }

    private static object NewRole() => new { key = $"r{Guid.NewGuid():N}"[..20], labels = new Dictionary<string, string> { ["en"] = "Desk" }, permissions = new[] { "library.read" } };

    [Fact]
    public async Task ID_S42_the_first_sign_in_creates_the_member_and_sets_the_roles_Entra_ID_assigned_with_an_audit_row()
    {
        var oid = Guid.NewGuid();
        var email = $"{oid:N}@seb.test";
        var first = await Entra(Token(oid, email, "reader", "library_editor"));
        Assert.StartsWith("cw-session=", first.Cookie);
        var id = await UserId(oid);
        var membership = await app.Db(db => db.Memberships.SingleAsync(m => m.UserId == id, Ct));

        var me = await Browser(first.Cookie!).GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        Assert.Equal(email, me.GetProperty("user").GetProperty("email").GetString());
        var permissions = me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.Contains("library.read", permissions);
        Assert.Contains("proposals.review", permissions);
        Assert.DoesNotContain("members.manage", permissions);
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "membership.roles_synced" && a.SubjectId == membership.Id, Ct));
        Assert.Equal("system", audit.ActorType);
        Assert.Equal("Entra ID", audit.ActorLabel);
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "platform_role.assignments_synced" && a.SubjectId == id, Ct)));
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.UserId == id && e.Event == "sign_in" && e.Success, Ct)));

        // The next sign-in follows Entra ID again: a role it took away goes, one it gave comes, and a role an admin gave here stays.
        var custom = await app.Db(async db =>
        {
            var role = new TenantRole { Id = Guid.CreateVersion7(), Key = $"c{Guid.NewGuid():N}"[..20], UsageNote = "", Permissions = ["cases.read"], Active = true, Created = DateTime.UtcNow };
            db.TenantRoles.Add(role);
            db.MembershipRoles.Add(new MembershipRole { Id = Guid.CreateVersion7(), MembershipId = membership.Id, RoleId = role.Id, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(Ct);
            return role.Key;
        });
        var second = await Entra(Token(oid, email, "admin"));
        var roles = (await Browser(second.Cookie!).GetFromJsonAsync<JsonElement>("/api/v1/me", Ct)).GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Equal(new[] { "admin", custom }.Order(), roles.Order());
        Assert.False(await app.Db(db => db.PlatformRoleAssignments.AnyAsync(a => a.UserId == id, Ct)));
        Assert.Equal(2, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "membership.roles_synced" && a.SubjectId == membership.Id, Ct)));
        Assert.Equal(1, await app.Db(db => db.AppUsers.CountAsync(u => u.EntraOid == oid, Ct)));
    }

    [Fact]
    public async Task ID_S43_a_person_with_no_role_is_sent_back_with_no_access_and_holds_no_session()
    {
        var oid = Guid.NewGuid();
        var refused = await Entra(Token(oid, $"{oid:N}@seb.test"));
        Assert.Null(refused.Cookie);
        Assert.Equal("http://localhost:3000/sign-in?error=no_access", refused.Location);
        Assert.False(await app.Db(db => db.AppUsers.AnyAsync(u => u.EntraOid == oid, Ct)));
        // A role this app does not know is no role.
        Assert.EndsWith("error=no_access", (await Entra(Token(oid, $"{oid:N}@seb.test", "somebody_elses_app"))).Location);
        Assert.False(await app.Db(db => db.AppUsers.AnyAsync(u => u.EntraOid == oid, Ct)));
    }

    [Fact]
    public async Task ID_S43_a_person_whose_roles_Entra_ID_took_away_loses_them_and_every_open_session()
    {
        var person = await SignedIn("admin", "library_editor");
        var id = await UserId(person.Oid);
        var other = await Entra(Token(person.Oid, person.Email, "admin", "library_editor"));
        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/v1/tenant/members", Ct)).StatusCode);

        var refused = await Entra(Token(person.Oid, person.Email));
        Assert.Equal("http://localhost:3000/sign-in?error=no_access", refused.Location);
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Browser(other.Cookie!).GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(["no_access", "no_access"], await app.Db(db => db.UserSessions.Where(s => s.UserId == id).Select(s => s.RevokedReason).ToListAsync(Ct)));
        Assert.False(await app.Db(db => db.MembershipRoles.AnyAsync(mr => mr.Membership.UserId == id, Ct)));
        Assert.False(await app.Db(db => db.PlatformRoleAssignments.AnyAsync(a => a.UserId == id, Ct)));
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "session.revoked" && a.SubjectId == id, Ct));
        Assert.Equal("Entra ID", audit.ActorLabel);
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.UserId == id && e.Event == "sign_in" && !e.Success && e.FailureReason == "no_access", Ct)));
        // The stored roles are gone too, so nothing that reads them from the database still grants anything.
        var test = app.CreateClient();
        test.DefaultRequestHeaders.Add(TestSignIn.UserHeader, id.ToString());
        Assert.Equal("permission_denied", await Code(await test.GetAsync("/api/v1/tenant/members", Ct), HttpStatusCode.Forbidden));
    }

    [Fact]
    public async Task ID_S44_a_token_from_another_Entra_tenant_is_refused()
    {
        var oid = Guid.NewGuid();
        var claims = Token(oid, $"{oid:N}@other.test", "admin");
        claims[0] = new Claim("tid", Guid.NewGuid().ToString());
        var refused = await Entra(claims);
        Assert.Null(refused.Cookie);
        Assert.Equal("http://localhost:3000/sign-in?error=no_access", refused.Location);
        Assert.False(await app.Db(db => db.AppUsers.AnyAsync(u => u.EntraOid == oid, Ct)));

        // Nor does it step up a session of this organisation.
        var person = await SignedIn("admin");
        var stepUp = StepUpToken(person.Oid, DateTimeOffset.UtcNow, "c1", "admin");
        stepUp[0] = new Claim("tid", Guid.NewGuid().ToString());
        Assert.EndsWith("/sign-in?error=no_access", (await Entra(stepUp, person.Cookie, stepUp: true)).Location);
        Assert.Equal("step_up_required", await Code(await person.Client.PostAsJsonAsync("/api/v1/tenant/roles", NewRole(), Ct), HttpStatusCode.Forbidden));
    }

    [Fact]
    public async Task ID_S45_a_removed_or_deactivated_person_cannot_sign_in()
    {
        var removed = await SignedIn("reader");
        var removedId = await UserId(removed.Oid);
        await app.Db(db => db.Memberships.Where(m => m.UserId == removedId).ExecuteUpdateAsync(u => u.SetProperty(m => m.DeactivatedAt, DateTime.UtcNow), Ct));
        var refused = await Entra(Token(removed.Oid, removed.Email, "reader"));
        Assert.Null(refused.Cookie);
        Assert.Equal("http://localhost:3000/sign-in?error=no_access", refused.Location);
        Assert.Equal(HttpStatusCode.Unauthorized, (await removed.Client.GetAsync("/api/v1/me", Ct)).StatusCode);

        var deactivated = await SignedIn("reader");
        var deactivatedId = await UserId(deactivated.Oid);
        await app.Db(db => db.AppUsers.Where(u => u.Id == deactivatedId).ExecuteUpdateAsync(u => u.SetProperty(x => x.DeactivatedAt, DateTime.UtcNow), Ct));
        Assert.EndsWith("error=no_access", (await Entra(Token(deactivated.Oid, deactivated.Email, "reader"))).Location);
        Assert.Equal(HttpStatusCode.Unauthorized, (await deactivated.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(1, await app.Db(db => db.UserSessions.CountAsync(s => s.UserId == deactivatedId, Ct)));
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.UserId == deactivatedId && !e.Success && e.FailureReason == "no_access", Ct)));
    }

    [Fact]
    public async Task ID_S45_a_removed_member_is_nobody_whatever_library_role_they_still_hold()
    {
        var editor = await app.Person("reader", "library_editor");
        Assert.Equal(HttpStatusCode.OK, (await editor.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        await app.Db(db => db.Memberships.Where(m => m.UserId == editor.Id).ExecuteUpdateAsync(u => u.SetProperty(m => m.DeactivatedAt, DateTime.UtcNow), Ct));
        Assert.True(await app.Db(db => db.PlatformRoleAssignments.AnyAsync(a => a.UserId == editor.Id, Ct)));
        Assert.Equal("unauthenticated", await Code(await editor.Client.GetAsync("/api/v1/me", Ct), HttpStatusCode.Unauthorized));
        var oid = await app.Db(db => db.AppUsers.Where(u => u.Id == editor.Id).Select(u => u.EntraOid).SingleAsync(Ct));
        var token = TokenHost.Client(app, $"oid={oid}", "scp=access_as_user", $"roles={Role("reader")}", $"roles={Role("library_editor")}");
        Assert.Equal("unauthenticated", await Code(await token.GetAsync("/api/v1/proposals", Ct), HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task ID_S46_step_up_opens_the_window_only_for_a_fresh_sign_in_under_the_authentication_context_by_the_same_person()
    {
        var person = await SignedIn("admin");
        var id = await UserId(person.Oid);
        var now = DateTimeOffset.UtcNow;
        Assert.Equal("step_up_required", await Code(await person.Client.PostAsJsonAsync("/api/v1/tenant/roles", NewRole(), Ct), HttpStatusCode.Forbidden));

        var refusals = new[]
        {
            StepUpToken(person.Oid, now.AddMinutes(-10), "c1", "admin"), // an old authentication
            StepUpToken(person.Oid, now, null, "admin"),                 // not under the authentication context
            StepUpToken(person.Oid, now, "c2", "admin"),                 // under another one
            StepUpToken(Guid.NewGuid(), now, "c1", "admin"),             // somebody else at the keyboard
        };
        foreach (var token in refusals)
        {
            Assert.Equal("http://localhost:3000/step-up-done?error=step_up_failed", (await Entra(token, person.Cookie, stepUp: true)).Location);
            Assert.Equal("step_up_required", await Code(await person.Client.PostAsJsonAsync("/api/v1/tenant/roles", NewRole(), Ct), HttpStatusCode.Forbidden));
        }
        // Without the session there is nobody to step up.
        Assert.EndsWith("error=step_up_failed", (await Entra(StepUpToken(person.Oid, now, "c1", "admin"), cookie: null, stepUp: true)).Location);
        Assert.False(await app.Db(db => db.StepUpEvents.AnyAsync(s => s.UserId == id, Ct)));

        var done = await Entra(StepUpToken(person.Oid, now, "c1", "admin"), person.Cookie, stepUp: true);
        Assert.Null(done.Cookie);
        Assert.Equal("http://localhost:3000/step-up-done", done.Location);
        var body = NewRole();
        Assert.Equal(HttpStatusCode.Created, (await person.Client.PostAsJsonAsync("/api/v1/tenant/roles", body, Ct)).StatusCode);
        var stepUp = await app.Db(db => db.StepUpEvents.SingleAsync(s => s.UserId == id, Ct));
        var session = await app.Db(db => db.UserSessions.SingleAsync(s => s.UserId == id, Ct));
        Assert.Equal(session.Id, stepUp.SessionId);
        Assert.Equal("c1", stepUp.Acrs);
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "role.created" && a.ActorId == id && a.StepUpEventId == stepUp.Id, Ct)));
        Assert.Equal(4, await app.Db(db => db.LoginEvents.CountAsync(e => e.UserId == id && e.Event == "step_up" && !e.Success, Ct)));
        Assert.Equal(1, await app.Db(db => db.LoginEvents.CountAsync(e => e.UserId == id && e.Event == "step_up" && e.Success, Ct)));
    }

    [Fact]
    public async Task ID_S46_a_step_up_sets_the_roles_again_and_ends_everything_when_Entra_ID_holds_none()
    {
        var person = await SignedIn("admin", "reader");
        var id = await UserId(person.Oid);
        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/v1/tenant/members", Ct)).StatusCode);

        // Entra ID took the admin role away since the sign-in: the step-up is the person's, and the role is gone.
        Assert.Equal("http://localhost:3000/step-up-done", (await Entra(StepUpToken(person.Oid, DateTimeOffset.UtcNow, "c1", "reader"), person.Cookie, stepUp: true)).Location);
        Assert.Equal("permission_denied", await Code(await person.Client.GetAsync("/api/v1/tenant/members", Ct), HttpStatusCode.Forbidden));
        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(2, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "membership.roles_synced" && a.SubjectTitle == "Asta Berg" && a.SubjectId == db.Memberships.Where(m => m.UserId == id).Select(m => m.Id).Single(), Ct)));

        Assert.Equal("http://localhost:3000/step-up-done?error=no_access", (await Entra(StepUpToken(person.Oid, DateTimeOffset.UtcNow, "c1"), person.Cookie, stepUp: true)).Location);
        Assert.Equal(HttpStatusCode.Unauthorized, (await person.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal("no_access", await app.Db(db => db.UserSessions.Where(s => s.UserId == id).Select(s => s.RevokedReason).SingleAsync(Ct)));
        Assert.Equal(1, await app.Db(db => db.StepUpEvents.CountAsync(s => s.UserId == id, Ct)));
    }

    [Fact]
    public async Task ID_S47_a_session_ends_at_the_idle_limit_and_at_the_absolute_limit()
    {
        // Far past both limits: another test sets the organisation's own, inside the platform's maximums of four hours and a day.
        var idle = await SignedIn("reader");
        var idleId = await UserId(idle.Oid);
        Assert.Equal(HttpStatusCode.OK, (await idle.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        await app.Db(db => db.UserSessions.Where(s => s.UserId == idleId).ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, DateTime.UtcNow.AddHours(-5)), Ct));
        Assert.Equal("unauthenticated", await Code(await idle.Client.GetAsync("/api/v1/me", Ct), HttpStatusCode.Unauthorized));
        Assert.Equal("idle", await app.Db(db => db.UserSessions.Where(s => s.UserId == idleId).Select(s => s.RevokedReason).SingleAsync(Ct)));

        var old = await SignedIn("reader");
        var oldId = await UserId(old.Oid);
        Assert.Equal(HttpStatusCode.OK, (await old.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        await app.Db(db => db.UserSessions.Where(s => s.UserId == oldId).ExecuteUpdateAsync(u => u.SetProperty(s => s.CreatedAt, DateTime.UtcNow.AddHours(-25)), Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal("expired", await app.Db(db => db.UserSessions.Where(s => s.UserId == oldId).Select(s => s.RevokedReason).SingleAsync(Ct)));
        // In use the whole time, and still over: the stored end counts, whatever the cookie says.
        var ended = await SignedIn("reader");
        var endedId = await UserId(ended.Oid);
        await app.Db(db => db.UserSessions.Where(s => s.UserId == endedId).ExecuteUpdateAsync(u => u.SetProperty(s => s.ExpiresAt, DateTime.UtcNow.AddSeconds(-1)), Ct));
        Assert.Equal(HttpStatusCode.Unauthorized, (await ended.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task ID_S48_a_person_lists_and_revokes_their_own_sessions()
    {
        var person = await SignedIn("reader");
        var second = Browser((await Entra(Token(person.Oid, person.Email, "reader"))).Cookie!);
        var stranger = await SignedIn("reader");

        var sessions = (await person.Client.GetFromJsonAsync<JsonElement>("/api/v1/auth/sessions", Ct)).EnumerateArray().ToList();
        Assert.Equal(2, sessions.Count);
        var mine = Assert.Single(sessions, s => s.GetProperty("current").GetBoolean()).GetProperty("id").GetGuid();
        var theOther = Assert.Single(sessions, s => !s.GetProperty("current").GetBoolean()).GetProperty("id").GetGuid();
        Assert.Single((await stranger.Client.GetFromJsonAsync<JsonElement>("/api/v1/auth/sessions", Ct)).EnumerateArray());

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.DeleteAsync($"/api/v1/auth/sessions/{theOther}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await person.Client.DeleteAsync($"/api/v1/auth/sessions/{theOther}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(mine, Assert.Single((await person.Client.GetFromJsonAsync<JsonElement>("/api/v1/auth/sessions", Ct)).EnumerateArray()).GetProperty("id").GetGuid());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "session.revoked" && a.SubjectId == theOther, Ct)));
    }

    [Fact]
    public async Task ID_S49_sign_out_ends_the_session()
    {
        var person = await SignedIn("reader");
        var id = await UserId(person.Oid);
        Assert.Equal(HttpStatusCode.OK, (await person.Client.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await person.Client.PostAsync("/api/v1/auth/sign-out", null, Ct)).StatusCode);
        // The cookie is the same one: it is the session that is over.
        Assert.Equal("unauthenticated", await Code(await person.Client.GetAsync("/api/v1/me", Ct), HttpStatusCode.Unauthorized));
        var session = await app.Db(db => db.UserSessions.SingleAsync(s => s.UserId == id, Ct));
        Assert.NotNull(session.RevokedAt);
        Assert.Equal("signed_out", session.RevokedReason);
    }

    [Fact]
    public async Task ID_S50_a_machine_principals_Google_token_maps_to_its_scopes_and_a_revoked_principal_is_refused()
    {
        var subject = $"{Guid.NewGuid():N}@agents.iam.gserviceaccount.test";
        var agent = await app.Db(db => db.Agents.Where(a => a.Key == "watch-sweeper").Select(a => a.Id).SingleAsync(Ct));
        var principal = new MachinePrincipal { Id = Guid.CreateVersion7(), Kind = "agent", Name = "Sweeper", Issuer = "google", Subject = subject, Scopes = ["agent-runs:write"], AgentId = agent, CreatedAt = DateTime.UtcNow };
        await app.Db(async db => { db.MachinePrincipals.Add(principal); return await db.SaveChangesAsync(Ct); });
        object run = new { agent = "watch-sweeper", model = "m", pipelineVersion = "1" };
        string[] google = ["iss=https://accounts.google.com", $"email={subject}"];

        var machine = TokenHost.Client(app, [.. google, "email_verified=true"]);
        Assert.Equal(HttpStatusCode.Created, (await machine.PostAsJsonAsync("/api/v1/agent-runs", run, Ct)).StatusCode);
        // It holds its scopes and nothing a person holds.
        Assert.Equal("scope_missing", await Code(await machine.GetAsync("/api/v1/register-entries", Ct), HttpStatusCode.Forbidden));
        Assert.Equal("unauthenticated", await Code(await machine.GetAsync("/api/v1/me", Ct), HttpStatusCode.Unauthorized));
        Assert.NotNull(await app.Db(db => db.MachinePrincipals.Where(m => m.Id == principal.Id).Select(m => m.LastUsedAt).SingleAsync(Ct)));

        // The address must be one Google verified, the issuer must be the registered one, and the subject must be known.
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenHost.Client(app, [.. google, "email_verified=false"]).PostAsJsonAsync("/api/v1/agent-runs", run, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenHost.Client(app, $"azp={subject}").PostAsJsonAsync("/api/v1/agent-runs", run, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TokenHost.Client(app, "iss=https://accounts.google.com", "email=nobody@agents.test", "email_verified=true").PostAsJsonAsync("/api/v1/agent-runs", run, Ct)).StatusCode);

        await app.Db(db => db.MachinePrincipals.Where(m => m.Id == principal.Id).ExecuteUpdateAsync(u => u.SetProperty(m => m.RevokedAt, DateTime.UtcNow), Ct));
        Assert.Equal("unauthenticated", await Code(await machine.PostAsJsonAsync("/api/v1/agent-runs", run, Ct), HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task ID_S51_a_persons_bearer_token_reads_only_and_never_steps_up()
    {
        var admin = await app.Person("admin");
        await admin.StepUp();
        var oid = await app.Db(db => db.AppUsers.Where(u => u.Id == admin.Id).Select(u => u.EntraOid).SingleAsync(Ct));
        var token = TokenHost.Client(app, $"oid={oid}", "scp=access_as_user", $"roles={Role("admin")}");

        var me = await token.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        Assert.Equal(admin.Id, me.GetProperty("user").GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await token.GetAsync("/api/v1/tenant/members", Ct)).StatusCode);

        // A write behind a permission, and one behind nothing but being a person.
        Assert.Equal("read_only_credential", await Code(await token.PostAsJsonAsync("/api/v1/feedback", new { categoryKey = "idea", title = "From a tool", description = "x" }, Ct), HttpStatusCode.Forbidden));
        Assert.Equal("read_only_credential", await Code(await token.PatchAsJsonAsync("/api/v1/me", new { name = "Renamed by a tool" }, Ct), HttpStatusCode.Forbidden));
        Assert.Equal("read_only_credential", await Code(await token.PostAsync("/api/v1/me/visit", null, Ct), HttpStatusCode.Forbidden));
        Assert.Equal("read_only_credential", await Code(await token.PutAsJsonAsync("/api/v1/me/out-of-office", new { }, Ct), HttpStatusCode.Forbidden));
        var session = await app.Db(db => db.UserSessions.Where(s => s.UserId == admin.Id).Select(s => s.Id).SingleAsync(Ct));
        Assert.Equal("read_only_credential", await Code(await token.DeleteAsync($"/api/v1/me/sessions/{session}", Ct), HttpStatusCode.Forbidden));
        Assert.Equal("read_only_credential", await Code(await token.DeleteAsync($"/api/v1/auth/sessions/{session}", Ct), HttpStatusCode.Forbidden));
        Assert.NotEqual("Renamed by a tool", await app.Db(db => db.AppUsers.Where(u => u.Id == admin.Id).Select(u => u.Name).SingleAsync(Ct)));
        Assert.True(await app.Db(db => db.UserSessions.AnyAsync(s => s.Id == session && s.RevokedAt == null, Ct)));

        // The person's fresh step-up in the browser is not the token's: a token never steps up.
        Assert.Equal(HttpStatusCode.Created, (await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles", NewRole(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await token.PostAsJsonAsync("/api/v1/tenant/roles", NewRole(), Ct)).StatusCode);
        var http = new DefaultHttpContext { RequestServices = app.Services };
        http.Items[typeof(Caller)] = new Caller { Kind = CallerKind.PersonToken, UserId = admin.Id, StepUpEventId = Guid.NewGuid(), StepUpAt = DateTimeOffset.UtcNow };
        Assert.Equal("step_up_required", Assert.Throws<ComplianceWatch.Platform.Http.ProblemException>(() => Gates.EnforceStepUp(http)).Code);
    }

    [Fact]
    public async Task ID_S51_a_persons_token_counts_a_role_only_while_Entra_ID_still_names_it()
    {
        var person = await app.Person("admin", "reader", "library_editor");
        var oid = await app.Db(db => db.AppUsers.Where(u => u.Id == person.Id).Select(u => u.EntraOid).SingleAsync(Ct));
        string[] who = [$"oid={oid}", "scp=access_as_user"];

        var all = TokenHost.Client(app, [.. who, $"roles={Role("admin")}", $"roles={Role("reader")}", $"roles={Role("library_editor")}"]);
        Assert.Equal(HttpStatusCode.OK, (await all.GetAsync("/api/v1/tenant/members", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await all.GetAsync("/api/v1/proposals", Ct)).StatusCode);

        // Entra ID took admin and the library role away after the last browser sign-in; the rows here still say otherwise.
        var reader = TokenHost.Client(app, [.. who, $"roles={Role("reader")}"]);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/me", Ct)).StatusCode);
        Assert.Equal("permission_denied", await Code(await reader.GetAsync("/api/v1/tenant/members", Ct), HttpStatusCode.Forbidden));
        Assert.Equal("permission_denied", await Code(await reader.GetAsync("/api/v1/proposals", Ct), HttpStatusCode.Forbidden));

        Assert.Equal("unauthenticated", await Code(await TokenHost.Client(app, who).GetAsync("/api/v1/me", Ct), HttpStatusCode.Unauthorized));
        Assert.Equal("unauthenticated", await Code(await TokenHost.Client(app, $"oid={Guid.NewGuid()}", "scp=access_as_user", $"roles={Role("admin")}").GetAsync("/api/v1/me", Ct), HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task A_sign_in_names_a_person_by_the_Entra_object_id_only_and_is_refused_without_an_address()
    {
        // An address that is already somebody's never links a new Entra ID account to that person.
        var holder = await app.Person("admin");
        var held = await app.Db(db => db.AppUsers.SingleAsync(u => u.Id == holder.Id, Ct));
        var newcomer = Guid.NewGuid();
        var refused = await Entra(Token(newcomer, held.Email, "reader"));
        Assert.Null(refused.Cookie);
        Assert.Equal("http://localhost:3000/sign-in?error=signin_failed", refused.Location);
        Assert.False(await app.Db(db => db.AppUsers.AnyAsync(u => u.EntraOid == newcomer, Ct)));
        Assert.Equal(held.EntraOid, await app.Db(db => db.AppUsers.Where(u => u.Id == holder.Id).Select(u => u.EntraOid).SingleAsync(Ct)));
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.Email == held.Email && !e.Success && e.FailureReason == "email_in_use" && e.UserId == null, Ct)));

        // Nor does a row that has no object id yet.
        var legacy = new AppUser { Id = Guid.CreateVersion7(), Email = $"{Guid.NewGuid():N}@seb.test", Name = "Legacy", Status = "active", CreatedAt = DateTime.UtcNow };
        await app.Db(async db => { db.AppUsers.Add(legacy); return await db.SaveChangesAsync(Ct); });
        Assert.EndsWith("error=signin_failed", (await Entra(Token(Guid.NewGuid(), legacy.Email, "admin"))).Location);
        Assert.Null(await app.Db(db => db.AppUsers.Where(u => u.Id == legacy.Id).Select(u => u.EntraOid).SingleAsync(Ct)));

        // No address, or no object id: nobody is signed in and nothing is stored.
        var nameless = Guid.NewGuid();
        Assert.Equal("http://localhost:3000/sign-in?error=signin_failed", (await Entra(Token(nameless, null, "reader"))).Location);
        Assert.False(await app.Db(db => db.AppUsers.AnyAsync(u => u.EntraOid == nameless, Ct)));
        var noOid = Token(Guid.NewGuid(), $"{Guid.NewGuid():N}@seb.test", "reader");
        noOid.RemoveAll(c => c.Type == "oid");
        Assert.EndsWith("error=signin_failed", (await Entra(noOid)).Location);
        var noOidEmail = noOid.Single(c => c.Type == "email").Value;
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.FailureReason == "claims_missing" && e.Email == "" && !e.Success, Ct)));
        Assert.True(await app.Db(db => db.LoginEvents.AnyAsync(e => e.FailureReason == "claims_missing" && e.Email == noOidEmail && !e.Success, Ct)));

        // A person whose address changed in Entra ID keeps their account, and takes the new address only when nobody holds it.
        var person = await SignedIn("reader");
        var id = await UserId(person.Oid);
        Assert.NotNull((await Entra(Token(person.Oid, held.Email, "reader"))).Cookie);
        Assert.Equal(person.Email, await app.Db(db => db.AppUsers.Where(u => u.Id == id).Select(u => u.Email).SingleAsync(Ct)));
        var moved = $"{Guid.NewGuid():N}@seb.test";
        Assert.NotNull((await Entra(Token(person.Oid, moved, "reader"))).Cookie);
        Assert.Equal(moved, await app.Db(db => db.AppUsers.Where(u => u.Id == id).Select(u => u.Email).SingleAsync(Ct)));
    }

    [Fact]
    public async Task A_step_up_Entra_ID_refuses_goes_back_to_the_pop_up_and_a_refused_sign_in_to_the_sign_in_screen()
    {
        static async Task<string> After(bool stepUp, string? returnTo = null)
        {
            var http = new DefaultHttpContext();
            var properties = new AuthenticationProperties { RedirectUri = returnTo };
            if (stepUp) properties.Items[EntraAuth.StepUpItem] = "1";
            var ctx = new RemoteFailureContext(http, new AuthenticationScheme(EntraAuth.Oidc, null, typeof(OpenIdConnectHandler)), new OpenIdConnectOptions(), new InvalidOperationException("access_denied")) { Properties = properties };
            await EntraAuth.OnRemoteFailure(ctx, new Settings { Environment = "test", DatabaseUrl = "", MigratorDatabaseUrl = "", AppBaseUrl = "https://cw.example" });
            Assert.NotNull(ctx.Result);
            return http.Response.Headers.Location.ToString();
        }
        Assert.Equal("https://cw.example/step-up-done?error=step_up_failed", await After(stepUp: true));
        Assert.Equal("https://cw.example/sign-in?error=signin_failed", await After(stepUp: false));
        // A sign-in a page opened in a window of its own reports to that window, not to the sign-in screen.
        Assert.Equal("https://cw.example/step-up-done?error=signin_failed", await After(stepUp: false, returnTo: "/step-up-done"));
        Assert.Equal("https://cw.example/sign-in?error=signin_failed", await After(stepUp: false, returnTo: "/watch"));
    }
}

/// <summary>
/// The app with one test-only scheme: X-Test-Token carries the claims of a bearer token the
/// real scheme would have validated, one `type=value` per header value. Everything after the
/// signature check is the real code: which kind of caller the claims make, and what it may do.
/// </summary>
internal static class TokenHost
{
    private static WebApplicationFactory<Program>? factory;
    private static readonly Lock Gate = new();

    public static HttpClient Client(TestApp app, params string[] claims)
    {
        lock (Gate)
            factory ??= app.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TokenSignIn>(TokenSignIn.Name, _ => { });
                services.PostConfigure<PolicySchemeOptions>(EntraAuth.Smart, o =>
                {
                    var real = o.ForwardDefaultSelector!;
                    o.ForwardDefaultSelector = http => http.Request.Headers.ContainsKey(TokenSignIn.Header) ? TokenSignIn.Name : real(http);
                });
            }));
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(TokenSignIn.Header, claims);
        return client;
    }
}

public sealed class TokenSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "test-token";
    public const string Header = "X-Test-Token";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = Request.Headers[Header].SelectMany(v => v!.Split(',', StringSplitOptions.TrimEntries)).Select(v => v.Split('=', 2)).Select(p => new Claim(p[0], p[1]));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")), Name)));
    }
}
