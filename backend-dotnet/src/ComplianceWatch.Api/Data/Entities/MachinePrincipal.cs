using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class MachinePrincipal
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Issuer { get; set; } = null!;

    public string Subject { get; set; } = null!;

    public List<string> Scopes { get; set; } = null!;

    public Guid? AgentId { get; set; }

    public Guid? AgentAccessId { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid? CreatedById { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime? LastUsedAt { get; set; }

    public virtual Agent? Agent { get; set; }

    public virtual AgentAccess? AgentAccess { get; set; }

    public virtual ICollection<AgentAccessCall> AgentAccessCalls { get; set; } = new List<AgentAccessCall>();

    public virtual ICollection<AgentRun> AgentRuns { get; set; } = new List<AgentRun>();

    public virtual AppUser? CreatedBy { get; set; }

    public virtual ICollection<LoginEvent> LoginEvents { get; set; } = new List<LoginEvent>();
}
