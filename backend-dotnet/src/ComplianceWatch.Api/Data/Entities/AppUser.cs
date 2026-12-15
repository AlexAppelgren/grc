using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AppUser
{
    public Guid Id { get; set; }

    public string Email { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? LastSeenAt { get; set; }

    public DateTime? DeactivatedAt { get; set; }

    public Guid? LocaleId { get; set; }

    public Guid? EntraOid { get; set; }

    public virtual ICollection<CaseAction> ActionCreatedBies { get; set; } = new List<CaseAction>();

    public virtual ICollection<CaseAction> ActionDoneBies { get; set; } = new List<CaseAction>();

    public virtual ICollection<CaseAction> ActionOwners { get; set; } = new List<CaseAction>();

    public virtual ICollection<CaseAction> ActionRemovedBies { get; set; } = new List<CaseAction>();

    public virtual ICollection<AgentAccessCall> AgentAccessCalls { get; set; } = new List<AgentAccessCall>();

    public virtual ICollection<AgentAccess> AgentAccessCreatedBies { get; set; } = new List<AgentAccess>();

    public virtual ICollection<AgentAccess> AgentAccessRevokedBies { get; set; } = new List<AgentAccess>();

    public virtual ICollection<AgentRun> AgentRunInterruptedBies { get; set; } = new List<AgentRun>();

    public virtual ICollection<AgentRun> AgentRunRequestedBies { get; set; } = new List<AgentRun>();

    public virtual ICollection<AgentVersion> AgentVersions { get; set; } = new List<AgentVersion>();

    public virtual ICollection<AiGeneration> AiGenerationAskers { get; set; } = new List<AiGeneration>();

    public virtual ICollection<AiGeneration> AiGenerationReviewedBies { get; set; } = new List<AiGeneration>();

    public virtual ICollection<CalendarFeed> CalendarFeeds { get; set; } = new List<CalendarFeed>();

    public virtual ICollection<CaseObligationLink> CaseObligationLinks { get; set; } = new List<CaseObligationLink>();

    public virtual ICollection<CaseTransition> CaseTransitions { get; set; } = new List<CaseTransition>();

    public virtual ICollection<ChangeCase> ChangeCaseDismissedBies { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseOwners { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseSignedOffBies { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseSignoffRequestedBies { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseSoWhatConfirmedBies { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseTriagedBies { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeObligation> ChangeObligationConfirmedBies { get; set; } = new List<ChangeObligation>();

    public virtual ICollection<ChangeObligation> ChangeObligationSuggestedBies { get; set; } = new List<ChangeObligation>();

    public virtual ICollection<ChangeTerm> ChangeTermConfirmedBies { get; set; } = new List<ChangeTerm>();

    public virtual ICollection<ChangeTerm> ChangeTermSuggestedBies { get; set; } = new List<ChangeTerm>();

    public virtual ICollection<CommentMention> CommentMentions { get; set; } = new List<CommentMention>();

    public virtual ICollection<CommentRevision> CommentRevisions { get; set; } = new List<CommentRevision>();

    public virtual ICollection<Comment> Comments { get; set; } = new List<Comment>();

    public virtual ICollection<ComplianceAssessment> ComplianceAssessments { get; set; } = new List<ComplianceAssessment>();

    public virtual ICollection<DutyOccurrence> DutyOccurrenceCompletedBies { get; set; } = new List<DutyOccurrence>();

    public virtual ICollection<DutyOccurrence> DutyOccurrenceOwners { get; set; } = new List<DutyOccurrence>();

    public virtual ICollection<EmailMessage> EmailMessages { get; set; } = new List<EmailMessage>();

    public virtual ICollection<EntityScopeExclusion> EntityScopeExclusions { get; set; } = new List<EntityScopeExclusion>();

    public virtual ICollection<Evidence> Evidences { get; set; } = new List<Evidence>();

    public virtual ICollection<ExportJob> ExportJobs { get; set; } = new List<ExportJob>();

    public virtual ICollection<Feedback> FeedbackCreatedBies { get; set; } = new List<Feedback>();

    public virtual ICollection<Feedback> FeedbackRespondedBies { get; set; } = new List<Feedback>();

    public virtual ICollection<FootprintChangeRequest> FootprintChangeRequestDecidedBies { get; set; } = new List<FootprintChangeRequest>();

    public virtual ICollection<FootprintChangeRequest> FootprintChangeRequestRequestedBies { get; set; } = new List<FootprintChangeRequest>();

    public virtual ICollection<FootprintHistory> FootprintHistories { get; set; } = new List<FootprintHistory>();

    public virtual ICollection<FootprintTerm> FootprintTerms { get; set; } = new List<FootprintTerm>();

    public virtual ICollection<Gap> GapAcceptanceRequestedBies { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapAcceptedBies { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapClosedBies { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapIdentifiedBies { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapOwners { get; set; } = new List<Gap>();

    public virtual ICollection<ImpactAssessment> ImpactAssessments { get; set; } = new List<ImpactAssessment>();

    public virtual ICollection<Instrument> Instruments { get; set; } = new List<Instrument>();

    public virtual ICollection<InternalItem> InternalItems { get; set; } = new List<InternalItem>();

    public virtual ICollection<InternalLink> InternalLinkCreatedBies { get; set; } = new List<InternalLink>();

    public virtual ICollection<InternalLink> InternalLinkRemovedBies { get; set; } = new List<InternalLink>();

    public virtual ICollection<Interpretation> Interpretations { get; set; } = new List<Interpretation>();

    public virtual ICollection<Licence> Licences { get; set; } = new List<Licence>();

    public virtual Language? Locale { get; set; }

    public virtual ICollection<LoginEvent> LoginEvents { get; set; } = new List<LoginEvent>();

    public virtual ICollection<MachinePrincipal> MachinePrincipals { get; set; } = new List<MachinePrincipal>();

    public virtual ICollection<Membership> MembershipDelegates { get; set; } = new List<Membership>();

    public virtual ICollection<Membership> MembershipInvitedBies { get; set; } = new List<Membership>();

    public virtual Membership? MembershipUser { get; set; }

    public virtual ICollection<Notification> NotificationOnBehalfOfs { get; set; } = new List<Notification>();

    public virtual ICollection<Notification> NotificationUsers { get; set; } = new List<Notification>();

    public virtual ICollection<ObligationVersion> ObligationVersions { get; set; } = new List<ObligationVersion>();

    public virtual ICollection<Obligation> Obligations { get; set; } = new List<Obligation>();

    public virtual ICollection<OrgUnit> OrgUnits { get; set; } = new List<OrgUnit>();

    public virtual ICollection<Participant> ParticipantAddedBies { get; set; } = new List<Participant>();

    public virtual ICollection<Participant> ParticipantRemovedBies { get; set; } = new List<Participant>();

    public virtual ICollection<Participant> ParticipantUsers { get; set; } = new List<Participant>();

    public virtual ICollection<PlatformRoleAssignment> PlatformRoleAssignments { get; set; } = new List<PlatformRoleAssignment>();

    public virtual ICollection<ProblemReport> ProblemReportClosedBies { get; set; } = new List<ProblemReport>();

    public virtual ICollection<ProblemReport> ProblemReportReporters { get; set; } = new List<ProblemReport>();

    public virtual ICollection<ProposalBatchRow> ProposalBatchRows { get; set; } = new List<ProposalBatchRow>();

    public virtual ICollection<Proposal> ProposalCorrectedBies { get; set; } = new List<Proposal>();

    public virtual ICollection<Proposal> ProposalProposedByUsers { get; set; } = new List<Proposal>();

    public virtual ICollection<Proposal> ProposalReviewedBies { get; set; } = new List<Proposal>();

    public virtual ICollection<RecurringDuty> RecurringDuties { get; set; } = new List<RecurringDuty>();

    public virtual ICollection<RegisterLookup> RegisterLookups { get; set; } = new List<RegisterLookup>();

    public virtual ICollection<RegulatoryChange> RegulatoryChangeChangeTypeConfirmedBies { get; set; } = new List<RegulatoryChange>();

    public virtual ICollection<RegulatoryChange> RegulatoryChangeChangeTypeSuggestedBies { get; set; } = new List<RegulatoryChange>();

    public virtual ICollection<ResearchRequest> ResearchRequests { get; set; } = new List<ResearchRequest>();

    public virtual ICollection<SecurityPolicy> SecurityPolicies { get; set; } = new List<SecurityPolicy>();

    public virtual ICollection<SoaUnit> SoaUnitApplicabilityDecidedBies { get; set; } = new List<SoaUnit>();

    public virtual ICollection<SoaUnit> SoaUnitRemovedBies { get; set; } = new List<SoaUnit>();

    public virtual ICollection<StepUpEvent> StepUpEvents { get; set; } = new List<StepUpEvent>();

    public virtual ICollection<TeamMember> TeamMembers { get; set; } = new List<TeamMember>();

    public virtual ICollection<TenantAgentBudget> TenantAgentBudgets { get; set; } = new List<TenantAgentBudget>();

    public virtual ICollection<TenantAgent> TenantAgentPausedBies { get; set; } = new List<TenantAgent>();

    public virtual ICollection<TenantAgent> TenantAgentUpdatedBies { get; set; } = new List<TenantAgent>();

    public virtual ICollection<TenantObligation> TenantObligationApplicabilityDecidedBies { get; set; } = new List<TenantObligation>();

    public virtual ICollection<TenantObligation> TenantObligationComplianceContacts { get; set; } = new List<TenantObligation>();

    public virtual ICollection<TenantObligation> TenantObligationFirstLineOwners { get; set; } = new List<TenantObligation>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopeApplicabilityDecidedBies { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopeOwners { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantProduct> TenantProducts { get; set; } = new List<TenantProduct>();

    public virtual ICollection<TenantReachRequest> TenantReachRequestDecidedBies { get; set; } = new List<TenantReachRequest>();

    public virtual ICollection<TenantReachRequest> TenantReachRequestRequestedBies { get; set; } = new List<TenantReachRequest>();

    public virtual ICollection<TenantReach> TenantReaches { get; set; } = new List<TenantReach>();

    public virtual ICollection<UserSession> UserSessions { get; set; } = new List<UserSession>();

    public virtual ICollection<Verification> Verifications { get; set; } = new List<Verification>();

    public virtual ICollection<VocabularySuggestion> VocabularySuggestions { get; set; } = new List<VocabularySuggestion>();

    public virtual ICollection<WatchedMarket> WatchedMarkets { get; set; } = new List<WatchedMarket>();
}
