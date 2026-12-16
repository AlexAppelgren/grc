using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

[assembly: AssemblyFixture(typeof(ComplianceWatch.Tests.TestApp))]

namespace ComplianceWatch.Tests;

/// <summary>
/// The real app on a throwaway PostgreSQL database built from db/migrations, as cw_app, on the
/// mock adapters. There is no SQLite path and no mocked database (CLAUDE.md section 5).
/// People are signed in by the test scheme below, which builds the same claims the Entra ID
/// sign-in stores in a session; it exists only in this test assembly. Each test makes its own
/// people and records, so tests share one database and run in parallel.
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Admin = "postgres://postgres:postgres-dev-only@localhost:5432/postgres";
    public string DatabaseName { get; } = $"cw_test_{Guid.NewGuid():N}";
    public string AppUrl => $"postgres://cw_app:cw-app-dev-only@localhost:5432/{DatabaseName}";
    public string MigratorUrl => $"postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/{DatabaseName}";

    /// <summary>Creates a database of the given name and migrates it, as the shared one is made.</summary>
    public static async Task CreateDatabase(string name)
    {
        await using (var admin = new NpgsqlConnection(Database.ToConnectionString(Environment.GetEnvironmentVariable("TEST_ADMIN_DATABASE_URL") ?? Admin)))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE {name} OWNER cw_migrator", admin);
            await create.ExecuteNonQueryAsync();
        }
        await using (var owner = new NpgsqlConnection(Database.ToConnectionString($"postgres://postgres:postgres-dev-only@localhost:5432/{name}")))
        {
            await owner.OpenAsync();
            await using var schema = new NpgsqlCommand("ALTER SCHEMA public OWNER TO cw_migrator", owner);
            await schema.ExecuteNonQueryAsync();
        }
        await Migrator.Migrate($"postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/{name}", iamAuth: false, directory: Path.Combine(AppContext.BaseDirectory, "db", "migrations"));
    }

    /// <summary>Drops a database this assembly created.</summary>
    public static async Task DropDatabase(string name)
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(Database.ToConnectionString(Admin));
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    public async ValueTask InitializeAsync()
    {
        await CreateDatabase(DatabaseName);
        Environment.SetEnvironmentVariable("CW_ENVIRONMENT", "test");
        Environment.SetEnvironmentVariable("DATABASE_URL", AppUrl);
        Environment.SetEnvironmentVariable("MIGRATOR_DATABASE_URL", MigratorUrl);
        Environment.SetEnvironmentVariable("MOCK_ADAPTERS", "true");
        Environment.SetEnvironmentVariable("APP_BASE_URL", "http://localhost:3000");
        Environment.SetEnvironmentVariable("FEEDBACK_PER_HOUR", "5");
        // Every test class shares this one process, where production spreads the same load over many.
        Environment.SetEnvironmentVariable("DB_POOL_MAX_SIZE", "100");
    }

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await DropDatabase(DatabaseName);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            // A first row read with no order and no filter is a row chosen by chance; a test fails on it.
            services.ConfigureDbContext<AppDb>(o => o.ConfigureWarnings(w => w.Throw(CoreEventId.FirstWithoutOrderByAndFilterWarning)));
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestSignIn>(TestSignIn.Name, _ => { });
            services.PostConfigure<PolicySchemeOptions>(EntraAuth.Smart, o =>
            {
                var real = o.ForwardDefaultSelector!;
                o.ForwardDefaultSelector = http => http.Request.Headers.ContainsKey(TestSignIn.UserHeader) ? TestSignIn.Name : real(http);
            });
        });

    /// <summary>A database context on its own scope, for arranging rows and asserting on them.</summary>
    public async Task<T> Db<T>(Func<AppDb, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    /// <summary>A person holding the named system roles, signed in on the returned client.</summary>
    public async Task<Person> Person(params string[] roleKeys)
    {
        var id = Guid.CreateVersion7();
        await Db(async db =>
        {
            var now = DateTime.UtcNow;
            db.AppUsers.Add(new AppUser { Id = id, Email = $"{id:N}@seb.test", Name = $"Person {id.ToString()[..8]}", Status = "active", CreatedAt = now, EntraOid = Guid.NewGuid() });
            var membership = new Membership { Id = Guid.CreateVersion7(), UserId = id, Title = "", NotificationPrefs = "{}", CreatedAt = now };
            db.Memberships.Add(membership);
            foreach (var role in await db.TenantRoles.Where(r => roleKeys.Contains(r.Key)).ToListAsync())
                db.MembershipRoles.Add(new MembershipRole { Id = Guid.CreateVersion7(), MembershipId = membership.Id, RoleId = role.Id, CreatedAt = now });
            foreach (var role in await db.PlatformRoles.Where(r => roleKeys.Contains(r.Key)).ToListAsync())
                db.PlatformRoleAssignments.Add(new PlatformRoleAssignment { Id = Guid.CreateVersion7(), UserId = id, RoleId = role.Id, CreatedAt = now });
            await db.SaveChangesAsync();
            return true;
        });
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, id.ToString());
        return new Person(id, client, this);
    }
}

public sealed record Person(Guid Id, HttpClient Client, TestApp App)
{
    /// <summary>Records a step-up Entra ID completed now, and sends it with every request of this client.</summary>
    public async Task<Guid> StepUp(TimeSpan? age = null)
    {
        var sessionId = await App.Db(async db =>
        {
            var session = new UserSession
            {
                Id = Guid.CreateVersion7(), UserId = Id, Ticket = [0], CreatedAt = DateTime.UtcNow, LastSeenAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddHours(1), RevokedReason = "", UserAgent = "test",
            };
            db.UserSessions.Add(session);
            await db.SaveChangesAsync();
            return session.Id;
        });
        var at = DateTimeOffset.UtcNow - (age ?? TimeSpan.Zero);
        var stepUpId = await App.Db(async db =>
        {
            var row = new StepUpEvent { Id = Guid.CreateVersion7(), UserId = Id, SessionId = sessionId, Acrs = "c1", AuthTime = at.UtcDateTime, Created = DateTime.UtcNow };
            db.StepUpEvents.Add(row);
            await db.SaveChangesAsync();
            return row.Id;
        });
        Client.DefaultRequestHeaders.Remove(TestSignIn.StepUpHeader);
        Client.DefaultRequestHeaders.Add(TestSignIn.StepUpHeader, $"{stepUpId}|{at.ToUnixTimeSeconds()}");
        return stepUpId;
    }
}

/// <summary>Builds the session claims for the person named in X-Test-User. Test assembly only.</summary>
public sealed class TestSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "test";
    public const string UserHeader = "X-Test-User";
    public const string StepUpHeader = "X-Test-StepUp";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new List<Claim>
        {
            new(SessionStore.UserIdClaim, Request.Headers[UserHeader].ToString()),
            new(SessionStore.SessionIdClaim, Guid.Empty.ToString()),
        };
        if (Request.Headers[StepUpHeader].ToString().Split('|') is [var id, var at])
        {
            claims.Add(new Claim(SessionStore.StepUpIdClaim, id));
            claims.Add(new Claim(SessionStore.StepUpAtClaim, at));
        }
        var identity = new ClaimsIdentity(claims, EntraAuth.Cookie);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Name)));
    }
}

public static class HttpExtensions
{
    public static HttpRequestMessage WithIfMatch(this HttpRequestMessage request, int version)
    {
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        return request;
    }
}
