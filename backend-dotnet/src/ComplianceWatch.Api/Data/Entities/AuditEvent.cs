using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AuditEvent
{
    public Guid Id { get; set; }

    public string ActorType { get; set; } = null!;

    public Guid? ActorId { get; set; }

    public string ActorLabel { get; set; } = null!;

    public string Action { get; set; } = null!;

    public string SubjectType { get; set; } = null!;

    public Guid? SubjectId { get; set; }

    public string SubjectTitle { get; set; } = null!;

    public string Summary { get; set; } = null!;

    public string Before { get; set; } = null!;

    public string After { get; set; } = null!;

    public Guid? StepUpEventId { get; set; }

    public string RequestId { get; set; } = null!;

    public DateTime Created { get; set; }

    public virtual ICollection<OutboxEvent> OutboxEvents { get; set; } = new List<OutboxEvent>();
}
