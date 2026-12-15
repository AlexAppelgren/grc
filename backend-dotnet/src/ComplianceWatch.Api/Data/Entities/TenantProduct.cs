using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantProduct
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;

    public string Description { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateOnly? LaunchDate { get; set; }

    public int Version { get; set; }

    public Guid? OrgUnitId { get; set; }

    public Guid? OwnerUserId { get; set; }

    public virtual ICollection<AgentAccessProduct> AgentAccessProducts { get; set; } = new List<AgentAccessProduct>();

    public virtual OrgUnit? OrgUnit { get; set; }

    public virtual AppUser? OwnerUser { get; set; }

    public virtual Membership? OwnerUserNavigation { get; set; }

    public virtual ICollection<TenantObligationScope> TenantObligationScopes { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantProductTerm> TenantProductTerms { get; set; } = new List<TenantProductTerm>();
}
