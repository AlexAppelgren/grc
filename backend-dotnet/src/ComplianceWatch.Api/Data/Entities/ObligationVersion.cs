using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationVersion
{
    public Guid Id { get; set; }

    public int VersionNumber { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public string EffectiveFromPrecision { get; set; } = null!;

    public Guid? CausedByChange { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public string VerifiedOrigin { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid ObligationId { get; set; }

    public Guid? AppliedByProposalId { get; set; }

    public Guid? ApprovedById { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual AppUser? ApprovedBy { get; set; }

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual ObligationSummary? ObligationSummary { get; set; }

    public virtual Agent? VerifiedByAgent { get; set; }
}
