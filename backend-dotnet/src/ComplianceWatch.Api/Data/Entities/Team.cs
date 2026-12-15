using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Team
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string? Kind { get; set; }

    public string UsageNote { get; set; } = null!;

    public int SortOrder { get; set; }

    public bool Active { get; set; }

    public bool IsSystem { get; set; }

    public bool IsDefault { get; set; }

    public DateTime Created { get; set; }

    public int Version { get; set; }

    public string Email { get; set; } = null!;

    public Guid? OrgUnitId { get; set; }

    public virtual ICollection<AgentAccess> AgentAccesses { get; set; } = new List<AgentAccess>();

    public virtual ICollection<ChangeCase> ChangeCases { get; set; } = new List<ChangeCase>();

    public virtual ICollection<DutyOccurrence> DutyOccurrences { get; set; } = new List<DutyOccurrence>();

    public virtual ICollection<Gap> Gaps { get; set; } = new List<Gap>();

    public virtual ICollection<InternalItem> InternalItems { get; set; } = new List<InternalItem>();

    public virtual ICollection<Licence> Licences { get; set; } = new List<Licence>();

    public virtual OrgUnit? OrgUnit { get; set; }

    public virtual ICollection<Participant> Participants { get; set; } = new List<Participant>();

    public virtual ICollection<TeamLabel> TeamLabels { get; set; } = new List<TeamLabel>();

    public virtual ICollection<TeamMember> TeamMembers { get; set; } = new List<TeamMember>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopes { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantObligation> TenantObligations { get; set; } = new List<TenantObligation>();
}
