using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ComplianceWatch.Modules.Agents;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace ComplianceWatch.Tests;

/// <summary>The mechanics every module stands on: sign-in, gates, problems, audit and the database guards.</summary>
public sealed class PlatformTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Health_answers_ok_with_the_database_and_pgvector()
    {
        var response = await app.CreateClient().GetAsync("/health/", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("ok", body.GetProperty("components").GetProperty("pgvector").GetString());
    }

    [Fact]
    public async Task A_caller_without_a_session_gets_401_unauthenticated_as_a_problem()
    {
        var response = await app.CreateClient().GetAsync("/api/v1/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("unauthenticated", body.GetProperty("code").GetString());
    }

    private sealed class Throws : ComplianceWatch.Modules.Me.IMeCounter
    {
        public Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct) =>
            throw new InvalidOperationException("duplicate key (title)=(Board minutes for Q3)");
    }

    /// <summary>Writes each log line as production does, with the scopes around it.</summary>
    private sealed class CloudLines : ILoggerProvider, ISupportExternalScope, ILogger
    {
        private IExternalScopeProvider? scopes;
        public System.Collections.Concurrent.ConcurrentQueue<string> Written { get; } = new();
        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => scopes?.Push(state);
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Dispose() { }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var line = new StringWriter();
            new CloudLogFormatter().Write(new LogEntry<TState>(logLevel, "test", eventId, state, exception, formatter), scopes, line);
            Written.Enqueue(line.ToString());
        }
    }

    /// <summary>Quality finding 15: an unexpected error can be found by its request and its frames, and says nothing of the row it failed on.</summary>
    [Fact]
    public async Task An_unexpected_error_is_logged_with_its_request_id_and_stack_frames_and_never_its_message()
    {
        var lines = new CloudLines();
        await using var api = app.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.AddScoped<ComplianceWatch.Modules.Me.IMeCounter, Throws>();
            services.AddLogging(logging => logging.AddProvider(lines));
        }));
        var person = await app.Person("reader");
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, person.Id.ToString());
        var requestId = $"req-{Guid.NewGuid():N}";
        client.DefaultRequestHeaders.Add("X-Request-ID", requestId);

        var response = await client.GetAsync("/api/v1/me", Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal("internal_error", JsonElement.Parse(body).GetProperty("code").GetString());
        var line = Assert.Single(lines.Written.Select(l => JsonElement.Parse(l)), l => l.GetProperty("severity").GetString() == "ERROR");
        Assert.Equal(requestId, line.GetProperty("requestId").GetString());
        Assert.Contains("PlatformTests.Throws.Count", line.GetProperty("stack_trace").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Board minutes", string.Concat(lines.Written) + body, StringComparison.Ordinal);
    }

    /// <summary>A text the database refuses comes back inside its error. The database library's own lines must not carry it either.</summary>
    private sealed class Echoes(ComplianceWatch.Data.AppDb db) : ComplianceWatch.Modules.Me.IMeCounter
    {
        public async Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct)
        {
            var typed = "Board minutes for Q3";
            await db.Database.SqlQuery<Guid>($"SELECT CAST({typed} AS uuid) AS \"Value\"").SingleAsync(ct);
            return new Dictionary<string, int>();
        }
    }

    [Fact]
    public async Task A_database_error_that_echoes_what_a_person_typed_is_logged_without_that_text()
    {
        var lines = new CloudLines();
        await using var api = app.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            services.AddScoped<ComplianceWatch.Modules.Me.IMeCounter, Echoes>();
            services.AddLogging(logging => logging.AddProvider(lines));
        }));
        var person = await app.Person("reader");
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, person.Id.ToString());

        var response = await client.GetAsync("/api/v1/me", Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var errors = lines.Written.Select(l => JsonElement.Parse(l)).Where(l => l.GetProperty("severity").GetString() == "ERROR").ToList();
        // The app's own line names the error by its type; the failed command is there without its values.
        Assert.Contains(errors, l => l.TryGetProperty("error", out var type) && type.GetString() == "PostgresException" && l.TryGetProperty("stack_trace", out _));
        Assert.DoesNotContain("Board minutes", string.Concat(lines.Written) + await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    /// <summary>Frontend finding 5: an API answer is never kept by a browser or a proxy, whether it is a record, a refusal or nothing found.</summary>
    [Fact]
    public async Task Every_API_answer_says_no_store()
    {
        var person = await app.Person("reader");
        using var client = app.CreateClient();
        using var anonymous = await client.GetAsync("/api/v1/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("no-store", anonymous.Headers.CacheControl?.ToString());

        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, person.Id.ToString());
        using var me = await client.GetAsync("/api/v1/me", Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("no-store", me.Headers.CacheControl?.ToString());
        using var missing = await client.GetAsync($"/api/v1/obligations/{Guid.NewGuid()}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("no-store", missing.Headers.CacheControl?.ToString());
    }

    /// <summary>A NUL character in a caller's text, which PostgreSQL does not store, is a bad request and never an internal error; nothing is kept.</summary>
    [Fact]
    public async Task A_form_from_a_caller_nobody_knows_is_refused_before_it_is_read()
    {
        // A form is bound before its route's gate runs. Were this body read, it would answer as a broken form, not as a missing sign-in.
        using var broken = new StringContent("this is not a form");
        broken.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("multipart/form-data; boundary=upload");
        var response = await app.CreateClient().PostAsync($"/api/v1/changes/{Guid.NewGuid()}/evidence", broken, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthenticated", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Text_with_a_NUL_character_is_refused_as_a_bad_request()
    {
        var person = await app.Person("reader");
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, person.Id.ToString());
        var title = $"nul-{Guid.NewGuid():N}";

        using var write = await client.PostAsJsonAsync("/api/v1/feedback", new { categoryKey = "bug", title, description = "before\0after", pagePath = "/watch", appVersion = "1" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, write.StatusCode);
        Assert.Equal("bad_request", JsonElement.Parse(await write.Content.ReadAsStringAsync(Ct)).GetProperty("code").GetString());
        Assert.False(await app.Db(db => db.Feedbacks.AnyAsync(f => f.Title == title, Ct)));
    }

    /// <summary>Quality finding 24: stored JSON that does not parse is our error, never the caller's bad request.</summary>
    [Fact]
    public void A_JSON_error_that_did_not_come_from_reading_the_request_is_an_internal_error()
    {
        JsonException stored;
        try { throw new JsonException("'x' is an invalid start of a value in a stored column"); }
        catch (JsonException e) { stored = e; }

        var problem = Problems.From(stored);

        Assert.Equal(500, problem.Status);
        Assert.Equal("internal_error", problem.Code);
        Assert.DoesNotContain("stored column", problem.Detail, StringComparison.Ordinal);
    }

    /// <summary>Quality finding 34: a reminder or run hour the clocks skip when summer time starts runs an hour later, and fails nothing.</summary>
    [Fact]
    public void An_hour_the_clocks_skip_is_read_as_the_hour_after()
    {
        var stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var summerTimeStarts = new DateOnly(2027, 3, 28);

        Assert.Equal(new DateTime(2027, 3, 28, 1, 0, 0, DateTimeKind.Utc), LocalTime.ToUtc(summerTimeStarts, 2, stockholm));
        Assert.Equal(new DateTime(2027, 3, 28, 1, 0, 0, DateTimeKind.Utc), LocalTime.ToUtc(summerTimeStarts, 3, stockholm));
        Assert.Equal(new DateTime(2027, 3, 28, 0, 0, 0, DateTimeKind.Utc), LocalTime.ToUtc(summerTimeStarts, 1, stockholm));
        Assert.Equal(new DateTime(2027, 3, 27, 1, 0, 0, DateTimeKind.Utc), LocalTime.ToUtc(summerTimeStarts.AddDays(-1), 2, stockholm));
        Assert.Equal(LocalTime.ToUtc(summerTimeStarts, 2, stockholm), ComplianceWatch.Modules.Collab.Org.At(summerTimeStarts, 2, stockholm));
        Assert.Equal(LocalTime.ToUtc(summerTimeStarts, 2, stockholm), ComplianceWatch.Modules.Cases.CaseReminders.At(summerTimeStarts, 2, stockholm));
    }

    [Fact]
    public async Task Me_lists_the_permissions_of_the_roles_Entra_ID_assigned()
    {
        var officer = await app.Person("compliance_officer");
        var me = await officer.Client.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        var permissions = me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.Contains(Permissions.CasesTriage, permissions);
        Assert.Contains(Permissions.FeedbackCreate, permissions);
        Assert.DoesNotContain(Permissions.FeedbackManage, permissions);
        Assert.Equal("SEB", me.GetProperty("organisation").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, me.GetProperty("stepUpValidUntil").ValueKind);
    }

    [Fact]
    public async Task A_deactivated_person_is_unauthenticated_on_the_next_request()
    {
        var reader = await app.Person("reader");
        await app.Db(db => db.AppUsers.Where(u => u.Id == reader.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.DeactivatedAt, DateTime.UtcNow), Ct));
        var response = await reader.Client.GetAsync("/api/v1/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("test", false)]
    [InlineData("production", true)]
    public void A_test_identity_provider_in_place_of_Entra_ID_is_refused_outside_E2E_and_in_production(string environment, bool e2e)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CW_ENVIRONMENT"] = environment,
            ["E2E_MODE"] = e2e ? "1" : "0",
            ["ENTRA_TENANT_ID"] = "7c9e6679-7425-40de-944b-e07fc1f90ae7",
            ["ENTRA_AUTHORITY"] = "http://127.0.0.1:9000/entra",
        }).Build();
        var refused = Assert.Throws<InvalidOperationException>(() => Settings.Load(config));
        Assert.Contains("ENTRA_AUTHORITY", refused.Message);
    }

    private static Settings Production() => new()
    {
        Environment = "production", DatabaseUrl = "", MigratorDatabaseUrl = "", AppBaseUrl = "https://compliance.seb.test",
        ScannerHost = "127.0.0.1", SmtpHost = "smtp.seb.test", MailFrom = "compliance@seb.test", GcpProject = "seb-compliance",
    };

    /// <summary>Quality findings 1 and 27.</summary>
    [Fact]
    public void In_production_each_process_refuses_to_boot_without_what_only_it_needs()
    {
        Production().GuardProcess("worker");
        Production().GuardProcess("api");
        foreach (var (settings, name) in new[]
        {
            (Production() with { ScannerHost = "" }, "SCANNER_HOST"), (Production() with { SmtpHost = "" }, "SMTP_HOST"),
            (Production() with { MailFrom = "" }, "MAIL_FROM"), (Production() with { GcpProject = "" }, "GCP_PROJECT"),
        })
        {
            Assert.Contains(name, Assert.Throws<InvalidOperationException>(() => settings.GuardProcess("worker")).Message);
            // The jobs that migrate and file the baseline scan nothing, send no mail and call no model.
            foreach (var command in new[] { "migrate", "file-library-baseline" }) settings.GuardProcess(command);
            // Local, test and E2E boots run on the mock adapters.
            (settings with { Environment = "test" }).GuardProcess("worker");
        }
        // Only the worker has the ClamAV sidecar and sends mail: the API stores a file and the worker scans it.
        (Production() with { ScannerHost = "", SmtpHost = "", MailFrom = "" }).GuardProcess("api");
        Assert.Contains("GCP_PROJECT", Assert.Throws<InvalidOperationException>(() => (Production() with { GcpProject = "" }).GuardProcess("api")).Message);
    }

    /// <summary>Quality finding 18.</summary>
    [Fact]
    public void The_database_pool_is_as_large_as_its_setting_says_and_30_connections_when_nothing_is_set()
    {
        static int PoolOf(Dictionary<string, string?> config)
        {
            config["CW_ENVIRONMENT"] = "test";
            config["DATABASE_URL"] = "postgres://cw_app:secret@localhost:5432/compliance_watch";
            var services = new ServiceCollection().AddAppDb(Settings.Load(new ConfigurationBuilder().AddInMemoryCollection(config).Build()));
            using var provider = services.BuildServiceProvider();
            return new NpgsqlConnectionStringBuilder(provider.GetRequiredService<NpgsqlDataSource>().ConnectionString).MaxPoolSize;
        }

        Assert.Equal(30, PoolOf([]));
        Assert.Equal(12, PoolOf(new() { ["DB_POOL_MAX_SIZE"] = "12" }));
    }

    /// <summary>Quality finding 19: a database outage fails /health/ and leaves /live/ answering, so it restarts no container.</summary>
    [Fact]
    public async Task Liveness_answers_while_the_database_is_gone_and_health_names_it()
    {
        var name = $"cw_test_{Guid.NewGuid():N}";
        await using (var admin = new NpgsqlConnection(Database.ToConnectionString(TestApp.Admin)))
        {
            await admin.OpenAsync(Ct);
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await create.ExecuteNonQueryAsync(Ct);
        }
        await using var doomed = Database.DataSource($"postgres://cw_app:cw-app-dev-only@localhost:5432/{name}", iamAuth: false);
        await using var api = app.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(doomed)));
        using var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/live/", Ct)).StatusCode);

        await TestApp.DropDatabase(name);

        var health = await client.GetAsync("/health/", Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal("unreachable", (await health.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("components").GetProperty("database").GetString());
        var live = await client.GetAsync("/live/", Ct);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("ok", (await live.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_E2E_seed_refuses_to_run_without_E2E_MODE()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CW_ENVIRONMENT"] = "test" }).Build();
        await Assert.ThrowsAsync<InvalidOperationException>(() => ComplianceWatch.Seed.E2ESeed.Run(Settings.Load(config), TimeProvider.System, config));
    }

    [Fact]
    public void Without_a_test_identity_provider_the_authority_is_Entra_IDs_own_for_the_tenant()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CW_ENVIRONMENT"] = "test",
            ["ENTRA_TENANT_ID"] = "7c9e6679-7425-40de-944b-e07fc1f90ae7",
        }).Build();
        Assert.Equal("https://login.microsoftonline.com/7c9e6679-7425-40de-944b-e07fc1f90ae7/v2.0", Settings.Load(config).EntraAuthority);
    }

    [Fact]
    public async Task A_write_from_another_origin_is_refused()
    {
        var reader = await app.Person("reader");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback") { Content = JsonContent.Create(new { categoryKey = "idea", title = "x", description = "y" }) };
        request.Headers.Add("Origin", "https://evil.example");
        var response = await reader.Client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("origin_refused", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public void Every_api_route_carries_a_gate_or_a_reason_it_has_none()
    {
        var sources = app.Services.GetRequiredService<IEnumerable<EndpointDataSource>>();
        var routes = sources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/", StringComparison.Ordinal) == true && !e.RoutePattern.RawText.EndsWith("openapi.json", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(routes);
        var ungated = routes.Where(e => e.Metadata.GetMetadata<GateMetadata>() is null).Select(e => e.RoutePattern.RawText).ToList();
        Assert.Empty(ungated);
    }

    [Fact]
    public void A_step_up_older_than_the_window_is_refused_with_the_address_that_performs_it()
    {
        var http = Context(new Caller { Kind = CallerKind.Person, UserId = Guid.NewGuid(), StepUpEventId = Guid.NewGuid(), StepUpAt = DateTimeOffset.UtcNow.AddMinutes(-6) });
        var problem = Assert.Throws<ProblemException>(() => Gates.EnforceStepUp(http));
        Assert.Equal("step_up_required", problem.Code);
        Assert.Equal("/api/v1/auth/step-up", problem.StepUpUrl);
    }

    [Fact]
    public void A_fresh_step_up_passes_and_a_person_token_never_steps_up()
    {
        var id = Guid.NewGuid();
        Assert.Equal(id, Gates.EnforceStepUp(Context(new Caller { Kind = CallerKind.Person, UserId = Guid.NewGuid(), StepUpEventId = id, StepUpAt = DateTimeOffset.UtcNow })));
        Assert.Throws<ProblemException>(() => Gates.EnforceStepUp(Context(new Caller { Kind = CallerKind.PersonToken, UserId = Guid.NewGuid(), StepUpEventId = id, StepUpAt = DateTimeOffset.UtcNow })));
    }

    [Fact]
    public async Task The_audit_ledger_refuses_update_and_delete_from_the_app_role()
    {
        var reader = await app.Person("reader");
        var sent = await reader.Client.PostAsJsonAsync("/api/v1/feedback", new { categoryKey = "idea", title = "Ledger", description = "Ledger check" }, Ct);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        await using var conn = new NpgsqlConnection(Database.ToConnectionString(app.AppUrl));
        await conn.OpenAsync(Ct);
        await using var update = new NpgsqlCommand("UPDATE audit_event SET summary = 'x'", conn);
        await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Ct));
        await using var delete = new NpgsqlCommand("DELETE FROM audit_event", conn);
        await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync(Ct));
    }

    [Fact]
    public async Task The_library_refuses_a_write_that_came_through_no_door()
    {
        await using var conn = new NpgsqlConnection(Database.ToConnectionString(app.AppUrl));
        await conn.OpenAsync(Ct);
        await using var update = new NpgsqlCommand("UPDATE jurisdiction SET sort_order = sort_order", conn);
        var error = await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Ct));
        Assert.Contains("library", error.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_seed_door_shuts_again_after_an_agent_definition_is_saved()
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ComplianceWatch.Data.AppDb>();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        await scope.ServiceProvider.GetRequiredService<DefinitionsLogic>().UpdateSettings("watch-sweeper", new PlatformAgentSettingsInput("weekly", ["se"], null), Ct);
        // The same transaction, after the definition went through the door: the library is shut again.
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE jurisdiction SET sort_order = sort_order", Ct));
        Assert.Contains("library", error.MessageText, StringComparison.OrdinalIgnoreCase);
        await tx.RollbackAsync(Ct);
    }

    [Fact]
    public async Task An_audit_row_names_a_step_up_only_when_a_gate_proved_it_fresh_for_that_request()
    {
        var admin = await app.Person("admin");
        var member = await app.Person("reader");
        Task<Guid?> Stamp(string action) => app.Db(db => db.AuditEvents.Where(a => a.Action == action && a.ActorId == admin.Id).OrderByDescending(a => a.Id).Select(a => a.StepUpEventId).FirstAsync(Ct));

        // The session still names a step-up of half an hour ago. It says nothing about this write.
        await admin.StepUp(TimeSpan.FromMinutes(30));
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { title = "Analyst" }, Ct)).StatusCode);
        Assert.Null(await Stamp("member.updated"));
        // Nor does a fresh one, on a write no gate asked it for.
        var fresh = await admin.StepUp();
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.PatchAsJsonAsync($"/api/v1/tenant/members/{member.Id}", new { title = "Lead" }, Ct)).StatusCode);
        Assert.Null(await Stamp("member.updated"));
        var created = await admin.Client.PostAsJsonAsync("/api/v1/tenant/roles",
            new { key = $"r{Guid.NewGuid():N}"[..20], labels = new Dictionary<string, string> { ["en"] = "Desk" }, permissions = new[] { "library.read" } }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(fresh, await Stamp("role.created"));
    }

    [Theory]
    [InlineData("https://accounts.google.com")]
    [InlineData("https://login.microsoftonline.com/7c9e6679-7425-40de-944b-e07fc1f90ae7/v2.0")]
    [InlineData(null)]
    public async Task A_bearer_token_whose_issuer_is_not_set_up_here_names_nobody(string? issuer)
    {
        static string Part(string json) => Base64UrlEncoder.Encode(json);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new("Bearer", issuer is null ? "not-a-token" : $"{Part("{\"alg\":\"none\"}")}.{Part($"{{\"iss\":\"{issuer}\"}}")}.x");
        var response = await app.CreateClient().SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthenticated", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_Entra_ID_token_is_for_the_API_and_one_issued_to_the_sign_in_client_alone_is_refused()
    {
        const string Tenant = "7c9e6679-7425-40de-944b-e07fc1f90ae7", Api = "0b9a3f0e-0f7c-4c58-9f0d-6c6f6a0f2a11", Web = "5d2f1c7a-1111-4b6e-8a55-2f0f3f8f9c02";
        var settings = new Settings
        {
            Environment = "test", DatabaseUrl = "", MigratorDatabaseUrl = "", AppBaseUrl = "https://cw.example",
            EntraTenantId = Tenant, EntraClientId = Web, EntraApiAudience = $"api://{Api}",
        };
        Assert.Equal([$"api://{Api}", Api], EntraAuth.ApiAudiences(settings));
        Assert.Equal(["https://cw.example/api"], EntraAuth.ApiAudiences(settings with { EntraApiAudience = "https://cw.example/api" }));

        // The bearer scheme as the app sets it up, checked with a key of our own in place of Entra ID's.
        await using var services = new ServiceCollection().AddLogging().AddSingleton(settings).AddSingleton(TimeProvider.System)
            .AddHttpContextAccessor().AddEntraAuth(settings).BuildServiceProvider();
        var parameters = services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(EntraAuth.EntraBearer).TokenValidationParameters.Clone();
        var key = new SymmetricSecurityKey(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        parameters.IssuerSigningKey = key;
        var handler = new JsonWebTokenHandler();
        async Task<bool> Accepted(string audience) => (await handler.ValidateTokenAsync(handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.EntraAuthority, Audience = audience, Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        }), parameters)).IsValid;
        Assert.True(await Accepted($"api://{Api}")); // a v1.0 token names the Application ID URI
        Assert.True(await Accepted(Api));            // a v2.0 token names the API's client id
        Assert.False(await Accepted(Web));           // a token for the sign-in client is not a token for the API
        Assert.False(await Accepted("api://another-api"));
    }

    [Fact]
    public async Task A_JSON_body_over_the_limit_is_refused_before_anybody_is_asked_who_they_are()
    {
        static StringContent Json(int bytes) => new("{\"description\":\"" + new string('x', bytes) + "\"}", Encoding.UTF8, "application/json");
        var anonymous = app.CreateClient();
        var refused = await anonymous.PostAsync("/api/v1/feedback", Json(2 * 1024 * 1024), Ct);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        Assert.Equal("payload_too_large", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        // Under the limit the request goes on to the next question: who is asking.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/v1/feedback", Json(1024 * 1024), Ct)).StatusCode);
        var reader = await app.Person("reader");
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await reader.Client.PostAsync("/api/v1/feedback", Json(2 * 1024 * 1024), Ct)).StatusCode);
        // A form carries a file and keeps the limit of its own route.
        using var form = new MultipartFormDataContent { { new ByteArrayContent(new byte[3 * 1024 * 1024]), "file", "evidence.pdf" } };
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/api/v1/changes/{Guid.NewGuid()}/evidence", form, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_body_sent_without_a_length_is_cut_off_at_the_limit_by_the_server()
    {
        using var host = app.WithWebHostBuilder(_ => { });
        host.UseKestrel(0);
        host.StartServer();
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/feedback") { Content = new StreamContent(new MemoryStream(Encoding.ASCII.GetBytes("{\"description\":\"" + new string('x', 3 * 1024 * 1024) + "\"}"))) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.TransferEncodingChunked = true;
        var reader = await app.Person("reader");
        request.Headers.Add(TestSignIn.UserHeader, reader.Id.ToString());
        var refused = await client.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        Assert.Equal("payload_too_large", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public void The_body_limit_is_a_setting()
    {
        Assert.Equal(2 * 1024 * 1024, Load().RequestBodyMaxBytes);
        Assert.Equal(65536, Load(("REQUEST_BODY_MAX_BYTES", "65536")).RequestBodyMaxBytes);
        Assert.Throws<InvalidOperationException>(() => Load(("REQUEST_BODY_MAX_BYTES", "1")));
    }

    private static Settings Load(params (string Key, string Value)[] values) => Settings.Load(new ConfigurationBuilder()
        .AddInMemoryCollection(values.Append((Key: "CW_ENVIRONMENT", Value: "test")).ToDictionary(v => v.Key, v => (string?)v.Value)).Build());

    [Fact]
    public void The_proxy_ranges_are_a_setting()
    {
        Assert.Empty(Load().ForwardedTrustedNetworks);
        var networks = Load(("FORWARDED_TRUSTED_NETWORKS", "10.20.4.0/23, 35.191.0.0/16")).ForwardedTrustedNetworks;
        Assert.Equal([System.Net.IPNetwork.Parse("10.20.4.0/23"), System.Net.IPNetwork.Parse("35.191.0.0/16")], networks);
        Assert.Throws<FormatException>(() => Load(("FORWARDED_TRUSTED_NETWORKS", "everything")));
    }

    [Fact]
    public async Task Forwarded_headers_count_only_from_a_proxy_in_the_trusted_ranges_once_they_are_set()
    {
        using var behindProxy = BehindProxy("10.20.4.0/23");
        // The load balancer's own hops are walked past; what a caller wrote before them is not believed.
        Assert.Equal("203.0.113.9", await SeenFrom(behindProxy, peer: "10.20.4.7", forwardedFor: "1.2.3.4, 203.0.113.9, 10.20.4.9"));
        // A peer outside the ranges names itself and nobody else.
        Assert.Equal("198.51.100.4", await SeenFrom(behindProxy, peer: "198.51.100.4", forwardedFor: "203.0.113.9"));

        // Without the setting the nearest hop is believed from any peer, as Cloud Run needs out of the box.
        using var open = BehindProxy();
        Assert.Equal("203.0.113.9", await SeenFrom(open, peer: "198.51.100.4", forwardedFor: "1.2.3.4, 203.0.113.9"));
    }

    private WebApplicationFactory<Program> BehindProxy(params string[] trusted) => app.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
    {
        var settings = (Settings)services.Last(d => d.ServiceType == typeof(Settings)).ImplementationInstance!;
        services.AddSingleton(settings with { ForwardedTrustedNetworks = [.. trusted.Select(System.Net.IPNetwork.Parse)] });
        services.AddSingleton<IStartupFilter, PeerAddress>();
    }));

    /// <summary>The address the security log kept for a request that came from <paramref name="peer"/> carrying X-Forwarded-For.</summary>
    private async Task<string?> SeenFrom(WebApplicationFactory<Program> host, string peer, string forwardedFor)
    {
        var person = await app.Person("reader");
        await person.StepUp();
        var session = await app.Db(db => db.UserSessions.Where(s => s.UserId == person.Id).Select(s => s.Id).SingleAsync(Ct));
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/auth/sessions/{session}");
        request.Headers.Add(TestSignIn.UserHeader, person.Id.ToString());
        request.Headers.Add(PeerAddress.Header, peer);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        Assert.Equal(HttpStatusCode.NoContent, (await host.CreateClient().SendAsync(request, Ct)).StatusCode);
        return (await app.Db(db => db.LoginEvents.Where(e => e.UserId == person.Id && e.Event == "session_revoked").Select(e => e.Ip).SingleAsync(Ct)))?.ToString();
    }

    /// <summary>The test server has no network peer, so a test names one.</summary>
    private sealed class PeerAddress : IStartupFilter
    {
        public const string Header = "X-Test-Peer";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => builder =>
        {
            builder.Use((http, following) =>
            {
                if (IPAddress.TryParse(http.Request.Headers[Header].ToString(), out var peer)) http.Connection.RemoteIpAddress = peer;
                return following(http);
            });
            next(builder);
        };
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", true)]
    public async Task Mail_goes_to_a_relay_without_STARTTLS_only_outside_production(string environment, bool sent)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var relay = Relay(listener);
        var settings = new Settings
        {
            Environment = "test", DatabaseUrl = "", MigratorDatabaseUrl = "", AppBaseUrl = "https://cw.example",
            SmtpHost = "127.0.0.1", SmtpPort = ((IPEndPoint)listener.LocalEndpoint).Port, MailFrom = "compliance-watch@seb.test",
        };
        var mailer = new SmtpMailer(settings, new HostingEnvironment { EnvironmentName = environment });
        var message = new MailMessage("asta.berg@seb.test", "A case waits for you", "Open Compliance Watch.");
        if (sent) await mailer.Send(message, Ct);
        else await Assert.ThrowsAsync<NotSupportedException>(() => mailer.Send(message, Ct));
        var commands = await relay;
        Assert.Equal(sent, commands.Contains("DATA"));
        Assert.Equal(sent, commands.Contains("MAIL"));
        Assert.DoesNotContain("STARTTLS", commands);
    }

    /// <summary>A relay that speaks plain SMTP and offers no STARTTLS. Answers the commands it was sent.</summary>
    private static async Task<List<string>> Relay(TcpListener listener)
    {
        var commands = new List<string>();
        using var client = await listener.AcceptTcpClientAsync(Ct);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 relay.test ESMTP");
        var inData = false;
        while (await reader.ReadLineAsync(Ct) is { } line)
        {
            if (inData)
            {
                if (line != ".") continue;
                inData = false;
                await writer.WriteLineAsync("250 queued");
                continue;
            }
            var command = line.Split(' ', ':')[0].ToUpperInvariant();
            commands.Add(command);
            if (command == "EHLO") await writer.WriteAsync("250-relay.test\r\n250 SIZE 1000000\r\n");
            else if (command == "DATA") { inData = true; await writer.WriteLineAsync("354 go on"); }
            else if (command == "QUIT") { await writer.WriteLineAsync("221 bye"); break; }
            else await writer.WriteLineAsync("250 ok");
        }
        return commands;
    }

    [Fact]
    public async Task The_app_refuses_to_boot_on_the_migrator_role()
    {
        await using var dataSource = Database.DataSource(app.MigratorUrl, iamAuth: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => DbRoleGuard.Check(dataSource, Ct));
        await using var appSource = Database.DataSource(app.AppUrl, iamAuth: false);
        await DbRoleGuard.Check(appSource, Ct);
    }

    private DefaultHttpContext Context(Caller caller)
    {
        var http = new DefaultHttpContext { RequestServices = app.Services };
        http.Items[typeof(Caller)] = caller;
        return http;
    }
}
