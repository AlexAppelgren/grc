using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Agent
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public string Description { get; set; } = null!;

    public bool Active { get; set; }

    public int CurrentVersion { get; set; }

    public string Scope { get; set; } = null!;

    public bool TenantConfigurable { get; set; }

    public string Runtime { get; set; } = null!;

    public string DefaultCadence { get; set; } = null!;

    public string WritesTo { get; set; } = null!;

    public string? PlatformScope { get; set; }

    public decimal? PlatformMonthlyBudget { get; set; }

    public string PlatformEffort { get; set; } = null!;

    public string PlatformModel { get; set; } = null!;

    public virtual ICollection<AgentRun> AgentRuns { get; set; } = new List<AgentRun>();

    public virtual ICollection<AgentVersion> AgentVersions { get; set; } = new List<AgentVersion>();

    public virtual ICollection<ChangeObligation> ChangeObligationConfirmedByAgents { get; set; } = new List<ChangeObligation>();

    public virtual ICollection<ChangeObligation> ChangeObligationSuggestedByAgents { get; set; } = new List<ChangeObligation>();

    public virtual ICollection<ChangeTerm> ChangeTermConfirmedByAgents { get; set; } = new List<ChangeTerm>();

    public virtual ICollection<ChangeTerm> ChangeTermSuggestedByAgents { get; set; } = new List<ChangeTerm>();

    public virtual ICollection<ChangeType> ChangeTypes { get; set; } = new List<ChangeType>();

    public virtual ICollection<DutyType> DutyTypes { get; set; } = new List<DutyType>();

    public virtual ICollection<Flag> Flags { get; set; } = new List<Flag>();

    public virtual ICollection<InstrumentLevel> InstrumentLevels { get; set; } = new List<InstrumentLevel>();

    public virtual ICollection<Instrument> Instruments { get; set; } = new List<Instrument>();

    public virtual ICollection<Jurisdiction> Jurisdictions { get; set; } = new List<Jurisdiction>();

    public virtual ICollection<LibraryTag> LibraryTags { get; set; } = new List<LibraryTag>();

    public virtual ICollection<MachinePrincipal> MachinePrincipals { get; set; } = new List<MachinePrincipal>();

    public virtual ICollection<ObligationVersion> ObligationVersions { get; set; } = new List<ObligationVersion>();

    public virtual ICollection<Obligation> Obligations { get; set; } = new List<Obligation>();

    public virtual ICollection<Proposal> ProposalProposedByAgents { get; set; } = new List<Proposal>();

    public virtual ICollection<Proposal> ProposalReviewedByAgents { get; set; } = new List<Proposal>();

    public virtual ICollection<ProvisionKind> ProvisionKinds { get; set; } = new List<ProvisionKind>();

    public virtual ICollection<RecurringDuty> RecurringDutyCreatedByAgents { get; set; } = new List<RecurringDuty>();

    public virtual ICollection<RecurringDuty> RecurringDutyVerifiedByAgents { get; set; } = new List<RecurringDuty>();

    public virtual ICollection<RegulatoryChange> RegulatoryChangeChangeTypeConfirmedByAgents { get; set; } = new List<RegulatoryChange>();

    public virtual ICollection<RegulatoryChange> RegulatoryChangeChangeTypeSuggestedByAgents { get; set; } = new List<RegulatoryChange>();

    public virtual ICollection<RejectionReason> RejectionReasons { get; set; } = new List<RejectionReason>();

    public virtual ICollection<RelationType> RelationTypes { get; set; } = new List<RelationType>();

    public virtual ICollection<SourceKind> SourceKinds { get; set; } = new List<SourceKind>();

    public virtual ICollection<TaxonomyTerm> TaxonomyTerms { get; set; } = new List<TaxonomyTerm>();

    public virtual TenantAgent? TenantAgent { get; set; }

    public virtual ICollection<TermDimension> TermDimensions { get; set; } = new List<TermDimension>();

    public virtual ICollection<Urgency> Urgencies { get; set; } = new List<Urgency>();
}
