using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class RecurringDuty
{
    public Guid Id { get; set; }

    public string Title { get; set; } = null!;

    public string RecurrenceRule { get; set; } = null!;

    public string DueRuleNote { get; set; } = null!;

    public int LeadDays { get; set; }

    public string Status { get; set; } = null!;

    public string CreatedOrigin { get; set; } = null!;

    public string VerifiedOrigin { get; set; } = null!;

    public DateTime? ApprovedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid ObligationId { get; set; }

    public Guid? RecipientAuthorityId { get; set; }

    public Guid? AppliedByProposalId { get; set; }

    public Guid? ApprovedById { get; set; }

    public Guid? CreatedByAgentId { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual AppUser? ApprovedBy { get; set; }

    public virtual Agent? CreatedByAgent { get; set; }

    public virtual ICollection<DutyOccurrence> DutyOccurrences { get; set; } = new List<DutyOccurrence>();

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual Authority? RecipientAuthority { get; set; }

    public virtual Agent? VerifiedByAgent { get; set; }
}
