using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class OutboxEvent
{
    public Guid Id { get; set; }

    public string Topic { get; set; } = null!;

    public string Payload { get; set; } = null!;

    public DateTime Created { get; set; }

    public DateTime? PublishedAt { get; set; }

    public int Attempts { get; set; }

    public string LastError { get; set; } = null!;

    public Guid AuditEventId { get; set; }

    public virtual AuditEvent AuditEvent { get; set; } = null!;
}
