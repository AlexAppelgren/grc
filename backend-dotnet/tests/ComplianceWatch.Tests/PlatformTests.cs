using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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
