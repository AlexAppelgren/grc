using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AgentVersion
{
    public Guid Id { get; set; }

    public int VersionNumber { get; set; }

    public string Model { get; set; } = null!;

    public string PromptPath { get; set; } = null!;

    public string Tools { get; set; } = null!;

    public string ChangeNote { get; set; } = null!;

    public DateTime PublishedAt { get; set; }

    public DateTime? RetiredAt { get; set; }

    public Guid AgentId { get; set; }

    public Guid? PublishedById { get; set; }

    public virtual Agent Agent { get; set; } = null!;

    public virtual ICollection<AgentRun> AgentRuns { get; set; } = new List<AgentRun>();

    public virtual AppUser? PublishedBy { get; set; }
}
