using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AgentAccess
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;

    public string Purpose { get; set; } = null!;

    public bool TenantReach { get; set; }

    public bool Active { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public int Version { get; set; }

    public Guid CreatedById { get; set; }

    public Guid OwnerTeamId { get; set; }

    public Guid? RevokedById { get; set; }

    public virtual ICollection<AgentAccessCall> AgentAccessCalls { get; set; } = new List<AgentAccessCall>();

    public virtual ICollection<AgentAccessDepartment> AgentAccessDepartments { get; set; } = new List<AgentAccessDepartment>();

    public virtual ICollection<AgentAccessProduct> AgentAccessProducts { get; set; } = new List<AgentAccessProduct>();

    public virtual AppUser CreatedBy { get; set; } = null!;

    public virtual Membership CreatedByNavigation { get; set; } = null!;

    public virtual ICollection<MachinePrincipal> MachinePrincipals { get; set; } = new List<MachinePrincipal>();

    public virtual Team OwnerTeam { get; set; } = null!;

    public virtual AppUser? RevokedBy { get; set; }

    public virtual Membership? RevokedByNavigation { get; set; }
}
