using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AgentRun
{
    public Guid Id { get; set; }

    public string Trigger { get; set; } = null!;

    public DateTime StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }

    public string Status { get; set; } = null!;

    public string Model { get; set; } = null!;

    public string PipelineVersion { get; set; } = null!;

    public string Stats { get; set; } = null!;

    public string OutputRef { get; set; } = null!;

    public string Error { get; set; } = null!;

    public string IdempotencyKey { get; set; } = null!;

    public string ExternalSessionId { get; set; } = null!;

    public decimal? BudgetLimit { get; set; }

    public string Scope { get; set; } = null!;

    public DateTime? InterruptedAt { get; set; }

    public decimal? Cost { get; set; }

    public long? TokensIn { get; set; }

    public long? TokensOut { get; set; }

    public Guid AgentId { get; set; }

    public Guid? AgentVersionId { get; set; }

    public Guid? ResearchRequestId { get; set; }

    public Guid? TenantAgentId { get; set; }

    public Guid? MachinePrincipalId { get; set; }

    public Guid? InterruptedById { get; set; }

    public Guid? RequestedById { get; set; }

    public virtual Agent Agent { get; set; } = null!;

    public virtual AgentVersion? AgentVersion { get; set; }

    public virtual ICollection<AiGeneration> AiGenerations { get; set; } = new List<AiGeneration>();

    public virtual AppUser? InterruptedBy { get; set; }

    public virtual MachinePrincipal? MachinePrincipal { get; set; }

    public virtual ICollection<RegulatoryChange> RegulatoryChanges { get; set; } = new List<RegulatoryChange>();

    public virtual AppUser? RequestedBy { get; set; }

    public virtual ResearchRequest? ResearchRequest { get; set; }

    public virtual ICollection<SourceCheck> SourceChecks { get; set; } = new List<SourceCheck>();

    public virtual TenantAgent? TenantAgent { get; set; }
}
