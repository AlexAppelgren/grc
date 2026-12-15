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

    private static Settings Production(string scannerHost = "") => new()
    {
        Environment = "production", DatabaseUrl = "", MigratorDatabaseUrl = "", AppBaseUrl = "https://compliance.seb.test", ScannerHost = scannerHost,
    };

    [Fact]
    public void In_production_the_worker_refuses_to_boot_without_a_scanner_and_no_other_process_needs_one()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Production().GuardProcess("worker"));
        Assert.Contains("SCANNER_HOST", refused.Message);
        Production(scannerHost: "127.0.0.1").GuardProcess("worker");
        // Only the worker has the ClamAV sidecar: the API stores a file and the worker scans it.
        foreach (var command in new[] { "api", "migrate", "file-library-baseline" }) Production().GuardProcess(command);
        // Local, test and E2E boots run on the mock scanner.
        (Production() with { Environment = "test" }).GuardProcess("worker");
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
