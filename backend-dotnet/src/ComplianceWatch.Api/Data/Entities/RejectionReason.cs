using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class RejectionReason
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

    public Guid? AppliedByProposalId { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual ICollection<ProposalBatchRow> ProposalBatchRows { get; set; } = new List<ProposalBatchRow>();

    public virtual ICollection<RejectionReasonLabel> RejectionReasonLabels { get; set; } = new List<RejectionReasonLabel>();

    public virtual Agent? VerifiedByAgent { get; set; }
}
