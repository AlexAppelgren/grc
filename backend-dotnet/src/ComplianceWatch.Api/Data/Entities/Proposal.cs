using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Proposal
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public string TargetType { get; set; } = null!;

    public Guid? TargetId { get; set; }

    public Guid? ChangeId { get; set; }

    public string Title { get; set; } = null!;

    public string Payload { get; set; } = null!;

    public string FieldSources { get; set; } = null!;

    public string SourceLabel { get; set; } = null!;

    public string SourceUrl { get; set; } = null!;

    public List<string> RiskFlags { get; set; } = null!;

    public DateOnly? EffectiveFrom { get; set; }

    public string Origin { get; set; } = null!;

    public Guid? AgentRunId { get; set; }

    public string Model { get; set; } = null!;

    public string? IdempotencyKey { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? ReviewedAt { get; set; }

    public string RejectionCode { get; set; } = null!;

    public string ReviewNote { get; set; } = null!;

    public string? CorrectedPayload { get; set; }

    public DateTime? CorrectedAt { get; set; }

    public DateTime? AppliedAt { get; set; }

    public bool IsBatch { get; set; }

    public int RowCount { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid? CorrectedById { get; set; }

    public Guid? ProposedByAgentId { get; set; }

    public Guid? ProposedByApiKeyId { get; set; }

    public Guid? ProposedByUserId { get; set; }

    public Guid? ReviewedById { get; set; }

    public Guid? ReviewedByAgentId { get; set; }

    public Guid? ReviewedByApiKeyId { get; set; }

    public bool Private { get; set; }

    public virtual ICollection<ChangeType> ChangeTypes { get; set; } = new List<ChangeType>();

    public virtual AppUser? CorrectedBy { get; set; }

    public virtual ICollection<DutyType> DutyTypes { get; set; } = new List<DutyType>();

    public virtual ICollection<Flag> Flags { get; set; } = new List<Flag>();

    public virtual ICollection<InstrumentLevel> InstrumentLevels { get; set; } = new List<InstrumentLevel>();

    public virtual ICollection<Jurisdiction> Jurisdictions { get; set; } = new List<Jurisdiction>();

    public virtual ICollection<LibraryTag> LibraryTags { get; set; } = new List<LibraryTag>();

    public virtual ICollection<ObligationVersion> ObligationVersions { get; set; } = new List<ObligationVersion>();

    public virtual ICollection<ProposalBatchRow> ProposalBatchRows { get; set; } = new List<ProposalBatchRow>();

    public virtual Agent? ProposedByAgent { get; set; }

    public virtual AppUser? ProposedByUser { get; set; }

    public virtual ICollection<ProvisionKind> ProvisionKinds { get; set; } = new List<ProvisionKind>();

    public virtual ICollection<ProvisionVersion> ProvisionVersions { get; set; } = new List<ProvisionVersion>();

    public virtual ICollection<RecurringDuty> RecurringDuties { get; set; } = new List<RecurringDuty>();

    public virtual ICollection<RejectionReason> RejectionReasons { get; set; } = new List<RejectionReason>();

    public virtual ICollection<RelationType> RelationTypes { get; set; } = new List<RelationType>();

    public virtual AppUser? ReviewedBy { get; set; }

    public virtual Agent? ReviewedByAgent { get; set; }

    public virtual ICollection<SourceKind> SourceKinds { get; set; } = new List<SourceKind>();

    public virtual ICollection<TaxonomyTerm> TaxonomyTerms { get; set; } = new List<TaxonomyTerm>();

    public virtual ICollection<TermDimension> TermDimensions { get; set; } = new List<TermDimension>();

    public virtual ICollection<Urgency> Urgencies { get; set; } = new List<Urgency>();
}
