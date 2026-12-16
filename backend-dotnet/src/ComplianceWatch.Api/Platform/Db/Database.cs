using ComplianceWatch.Data;
using Google.Apis.Auth.OAuth2;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using Npgsql;

namespace ComplianceWatch.Platform.Db;

public static class Database
{
    /// <summary>postgres://user:password@host:port/name (the form the runbooks use) as an Npgsql connection string.</summary>
    public static string ToConnectionString(string url)
    {
        if (!url.StartsWith("postgres", StringComparison.Ordinal)) return url;
        var uri = new Uri(url);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            // JIT off: the planner's cost estimate for hybrid search makes JIT compile dominate (NFR-02).
            Options = "-c jit=off",
        };
        if (userInfo.Length > 1) builder.Password = Uri.UnescapeDataString(userInfo[1]);
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv[0] == "host") builder.Host = Uri.UnescapeDataString(kv[1]); // a Cloud SQL unix socket directory
        }
        return builder.ConnectionString;
    }

    /// <summary>A pool of at most <paramref name="maxPoolSize"/> connections, or of the driver's own size when none is given.</summary>
    public static NpgsqlDataSource DataSource(string url, bool iamAuth, string serverCa = "", int? maxPoolSize = null)
    {
        var builder = new NpgsqlDataSourceBuilder(ToConnectionString(url));
        if (maxPoolSize is { } size) builder.ConnectionStringBuilder.MaxPoolSize = size;
        builder.UseVector();
        if (serverCa.Length > 0)
        {
            // Cloud SQL's per-instance CA: verifying the CA also verifies the server, and the
            // certificate names no address to check on a private IP, so VerifyCA, not VerifyFull.
            // The PEM may hold the current and the next CA while a rotation is under way.
            var roots = new X509Certificate2Collection();
            roots.ImportFromPem(serverCa);
            builder.ConnectionStringBuilder.SslMode = SslMode.VerifyCA;
            builder.UseRootCertificates(roots);
        }
        if (iamAuth)
        {
            // Cloud SQL IAM database authentication: no stored password; the service
            // account's access token is the password and is refreshed before it expires.
            builder.UsePeriodicPasswordProvider(
                async (_, ct) =>
                {
                    var credential = (await GoogleCredential.GetApplicationDefaultAsync(ct))
                        .CreateScoped("https://www.googleapis.com/auth/sqlservice.login");
                    return await ((ITokenAccess)credential).GetAccessTokenForRequestAsync(cancellationToken: ct);
                },
                TimeSpan.FromMinutes(45),
                TimeSpan.FromSeconds(10));
        }
        return builder.Build();
    }

    public static IServiceCollection AddAppDb(this IServiceCollection services, Settings settings)
    {
        var dataSource = DataSource(settings.DatabaseUrl, settings.DbIamAuth, settings.DbServerCa, settings.DbPoolMaxSize);
        services.AddSingleton(dataSource);
        services.AddDbContext<AppDb>(options => options
            .UseNpgsql(dataSource, npgsql => npgsql.UseVector())
            // These three events put the database's own error text into the log line, and that text
            // can echo what a person typed (a value that does not parse, for one). The error still
            // reaches the API's and the worker's own line, which names its type and frames only.
            .ConfigureWarnings(w => w.Ignore(CoreEventId.SaveChangesFailed, CoreEventId.QueryIterationFailed, CoreEventId.OptimisticConcurrencyException))
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        return services;
    }

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction. Every write and its audit row commit
    /// together or not at all (AC-AUD1). Joins a transaction that is already open.
    /// </summary>
    public static async Task<T> InTransaction<T>(this AppDb db, Func<Task<T>> work, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is not null) return await work();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var result = await work();
        await tx.CommitAsync(ct);
        return result;
    }

    public static Task InTransaction(this AppDb db, Func<Task> work, CancellationToken ct = default) =>
        db.InTransaction(async () => { await work(); return true; }, ct);
}
