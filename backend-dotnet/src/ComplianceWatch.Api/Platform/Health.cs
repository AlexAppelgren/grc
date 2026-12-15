using ComplianceWatch.Platform.Auth;
using Npgsql;

namespace ComplianceWatch.Platform;

/// <summary>
/// /health/ answers 200 when the database and pgvector answer, and 503 naming the failing
/// component. It reads no row and needs no sign-in, so the load balancer and Cloud Run can
/// probe it. The worker's liveness is its own Cloud Run health check (docs/seb/SPEC.md 8).
/// </summary>
public static class Health
{
    public sealed record HealthOut(string Status, IReadOnlyDictionary<string, string> Components, string Version);

    public static void MapHealth(this WebApplication app, Settings settings)
    {
        app.MapGet("/health/", async (NpgsqlDataSource db, CancellationToken ct) =>
            {
                var components = new Dictionary<string, string>();
                try
                {
                    await using var cmd = db.CreateCommand("SELECT extversion FROM pg_extension WHERE extname = 'vector'");
                    var vector = await cmd.ExecuteScalarAsync(ct);
                    components["database"] = "ok";
                    components["pgvector"] = vector is null ? "missing" : "ok";
                }
                catch (NpgsqlException)
                {
                    components["database"] = "unreachable";
                }
                var ok = components.Values.All(v => v == "ok");
                return Results.Json(new HealthOut(ok ? "ok" : "failing", components, settings.AppVersion), statusCode: ok ? 200 : 503);
            })
            .Ungated(UngatedReason.Public)
            .ExcludeFromDescription();
    }
}
