using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class OrgUnit
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string OrgNumber { get; set; } = null!;

    public string Lei { get; set; } = null!;

    public string CountryCode { get; set; } = null!;

    public bool Active { get; set; }

    public int Version { get; set; }

    public Guid? ParentId { get; set; }

    public Guid? EntityTermId { get; set; }

    public Guid? HeadUserId { get; set; }

    public virtual ICollection<AgentAccessDepartment> AgentAccessDepartments { get; set; } = new List<AgentAccessDepartment>();

    public virtual ICollection<DutyOccurrence> DutyOccurrences { get; set; } = new List<DutyOccurrence>();

    public virtual ICollection<EntityScopeExclusion> EntityScopeExclusions { get; set; } = new List<EntityScopeExclusion>();

    public virtual TaxonomyTerm? EntityTerm { get; set; }

    public virtual ICollection<FootprintChangeEntityTerm> FootprintChangeEntityTerms { get; set; } = new List<FootprintChangeEntityTerm>();

    public virtual ICollection<FootprintHistory> FootprintHistories { get; set; } = new List<FootprintHistory>();

    public virtual ICollection<Gap> Gaps { get; set; } = new List<Gap>();

    public virtual AppUser? HeadUser { get; set; }

    public virtual Membership? HeadUserNavigation { get; set; }

    public virtual ICollection<InternalItem> InternalItems { get; set; } = new List<InternalItem>();

    public virtual ICollection<OrgUnit> InverseParent { get; set; } = new List<OrgUnit>();

    public virtual ICollection<Licence> Licences { get; set; } = new List<Licence>();

    public virtual OrgUnit? Parent { get; set; }

    public virtual ICollection<RegisterEntry> RegisterEntries { get; set; } = new List<RegisterEntry>();

    public virtual ICollection<Team> Teams { get; set; } = new List<Team>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopes { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantProduct> TenantProducts { get; set; } = new List<TenantProduct>();
}
