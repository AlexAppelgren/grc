using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Reports;
using ComplianceWatch.Platform.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComplianceWatch.Tests;

/// <summary>AUD-S1, AUD-S3 to AUD-S5, ACC-S11, ACC-S12 and ACC-S14 (backend/apps/governance/app.md), in the one organisation.</summary>
public sealed class GovernanceTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AUD_S3_the_audit_log_shows_who_did_what_with_before_and_after_and_the_step_up()
    {
        var admin = await app.Person("admin");
        await admin.StepUp();
        var key = $"r{Guid.NewGuid():N}"[..20];
        var created = await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key, labels = new Dictionary<string, string> { ["en"] = "Desk lead" }, permissions = new[] { "library.read" } }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var roleId = await app.Db(db => db.TenantRoles.Where(r => r.Key == key).Select(r => r.Id).SingleAsync(Ct));

        var reader = await app.Person("reader");
        var page = await reader.Client.GetFromJsonAsync<JsonElement>($"/api/v1/audit-events?subjectId={roleId}", Ct);
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("role.created", row.GetProperty("action").GetString());
        Assert.Equal(admin.Id, row.GetProperty("actor").GetProperty("id").GetGuid());
        Assert.Equal("user", row.GetProperty("actor").GetProperty("type").GetString());
        Assert.True(row.GetProperty("steppedUp").GetBoolean());
        Assert.Equal(JsonValueKind.Object, row.GetProperty("after").ValueKind);

        var later = await reader.Client.GetFromJsonAsync<JsonElement>($"/api/v1/audit-events?subjectId={roleId}&from={DateTime.UtcNow.AddHours(1):O}", Ct);
        Assert.Equal(0, later.GetProperty("total").GetInt32());
    }

    /// <summary>Quality findings 2 and 16: the operator sees what waits, what was given up and each job's last runs, and hands a dead event back.</summary>
    [Fact]
    public async Task The_operator_sees_the_waiting_and_the_given_up_events_and_each_jobs_last_runs_and_hands_a_dead_event_back()
    {
        var admin = await app.Person("admin");
        await admin.StepUp();
        var key = $"r{Guid.NewGuid():N}"[..20];
        await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key, labels = new Dictionary<string, string> { ["en"] = "Desk lead" }, permissions = new[] { "library.read" } }, Ct);
        var roleId = await app.Db(db => db.TenantRoles.Where(r => r.Key == key).Select(r => r.Id).SingleAsync(Ct));
        var eventId = await app.Db(db => db.OutboxEvents.Where(e => e.Topic == "role.created" && e.AuditEvent.SubjectId == roleId).Select(e => e.Id).SingleAsync(Ct));
        var job = $"test.health.{Guid.NewGuid():N}"[..40];
        var failedAt = DateTime.UtcNow.AddMinutes(-5);
        await app.Db(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO outbox_cursor (id, name, updated, last_ok_at, last_error, last_error_at)
            VALUES ({Guid.CreateVersion7()}, {job}, {failedAt}, NULL, 'TimeoutException', {failedAt})
            """, Ct));

        // The bank's own admin does not hold system.health; the platform admin does.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.GetAsync("/api/v1/console/system-health", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.GetAsync("/api/v1/console/system-health/dead-events", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.PostAsync($"/api/v1/console/system-health/dead-events/{eventId}/retry", null, Ct)).StatusCode);

        var operatorOf = await app.Person("platform_admin");
        var health = await operatorOf.Client.GetFromJsonAsync<JsonElement>("/api/v1/console/system-health", Ct);
        Assert.True(health.GetProperty("outboxPending").GetInt32() >= 1);
        Assert.True(health.GetProperty("outboxOldestPendingAt").GetDateTime() <= DateTime.UtcNow);
        var deadBefore = health.GetProperty("outboxDead").GetInt32();
        var run = Assert.Single(health.GetProperty("jobs").EnumerateArray(), j => j.GetProperty("name").GetString() == job);
        Assert.Equal("TimeoutException", run.GetProperty("lastError").GetString());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("lastOkAt").ValueKind);
        Assert.Equal(failedAt, run.GetProperty("lastErrorAt").GetDateTime().ToUniversalTime(), TimeSpan.FromSeconds(1));

        // An event the worker is still trying is not dead, so there is nothing to hand back.
        Assert.Equal(HttpStatusCode.NotFound, (await operatorOf.Client.PostAsync($"/api/v1/console/system-health/dead-events/{eventId}/retry", null, Ct)).StatusCode);

        var cap = app.Services.GetRequiredService<ComplianceWatch.Platform.Settings>().OutboxMaxAttempts;
        await app.Db(db => db.Database.ExecuteSqlAsync(
            $"UPDATE outbox_event SET attempts = {cap}, last_error = 'NpgsqlException', next_attempt_at = now() + interval '1 day' WHERE id = {eventId}", Ct));
        health = await operatorOf.Client.GetFromJsonAsync<JsonElement>("/api/v1/console/system-health", Ct);
        Assert.True(health.GetProperty("outboxDead").GetInt32() > deadBefore);
        var dead = await operatorOf.Client.GetFromJsonAsync<JsonElement>("/api/v1/console/system-health/dead-events?limit=100", Ct);
        var row = Assert.Single(dead.GetProperty("items").EnumerateArray(), e => e.GetProperty("id").GetGuid() == eventId);
        Assert.Equal("role.created", row.GetProperty("topic").GetString());
        Assert.Equal(cap, row.GetProperty("attempts").GetInt32());
        Assert.Equal("NpgsqlException", row.GetProperty("lastError").GetString());
        Assert.False(row.TryGetProperty("payload", out _));

        Assert.Equal(HttpStatusCode.NoContent, (await operatorOf.Client.PostAsync($"/api/v1/console/system-health/dead-events/{eventId}/retry", null, Ct)).StatusCode);
        Assert.Equal(0, await app.Db(db => db.OutboxEvents.Where(e => e.Id == eventId).Select(e => e.Attempts).SingleAsync(Ct)));
        Assert.True(await app.Db(db => db.Database.SqlQuery<bool>($"SELECT next_attempt_at IS NULL AS \"Value\" FROM outbox_event WHERE id = {eventId}").SingleAsync(Ct)));
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "outbox_event.retried" && a.SubjectId == eventId, Ct));
        Assert.Equal(operatorOf.Id, audit.ActorId);
        dead = await operatorOf.Client.GetFromJsonAsync<JsonElement>("/api/v1/console/system-health/dead-events?limit=100", Ct);
        Assert.DoesNotContain(dead.GetProperty("items").EnumerateArray(), e => e.GetProperty("id").GetGuid() == eventId);
    }

    [Fact]
    public async Task AUD_S4_every_model_output_is_logged_with_its_review_state_for_ai_log_readers_only()
    {
        var id = Guid.CreateVersion7();
        const string Citations = "[{\"label\": \"Source\", \"url\": \"https://example.org\"}]";
        await app.Db(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO ai_generation (id, purpose, subject_type, model, model_version, model_metadata_reported_by_agent, prompt_template,
                prompt_hash, output, citations, status, input_tokens, output_tokens, stop_reason, cost_minor, feedback, feedback_note, created_at)
            VALUES ({id}, 'answer', '', 'gemini', '2.5', false, 'ask.v1', 'abc', 'An answer.', {Citations}::jsonb,
                'draft', 10, 20, 'end_turn', 0, '', '', now())
            """, Ct));
        var reader = await app.Person("reader");
        var refused = await reader.Client.GetAsync("/api/v1/ai-generations", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("ai_log.read", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("requiredPermission").GetString());

        var auditor = await app.Person("auditor");
        var page = await auditor.Client.GetFromJsonAsync<JsonElement>("/api/v1/ai-generations?purpose=answer&status=draft&limit=100", Ct);
        var row = Assert.Single(page.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetGuid() == id);
        Assert.Equal("draft", row.GetProperty("status").GetString());
        Assert.True(row.GetProperty("tenantScoped").GetBoolean());
        Assert.Equal("https://example.org", row.GetProperty("citations")[0].GetProperty("url").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("reviewedBy").ValueKind);
    }

    [Fact]
    public async Task AUD_S5_a_problem_report_names_no_text_in_the_audit_and_only_a_proposer_or_the_reporter_closes_it()
    {
        var instrument = await Instrument(app);
        var reporter = await app.Person("reader");
        var filed = await reporter.Client.PostAsJsonAsync("/api/v1/problem-reports",
            new { subjectType = "instrument", subjectId = instrument, description = "The date of entry into force is wrong.", versionNumber = 1, language = "en" }, Ct);
        Assert.Equal(HttpStatusCode.Created, filed.StatusCode);
        var reportId = (await filed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "library.problem_reported" && a.SubjectId == instrument, Ct));
        Assert.DoesNotContain("entry into force", audit.After + audit.Summary, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await reporter.Client.PostAsJsonAsync("/api/v1/problem-reports",
            new { subjectType = "instrument", subjectId = instrument, description = "  " }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reporter.Client.PostAsJsonAsync("/api/v1/problem-reports",
            new { subjectType = "obligation", subjectId = Guid.NewGuid(), description = "Wrong." }, Ct)).StatusCode);

        var other = await app.Person("owner");
        var theirs = await other.Client.GetFromJsonAsync<JsonElement>("/api/v1/problem-reports", Ct);
        Assert.DoesNotContain(theirs.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetGuid() == reportId);
        var denied = await other.Client.PatchAsJsonAsync($"/api/v1/problem-reports/{reportId}", new { status = "fixed", resolutionNote = "Done." }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("proposals.create", (await denied.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("requiredPermission").GetString());

        var officer = await app.Person("compliance_officer");
        var all = await officer.Client.GetFromJsonAsync<JsonElement>($"/api/v1/problem-reports?subjectId={instrument}", Ct);
        var row = Assert.Single(all.GetProperty("items").EnumerateArray());
        Assert.Equal("TST", row.GetProperty("subjectTitle").GetString());
        var closed = await officer.Client.PatchAsJsonAsync($"/api/v1/problem-reports/{reportId}", new { status = "fixed", resolutionNote = "Corrected by proposal." }, Ct);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal("Corrected by proposal.", (await closed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("resolutionNote").GetString());
        var again = await officer.Client.PatchAsJsonAsync($"/api/v1/problem-reports/{reportId}", new { status = "fixed", resolutionNote = "Again." }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("already_closed", (await again.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var closeAudit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "problem_report.closed" && a.SubjectId == reportId, Ct));
        Assert.DoesNotContain("Corrected", closeAudit.After + closeAudit.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACC_S11_and_ACC_S14_tenant_reach_needs_two_people_with_a_step_up_and_one_switches_it_off()
    {
        var first = await app.Person("admin");
        var second = await app.Person("admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await first.Client.PostAsync("/api/v1/tenant/reach/requests", null, Ct)).StatusCode);
        await first.StepUp();
        await second.StepUp();

        var requested = await first.Client.PostAsync("/api/v1/tenant/reach/requests", null, Ct);
        Assert.Equal(HttpStatusCode.Created, requested.StatusCode);
        var request = await requested.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var requestId = request.GetProperty("id").GetGuid();
        Assert.Equal("pending", request.GetProperty("status").GetString());
        var twice = await second.Client.PostAsync("/api/v1/tenant/reach/requests", null, Ct);
        Assert.Equal("request_pending", (await twice.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        var own = await first.Client.PostAsync($"/api/v1/tenant/reach/requests/{requestId}/approve", null, Ct);
        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);
        Assert.Equal("four_eyes_violation", (await own.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var counts = await second.Client.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        Assert.True(counts.GetProperty("counts").GetProperty("tenantReachRequests").GetInt32() >= 1);

        using var stale = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tenant/reach/requests/{requestId}/approve");
        Assert.Equal(HttpStatusCode.Conflict, (await second.Client.SendAsync(stale.WithIfMatch(5), Ct)).StatusCode);
        using var approve = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tenant/reach/requests/{requestId}/approve");
        var approved = await second.Client.SendAsync(approve.WithIfMatch(0), Ct);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal("approved", (await approved.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("status").GetString());
        var view = await first.Client.GetFromJsonAsync<JsonElement>("/api/v1/tenant/reach", Ct);
        Assert.True(view.GetProperty("enabled").GetBoolean());
        Assert.Equal(second.Id, view.GetProperty("changedBy").GetProperty("id").GetGuid());

        var off = await first.Client.PostAsync("/api/v1/tenant/reach/off", null, Ct);
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await off.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("enabled").GetBoolean());
        var offAgain = await first.Client.PostAsync("/api/v1/tenant/reach/off", null, Ct);
        Assert.Equal("invalid_transition", (await offAgain.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        var actions = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == requestId).Select(a => a.Action).ToListAsync(Ct));
        Assert.Equal(["tenant_reach.approved", "tenant_reach.requested"], actions.Order());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "tenant_reach.switched_off" && a.ActorId == first.Id && a.StepUpEventId != null, Ct)));
    }

    [Fact]
    public async Task ACC_S12_the_access_log_records_each_call_refused_ones_included_and_holds_no_typed_text()
    {
        var (client, machineId, entryId) = await ExtendedHost.AgentAccess(app, ["library:read"]);
        var refused = await client.GetAsync("/api/v1/audit-events?subjectType=member&q=a secret question&limit=5", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var admin = await app.Person("admin");
        var page = await admin.Client.GetFromJsonAsync<JsonElement>($"/api/v1/agent-access/{entryId}/calls", Ct);
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("listAuditEvents", row.GetProperty("tool").GetString());
        Assert.Equal(403, row.GetProperty("status").GetInt32());
        Assert.Equal(machineId, row.GetProperty("credential").GetProperty("id").GetGuid());
        Assert.Equal("member", row.GetProperty("filters").GetProperty("subjectType")[0].GetString());
        Assert.Equal(0, row.GetProperty("filters").GetProperty("q").GetArrayLength());
        Assert.False(row.GetProperty("filters").TryGetProperty("limit", out _));
        Assert.False(row.GetProperty("scope").GetProperty("narrowed").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.GetAsync($"/api/v1/agent-access/{Guid.NewGuid()}/calls", Ct)).StatusCode);
    }

    [Fact]
    public async Task ACC_S8_past_its_rate_a_credential_is_refused_and_the_first_refusal_reaches_the_security_log()
    {
        var (client, machineId, entryId) = await ExtendedHost.AgentAccess(app, ["library:read"]);
        await app.Db(async db =>
        {
            for (var i = 0; i < 60; i++)
                db.AgentAccessCalls.Add(new AgentAccessCall
                {
                    Id = Guid.CreateVersion7(), Tool = "listObligations", Filters = "{}", Scopes = ["library:read"], ScopeTerms = "{}",
                    Status = 200, At = DateTime.UtcNow, AgentAccessId = entryId, MachinePrincipalId = machineId,
                });
            return await db.SaveChangesAsync(Ct);
        });
        var limited = await client.GetAsync("/api/v1/audit-events", Ct);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.Equal("rate_limited", (await limited.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        await client.GetAsync("/api/v1/audit-events", Ct);
        Assert.Equal(1, await app.Db(db => db.LoginEvents.CountAsync(e => e.MachinePrincipalId == machineId && e.Event == "credential_rate_limited", Ct)));
        Assert.Equal(60, await app.Db(db => db.AgentAccessCalls.CountAsync(c => c.MachinePrincipalId == machineId, Ct)));
    }

    /// <summary>A library instrument, written through the seed door as a deploy's seed would be.</summary>
    internal static async Task<Guid> Instrument(TestApp app)
    {
        var id = Guid.CreateVersion7();
        var key = $"tst-{id:N}";
        await app.Db(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(Ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL cw.library_door = 'seed'", Ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO instrument (id, stable_key, short_name, official_ref, eli_uri, source_url, binding, in_force_from_precision,
                    in_force_to_precision, implements_note, status, created_origin, verified_origin, created_at, jurisdiction_id, level_id, regime_id)
                VALUES ({id}, {key}, 'TST', 'TST 2026:1', '', 'https://example.org', true, 'day', 'day', '', 'active', 'seed', 'seed', now(),
                    (SELECT id FROM jurisdiction ORDER BY id LIMIT 1), (SELECT id FROM instrument_level ORDER BY id LIMIT 1),
                    (SELECT id FROM taxonomy_term ORDER BY id LIMIT 1))
                """, Ct);
            await tx.CommitAsync(Ct);
            return true;
        });
        return id;
    }
}

/// <summary>
/// The app with two test-only additions: a workload identity signed in by X-Test-Machine (the
/// claims Entra ID puts on a client-credentials token), and an "inventory" json exporter so the
/// export job framework can be driven end to end before the inventory module registers its own.
/// </summary>
internal static class ExtendedHost
{
    private static WebApplicationFactory<Program>? factory;
    private static readonly Lock Gate = new();

    public static WebApplicationFactory<Program> For(TestApp app)
    {
        lock (Gate)
            return factory ??= app.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, MachineSignIn>(MachineSignIn.Name, _ => { });
                services.PostConfigure<PolicySchemeOptions>(EntraAuth.Smart, o =>
                {
                    var real = o.ForwardDefaultSelector!;
                    o.ForwardDefaultSelector = http => http.Request.Headers.ContainsKey(MachineSignIn.Header) ? MachineSignIn.Name : real(http);
                });
                services.AddScoped<IExporter, InventoryExporter>();
                services.AddScoped<IExporter, BrokenExporter>();
            }));
    }

    /// <summary>An agent access entry and its workload identity, signed in on the returned client.</summary>
    public static async Task<(HttpClient Client, Guid MachineId, Guid EntryId)> AgentAccess(TestApp app, string[] scopes, bool reach = false)
    {
        var owner = await app.Person("admin");
        var subject = Guid.NewGuid().ToString();
        var ids = await app.Db(async db =>
        {
            var team = await db.Teams.Where(t => t.Key == "compliance").Select(t => t.Id).SingleAsync();
            var entry = new Data.Entities.AgentAccess
            {
                Id = Guid.CreateVersion7(), Name = "Order routing agent", Purpose = "Reads obligations", TenantReach = reach, Active = true,
                CreatedAt = DateTime.UtcNow, Version = 1, CreatedById = owner.Id, OwnerTeamId = team,
            };
            var machine = new MachinePrincipal
            {
                Id = Guid.CreateVersion7(), Kind = "agent_access", Name = "order-routing", Issuer = "entra", Subject = subject, Scopes = [.. scopes],
                AgentAccessId = entry.Id, CreatedAt = DateTime.UtcNow,
            };
            db.AgentAccesses.Add(entry);
            db.MachinePrincipals.Add(machine);
            await db.SaveChangesAsync();
            return (machine.Id, entry.Id);
        });
        var client = For(app).CreateClient();
        client.DefaultRequestHeaders.Add(MachineSignIn.Header, subject);
        return (client, ids.Item1, ids.Item2);
    }
}

public sealed class MachineSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "test-machine";
    public const string Header = "X-Test-Machine";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identity = new ClaimsIdentity([new Claim("azp", Request.Headers[Header].ToString())], "Bearer");
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Name)));
    }
}

public sealed class InventoryExporter(AppDb db) : IExporter
{
    public string Kind => "inventory";
    public IReadOnlySet<string> Formats { get; } = new HashSet<string> { "json" };
    public Task Check(Caller caller, Guid? subjectId, CancellationToken ct) => Task.CompletedTask;

    public async Task<byte[]> Build(ExportJob job, CancellationToken ct) =>
        System.Text.Encoding.UTF8.GetBytes($"{{\"roles\": {await db.TenantRoles.CountAsync(ct)}}}");
}

/// <summary>A builder whose query fails in the database, as a bug or an outage would: the job must end failed.</summary>
public sealed class BrokenExporter(AppDb db) : IExporter
{
    public string Kind => "configuration";
    public IReadOnlySet<string> Formats { get; } = new HashSet<string> { "json" };
    public Task Check(Caller caller, Guid? subjectId, CancellationToken ct) => Task.CompletedTask;

    public async Task<byte[]> Build(ExportJob job, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT 1 / 0", ct);
        return [];
    }
}
