using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class SourceCheck
{
    public Guid Id { get; set; }

    public DateTime CheckedAt { get; set; }

    public string Status { get; set; } = null!;

    public int ItemsFound { get; set; }

    public string Error { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public string SubjectType { get; set; } = null!;

    public Guid? SubjectId { get; set; }

    public Guid SourceId { get; set; }

    public Guid? AgentRunId { get; set; }

    public virtual AgentRun? AgentRun { get; set; }

    public virtual Source Source { get; set; } = null!;
}
