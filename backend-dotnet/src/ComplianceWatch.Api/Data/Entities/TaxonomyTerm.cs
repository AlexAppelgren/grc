using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TaxonomyTerm
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string UsageNote { get; set; } = null!;

    public int SortOrder { get; set; }

    public bool Active { get; set; }

    public bool IsSystem { get; set; }

    public int Version { get; set; }

    public string VerifiedOrigin { get; set; } = null!;

    public DateTime Created { get; set; }

    public Guid? ParentId { get; set; }

    public Guid DimensionId { get; set; }

    public Guid? AppliedByProposalId { get; set; }

    public Guid? JurisdictionId { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual ICollection<ChangeTerm> ChangeTerms { get; set; } = new List<ChangeTerm>();

    public virtual TermDimension Dimension { get; set; } = null!;

    public virtual ICollection<EntityScopeExclusion> EntityScopeExclusions { get; set; } = new List<EntityScopeExclusion>();

    public virtual ICollection<FootprintChangeAdd> FootprintChangeAdds { get; set; } = new List<FootprintChangeAdd>();

    public virtual ICollection<FootprintChangeEntityTerm> FootprintChangeEntityTerms { get; set; } = new List<FootprintChangeEntityTerm>();

    public virtual ICollection<FootprintChangeRemove> FootprintChangeRemoves { get; set; } = new List<FootprintChangeRemove>();

    public virtual ICollection<FootprintHistory> FootprintHistories { get; set; } = new List<FootprintHistory>();

    public virtual FootprintTerm? FootprintTerm { get; set; }

    public virtual ICollection<Instrument> Instruments { get; set; } = new List<Instrument>();

    public virtual ICollection<TaxonomyTerm> InverseParent { get; set; } = new List<TaxonomyTerm>();

    public virtual Jurisdiction? Jurisdiction { get; set; }

    public virtual ICollection<LicenceServiceTerm> LicenceServiceTerms { get; set; } = new List<LicenceServiceTerm>();

    public virtual ICollection<Licence> Licences { get; set; } = new List<Licence>();

    public virtual ICollection<ObligationTerm> ObligationTerms { get; set; } = new List<ObligationTerm>();

    public virtual ICollection<OrgUnit> OrgUnits { get; set; } = new List<OrgUnit>();

    public virtual TaxonomyTerm? Parent { get; set; }

    public virtual ICollection<ScopeItem> ScopeItems { get; set; } = new List<ScopeItem>();

    public virtual ICollection<TaxonomyTermLabel> TaxonomyTermLabels { get; set; } = new List<TaxonomyTermLabel>();

    public virtual ICollection<TenantProductTerm> TenantProductTerms { get; set; } = new List<TenantProductTerm>();

    public virtual Agent? VerifiedByAgent { get; set; }
}
