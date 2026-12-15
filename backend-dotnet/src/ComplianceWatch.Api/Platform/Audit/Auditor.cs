using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Platform.Audit;

/// <summary>Tier-one kind: who did it.</summary>
public enum ActorType { User, Agent, System }

public sealed record Actor(ActorType Type, Guid? Id, string Label)
{
    public static Actor System(string label = "system") => new(ActorType.System, null, label);

    public string Kind => Type switch
    {
        ActorType.User => "user",
        ActorType.Agent => "agent",
        _ => "system",
    };
}

/// <summary>One audit event (AUD-01): who, what, on which record, the summary, and the values before and after.</summary>
public sealed record AuditEntry(
    string Action,
    string SubjectType,
    Guid? SubjectId,
    string SubjectTitle,
    string Summary,
    object? Before = null,
    object? After = null,
    string? Topic = null,
    object? Payload = null,
    Actor? Actor = null,
    Guid? StepUpEventId = null);

/// <summary>
/// `Record()`: the only way to write audit_event and outbox_event (AUD-01, AC-AUD1). Both rows
/// go in the transaction of the change they describe; the worker delivers the outbox row, so
/// no side effect exists without its audit row. The tables refuse update and delete by trigger.
/// </summary>
public sealed class Auditor(AppDb db, Caller caller, IHttpContextAccessor http, TimeProvider clock)
{
    public async Task<AuditEvent> Record(AuditEntry entry, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Record() must run inside the transaction of the write it records");
        var actor = entry.Actor ?? caller.Actor;
        var now = clock.GetUtcNow().UtcDateTime;
        var audit = new AuditEvent
        {
            Id = Guid.CreateVersion7(),
            ActorType = actor.Kind,
            ActorId = actor.Id,
            ActorLabel = Limit(actor.Label, 200),
            Action = entry.Action,
            SubjectType = entry.SubjectType,
            SubjectId = entry.SubjectId,
            SubjectTitle = Limit(entry.SubjectTitle, 500),
            Summary = Limit(entry.Summary, 1000),
            Before = Json(entry.Before),
            After = Json(entry.After),
            // Only a step-up a gate proved fresh for this request. The session keeps the id of
            // an old one, which says nothing about this write.
            StepUpEventId = entry.StepUpEventId ?? http.HttpContext?.Items[Gates.VerifiedStepUpItem] as Guid?,
            RequestId = http.HttpContext?.TraceIdentifier ?? "",
            Created = now,
        };
        db.AuditEvents.Add(audit);
        db.OutboxEvents.Add(new OutboxEvent
        {
            Id = Guid.CreateVersion7(),
            Topic = entry.Topic ?? entry.Action,
            Payload = Json(entry.Payload),
            Created = now,
            Attempts = 0,
            LastError = "",
            AuditEventId = audit.Id,
        });
        await db.SaveChangesAsync(ct);
        return audit;
    }

    private static string Json(object? value) => value is null ? "{}" : JsonSerializer.Serialize(value, JsonOptions.Api);
    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];
}
