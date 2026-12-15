using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Jurisdiction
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

    public string VerifiedOrigin { get; set; } = null!;

    public Guid? ParentId { get; set; }

    public Guid DefaultLanguageId { get; set; }

    public Guid? AppliedByProposalId { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual ICollection<Authority> Authorities { get; set; } = new List<Authority>();

    public virtual Language DefaultLanguage { get; set; } = null!;

    public virtual ICollection<Instrument> Instruments { get; set; } = new List<Instrument>();

    public virtual ICollection<Jurisdiction> InverseParent { get; set; } = new List<Jurisdiction>();

    public virtual ICollection<JurisdictionLabel> JurisdictionLabels { get; set; } = new List<JurisdictionLabel>();

    public virtual Jurisdiction? Parent { get; set; }

    public virtual ICollection<ProvisionKind> ProvisionKinds { get; set; } = new List<ProvisionKind>();

    public virtual ICollection<ScopeItem> ScopeItems { get; set; } = new List<ScopeItem>();

    public virtual TaxonomyTerm? TaxonomyTerm { get; set; }

    public virtual Agent? VerifiedByAgent { get; set; }

    public virtual WatchedMarket? WatchedMarket { get; set; }
}
