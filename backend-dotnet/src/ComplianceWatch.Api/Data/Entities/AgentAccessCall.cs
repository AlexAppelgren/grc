using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AgentAccessCall
{
    public Guid Id { get; set; }

    public string Tool { get; set; } = null!;

    public string Filters { get; set; } = null!;

    public int? RecordCount { get; set; }

    public List<string> Scopes { get; set; } = null!;

    public bool ScopeNarrowed { get; set; }

    public string ScopeTerms { get; set; } = null!;

    public int DurationMs { get; set; }

    public short Status { get; set; }

    public DateTime At { get; set; }

    public Guid? ActingUserId { get; set; }

    public Guid? AgentAccessId { get; set; }

    public Guid MachinePrincipalId { get; set; }

    public virtual AppUser? ActingUser { get; set; }

    public virtual Membership? ActingUserNavigation { get; set; }

    public virtual AgentAccess? AgentAccess { get; set; }

    public virtual MachinePrincipal MachinePrincipal { get; set; } = null!;
}
