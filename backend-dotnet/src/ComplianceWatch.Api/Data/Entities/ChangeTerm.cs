using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ChangeTerm
{
    public Guid Id { get; set; }

    public decimal? Confidence { get; set; }

    public bool Suggested { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public Guid ChangeId { get; set; }

    public Guid? ConfirmedById { get; set; }

    public Guid? ConfirmedByAgentId { get; set; }

    public Guid? ConfirmedByApiKeyId { get; set; }

    public Guid? FlagId { get; set; }

    public Guid? SuggestedById { get; set; }

    public Guid? SuggestedByAgentId { get; set; }

    public Guid? SuggestedByApiKeyId { get; set; }

    public Guid? TermId { get; set; }

    public virtual RegulatoryChange Change { get; set; } = null!;

    public virtual AppUser? ConfirmedBy { get; set; }

    public virtual Agent? ConfirmedByAgent { get; set; }

    public virtual Flag? Flag { get; set; }

    public virtual AppUser? SuggestedBy { get; set; }

    public virtual Agent? SuggestedByAgent { get; set; }

    public virtual TaxonomyTerm? Term { get; set; }
}
