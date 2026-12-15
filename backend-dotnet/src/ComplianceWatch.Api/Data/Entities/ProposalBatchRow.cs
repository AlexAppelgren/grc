using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ProposalBatchRow
{
    public Guid Id { get; set; }

    public string SubjectType { get; set; } = null!;

    public Guid SubjectId { get; set; }

    public string Before { get; set; } = null!;

    public string After { get; set; } = null!;

    public string Decision { get; set; } = null!;

    public DateTime? DecidedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid ProposalId { get; set; }

    public Guid? DecidedById { get; set; }

    public Guid? RejectionReasonId { get; set; }

    public virtual AppUser? DecidedBy { get; set; }

    public virtual Proposal Proposal { get; set; } = null!;

    public virtual RejectionReason? RejectionReason { get; set; }
}
