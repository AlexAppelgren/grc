using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ResearchRequest
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public string Topic { get; set; } = null!;

    public string Url { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string ResultSummary { get; set; } = null!;

    public string FetchedText { get; set; } = null!;

    public List<string> RiskFlags { get; set; } = null!;

    public Guid? BatchProposalId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public Guid? TenantAgentId { get; set; }

    public Guid RequestedById { get; set; }

    public Guid? ScopeItemId { get; set; }

    public Guid? SourceId { get; set; }

    public virtual ICollection<AgentRun> AgentRuns { get; set; } = new List<AgentRun>();

    public virtual AppUser RequestedBy { get; set; } = null!;

    public virtual ScopeItem? ScopeItem { get; set; }

    public virtual Source? Source { get; set; }

    public virtual TenantAgent? TenantAgent { get; set; }
}
