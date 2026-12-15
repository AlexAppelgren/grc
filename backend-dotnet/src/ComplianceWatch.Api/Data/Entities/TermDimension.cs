using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TermDimension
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

    public bool RestrictsFootprint { get; set; }

    public Guid? AppliedByProposalId { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual ICollection<TaxonomyTerm> TaxonomyTerms { get; set; } = new List<TaxonomyTerm>();

    public virtual ICollection<TermDimensionLabel> TermDimensionLabels { get; set; } = new List<TermDimensionLabel>();

    public virtual Agent? VerifiedByAgent { get; set; }
}
