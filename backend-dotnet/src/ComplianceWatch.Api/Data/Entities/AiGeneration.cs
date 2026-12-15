using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AiGeneration
{
    public Guid Id { get; set; }

    public string Purpose { get; set; } = null!;

    public string SubjectType { get; set; } = null!;

    public Guid? SubjectId { get; set; }

    public string Model { get; set; } = null!;

    public string ModelVersion { get; set; } = null!;

    public bool ModelMetadataReportedByAgent { get; set; }

    public string PromptTemplate { get; set; } = null!;

    public string PromptHash { get; set; } = null!;

    public string Output { get; set; } = null!;

    public string Citations { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime? ReviewedAt { get; set; }

    public int InputTokens { get; set; }

    public int OutputTokens { get; set; }

    public string StopReason { get; set; } = null!;

    public int CostMinor { get; set; }

    public string Feedback { get; set; } = null!;

    public string FeedbackNote { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid? AgentRunId { get; set; }

    public Guid? AskerId { get; set; }

    public Guid? ReviewedById { get; set; }

    public virtual AgentRun? AgentRun { get; set; }

    public virtual AppUser? Asker { get; set; }

    public virtual AppUser? ReviewedBy { get; set; }
}
