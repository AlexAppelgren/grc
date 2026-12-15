using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantAgent
{
    public Guid Id { get; set; }

    public bool Enabled { get; set; }

    public string Cadence { get; set; } = null!;

    public short? RunWeekday { get; set; }

    public short? RunHour { get; set; }

    public DateTime? NextRunAt { get; set; }

    public string Scope { get; set; } = null!;

    public DateTime? PausedAt { get; set; }

    public string PauseReason { get; set; } = null!;

    public DateTime UpdatedAt { get; set; }

    public Guid AgentId { get; set; }

    public Guid? PausedById { get; set; }

    public Guid? UpdatedById { get; set; }

    public virtual Agent Agent { get; set; } = null!;

    public virtual ICollection<AgentRun> AgentRuns { get; set; } = new List<AgentRun>();

    public virtual AppUser? PausedBy { get; set; }

    public virtual ICollection<ResearchRequest> ResearchRequests { get; set; } = new List<ResearchRequest>();

    public virtual AppUser? UpdatedBy { get; set; }
}
