using ComplianceWatch.Platform.Auth;
using Npgsql;

namespace ComplianceWatch.Platform;

/// <summary>
/// /health/ answers 200 when the database and pgvector answer, and 503 naming the failing
/// component. It reads no row and needs no sign-in, so the load balancer and Cloud Run can
/// probe it. The worker's liveness is its own Cloud Run health check (docs/seb/SPEC.md 8).
///
/// /live/ answers 200 whenever the process answers at all, and touches nothing else. It is
/// what a liveness probe asks: restarting a container does not bring a database back, so a
/// database outage must not restart every instance at once. /health/ is for the startup
/// probe and for a person.
/// </summary>
public static class Health
{
    public sealed record HealthOut(string Status, IReadOnlyDictionary<string, string> Components, string Version);

    public static void MapHealth(this WebApplication app, Settings settings)
    {
        app.MapGet("/live/", () => Results.Json(new { status = "ok", version = settings.AppVersion }))
            .Ungated(UngatedReason.Public)
            .ExcludeFromDescription();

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
