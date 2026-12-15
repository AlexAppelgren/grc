using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ChangeObligation
{
    public Guid Id { get; set; }

    public string Origin { get; set; } = null!;

    public decimal? Confidence { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public Guid ChangeId { get; set; }

    public Guid? ConfirmedById { get; set; }

    public Guid? ConfirmedByAgentId { get; set; }

    public Guid? ConfirmedByApiKeyId { get; set; }

    public Guid ObligationId { get; set; }

    public Guid? SuggestedById { get; set; }

    public Guid? SuggestedByAgentId { get; set; }

    public Guid? SuggestedByApiKeyId { get; set; }

    public virtual RegulatoryChange Change { get; set; } = null!;

    public virtual AppUser? ConfirmedBy { get; set; }

    public virtual Agent? ConfirmedByAgent { get; set; }

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual AppUser? SuggestedBy { get; set; }

    public virtual Agent? SuggestedByAgent { get; set; }
}
