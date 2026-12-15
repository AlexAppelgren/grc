using System.ComponentModel;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using P = ComplianceWatch.Platform.Auth.Permissions;

namespace ComplianceWatch.Modules.Governance;

[Description("What one scheduled job's runs did.")]
public sealed record SystemHealthJob(
    [property: Description("The job's name, at most 50 characters.")] string Name,
    [property: Description("When its last run started, whether it worked or failed. The next run is due one interval after this time.")] DateTime LastRunAt,
    [property: Description("When it last ran without an error, or null when it never has.")] DateTime? LastOkAt,
    [property: Description("The kind of its last error, a type name of at most 200 characters and never a message, or empty when it never failed. Compare lastErrorAt with lastOkAt to see whether it has recovered.")] string LastError,
    [property: Description("When it last failed, or null when it never has.")] DateTime? LastErrorAt);

[Description("The state of the background work: the events waiting for the worker and what each scheduled job's last runs did.")]
public sealed record SystemHealthOut(
    [property: Description("Events the worker has not delivered yet and will still try, 0 or more.")] int OutboxPending,
    [property: Description("When the oldest of those was written, or null when none waits.")] DateTime? OutboxOldestPendingAt,
    [property: Description("Events the worker gave up after OUTBOX_MAX_ATTEMPTS failed deliveries, 0 or more. Nothing tries them again until someone retries them.")] int OutboxDead,
    [property: Description("Every scheduled job that has run at least once, by name.")] IReadOnlyList<SystemHealthJob> Jobs);

[Description("One event the worker gave up. Its payload is never shown.")]
public sealed record DeadEventRow(
    [property: Description("The event's id.")] Guid Id,
    [property: Description("What the event was about, a fixed dotted key of at most 100 characters.")] string Topic,
    [property: Description("When it was written.")] DateTime CreatedAt,
    [property: Description("How many deliveries failed, 1 or more.")] int Attempts,
    [property: Description("The kind of the last error, a type name and never a message.")] string LastError);

[Description("One page of the events the worker gave up.")]
public sealed record DeadEventPage(
    [property: Description("The events on this page, oldest first.")] IReadOnlyList<DeadEventRow> Items,
    [property: Description("How many there are in all, 0 or more.")] int Total);

/// <summary>What the operator reads to see that the worker is working, and the retry of an event it gave up.</summary>
public sealed class SystemHealthLogic(AppDb db, Auditor auditor, Settings settings)
{
    public async Task<SystemHealthOut> Read(CancellationToken ct)
    {
        var waiting = db.OutboxEvents.Where(e => e.PublishedAt == null);
        var pending = waiting.Where(e => e.Attempts < settings.OutboxMaxAttempts);
        return new SystemHealthOut(await pending.CountAsync(ct), await pending.MinAsync(e => (DateTime?)e.Created, ct),
            await waiting.CountAsync(e => e.Attempts >= settings.OutboxMaxAttempts, ct),
            await db.Query<SystemHealthJob>(
                """
                SELECT name AS "Name", updated AS "LastRunAt", last_ok_at AS "LastOkAt", last_error AS "LastError", last_error_at AS "LastErrorAt"
                FROM outbox_cursor ORDER BY name
                """).ToListAsync(ct));
    }

    public async Task<DeadEventPage> Dead((int Limit, int Offset) page, CancellationToken ct)
    {
        var dead = db.OutboxEvents.Where(e => e.PublishedAt == null && e.Attempts >= settings.OutboxMaxAttempts);
        return new DeadEventPage(await dead.OrderBy(e => e.Created).ThenBy(e => e.Id).Skip(page.Offset).Take(page.Limit)
            .Select(e => new DeadEventRow(e.Id, e.Topic, e.Created, e.Attempts, e.LastError)).ToListAsync(ct), await dead.CountAsync(ct));
    }

    /// <summary>Gives a dead event its attempts back, so the worker delivers it again from the start.</summary>
    public async Task Retry(Guid eventId, CancellationToken ct)
    {
        var topic = await db.OutboxEvents.Where(e => e.Id == eventId).Select(e => e.Topic).FirstOrDefaultAsync(ct);
        var reset = await db.Execute(
            "UPDATE outbox_event SET attempts = 0, next_attempt_at = NULL WHERE id = @id AND published_at IS NULL AND attempts >= @max",
            ct, ("id", eventId), ("max", settings.OutboxMaxAttempts));
        if (reset == 0) throw Problems.NotFound();
        await auditor.Record(new AuditEntry("outbox_event.retried", "outbox_event", eventId, topic!,
            "An event the worker had given up was handed back to it.", After: new { topic }), ct);
    }

    public static void Map(RouteGroupBuilder api)
    {
        var health = api.MapGroup("/console/system-health");

        health.MapGet("", (SystemHealthLogic logic, CancellationToken ct) => logic.Read(ct))
            .RequirePermission(P.SystemHealth)
            .WithTags("Governance")
            .WithName("getSystemHealth")
            .WithSummary("See whether the background work is keeping up")
            .WithDescription("How many events wait for the worker and since when, how many it gave up after OUTBOX_MAX_ATTEMPTS failed deliveries, and for each scheduled job when it last ran, when it last worked and the kind of its last error. An error is named by its type, never by its message. It changes nothing. Errors: `permission_denied` (403) without `system.health`; `unauthenticated` (401) without a session.");

        health.MapGet("/dead-events", (int? limit, int? offset, SystemHealthLogic logic, Settings settings, CancellationToken ct) =>
                logic.Dead(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(P.SystemHealth)
            .WithTags("Governance")
            .WithName("listDeadEvents")
            .WithSummary("See the events the worker gave up")
            .WithDescription("Events that failed OUTBOX_MAX_ATTEMPTS deliveries, oldest first: the topic, when it was written, the attempts and the kind of the last error. The payload is never shown. It changes nothing. Errors: `permission_denied` (403) without `system.health`; `validation_error` (422) for a page out of range.");

        health.MapPost("/dead-events/{eventId:guid}/retry", async (Guid eventId, SystemHealthLogic logic, CancellationToken ct) =>
            {
                await logic.Retry(eventId, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(P.SystemHealth)
            .WithTags("Governance")
            .WithName("retryDeadEvent")
            .WithSummary("Hand an event the worker gave up back to it")
            .WithDescription("Gives the event its attempts back, so the worker delivers it again within seconds and, if it still fails, waits and retries as for a new event. Use it once the cause is fixed. Takes no body and answers 204. Audited as `outbox_event.retried`. Errors: `not_found` (404) for an event that does not exist, is delivered or is still being tried; `permission_denied` (403) without `system.health`.");
    }
}
