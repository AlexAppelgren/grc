using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class RegulatoryChange
{
    public Guid Id { get; set; }

    public string StableKey { get; set; } = null!;

    public string Title { get; set; } = null!;

    public bool ChangeTypeSuggested { get; set; }

    public decimal? ChangeTypeConfidence { get; set; }

    public DateTime? ChangeTypeConfirmedAt { get; set; }

    public string AuthorityLabel { get; set; } = null!;

    public DateOnly? PublishedOn { get; set; }

    public string PublishedPrecision { get; set; } = null!;

    public string Summary { get; set; } = null!;

    public string SoWhatDraft { get; set; } = null!;

    public DateOnly? KeyDate { get; set; }

    public string KeyDatePrecision { get; set; } = null!;

    public string KeyDateLabel { get; set; } = null!;

    public string RecurrenceRule { get; set; } = null!;

    public string SourceLabel { get; set; } = null!;

    public string SourceUrl { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string Origin { get; set; } = null!;

    public string Model { get; set; } = null!;

    public DateTime FirstSeenAt { get; set; }

    public Guid? SupersededById { get; set; }

    public Guid? AgentRunId { get; set; }

    public Guid? AuthorityId { get; set; }

    public Guid ChangeTypeId { get; set; }

    public Guid? ChangeTypeConfirmedById { get; set; }

    public Guid? ChangeTypeConfirmedByAgentId { get; set; }

    public Guid? ChangeTypeConfirmedByApiKeyId { get; set; }

    public Guid? ChangeTypeSuggestedById { get; set; }

    public Guid? ChangeTypeSuggestedByAgentId { get; set; }

    public Guid? ChangeTypeSuggestedByApiKeyId { get; set; }

    public Guid? SuggestedUrgencyId { get; set; }

    public virtual AgentRun? AgentRun { get; set; }

    public virtual Authority? Authority { get; set; }

    public virtual ChangeCase? ChangeCase { get; set; }

    public virtual ICollection<ChangeDocument> ChangeDocuments { get; set; } = new List<ChangeDocument>();

    public virtual ICollection<ChangeEvent> ChangeEvents { get; set; } = new List<ChangeEvent>();

    public virtual ICollection<ChangeObligation> ChangeObligations { get; set; } = new List<ChangeObligation>();

    public virtual ICollection<ChangeTerm> ChangeTerms { get; set; } = new List<ChangeTerm>();

    public virtual ChangeType ChangeType { get; set; } = null!;

    public virtual AppUser? ChangeTypeConfirmedBy { get; set; }

    public virtual Agent? ChangeTypeConfirmedByAgent { get; set; }

    public virtual AppUser? ChangeTypeSuggestedBy { get; set; }

    public virtual Agent? ChangeTypeSuggestedByAgent { get; set; }

    public virtual ICollection<RegulatoryChange> InverseSupersededBy { get; set; } = new List<RegulatoryChange>();

    public virtual Urgency? SuggestedUrgency { get; set; }

    public virtual RegulatoryChange? SupersededBy { get; set; }
}
