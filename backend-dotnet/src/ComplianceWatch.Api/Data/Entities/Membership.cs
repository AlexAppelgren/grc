using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Membership
{
    public Guid Id { get; set; }

    public string Title { get; set; } = null!;

    public string NotificationPrefs { get; set; } = null!;

    public DateTime? LastVisitAt { get; set; }

    public DateTime? DeactivatedAt { get; set; }

    public DateOnly? OutOfOfficeUntil { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid? DelegateId { get; set; }

    public Guid? InvitedById { get; set; }

    public Guid UserId { get; set; }

    public virtual ICollection<CaseAction> ActionCreatedByNavigations { get; set; } = new List<CaseAction>();

    public virtual ICollection<CaseAction> ActionDoneByNavigations { get; set; } = new List<CaseAction>();

    public virtual ICollection<CaseAction> ActionOwnerNavigations { get; set; } = new List<CaseAction>();

    public virtual ICollection<CaseAction> ActionRemovedByNavigations { get; set; } = new List<CaseAction>();

    public virtual ICollection<AgentAccessCall> AgentAccessCalls { get; set; } = new List<AgentAccessCall>();

    public virtual ICollection<AgentAccess> AgentAccessCreatedByNavigations { get; set; } = new List<AgentAccess>();

    public virtual ICollection<AgentAccess> AgentAccessRevokedByNavigations { get; set; } = new List<AgentAccess>();

    public virtual ICollection<CaseObligationLink> CaseObligationLinks { get; set; } = new List<CaseObligationLink>();

    public virtual ICollection<CaseTransition> CaseTransitions { get; set; } = new List<CaseTransition>();

    public virtual ICollection<ChangeCase> ChangeCaseDismissedByNavigations { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseOwnerNavigations { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseSignedOffByNavigations { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseSignoffRequestedByNavigations { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseSoWhatConfirmedByNavigations { get; set; } = new List<ChangeCase>();

    public virtual ICollection<ChangeCase> ChangeCaseTriagedByNavigations { get; set; } = new List<ChangeCase>();

    public virtual ICollection<CommentMention> CommentMentions { get; set; } = new List<CommentMention>();

    public virtual ICollection<CommentRevision> CommentRevisions { get; set; } = new List<CommentRevision>();

    public virtual ICollection<Comment> Comments { get; set; } = new List<Comment>();

    public virtual ICollection<ComplianceAssessment> ComplianceAssessments { get; set; } = new List<ComplianceAssessment>();

    public virtual AppUser? Delegate { get; set; }

    public virtual ICollection<DutyOccurrence> DutyOccurrenceCompletedByNavigations { get; set; } = new List<DutyOccurrence>();

    public virtual ICollection<DutyOccurrence> DutyOccurrenceOwnerNavigations { get; set; } = new List<DutyOccurrence>();

    public virtual ICollection<EmailMessage> EmailMessages { get; set; } = new List<EmailMessage>();

    public virtual ICollection<Evidence> Evidences { get; set; } = new List<Evidence>();

    public virtual ICollection<Gap> GapAcceptanceRequestedByNavigations { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapAcceptedByNavigations { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapClosedByNavigations { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapIdentifiedByNavigations { get; set; } = new List<Gap>();

    public virtual ICollection<Gap> GapOwnerNavigations { get; set; } = new List<Gap>();

    public virtual ICollection<ImpactAssessment> ImpactAssessments { get; set; } = new List<ImpactAssessment>();

    public virtual ICollection<InternalItem> InternalItems { get; set; } = new List<InternalItem>();

    public virtual ICollection<InternalLink> InternalLinkCreatedByNavigations { get; set; } = new List<InternalLink>();

    public virtual ICollection<InternalLink> InternalLinkRemovedByNavigations { get; set; } = new List<InternalLink>();

    public virtual ICollection<Interpretation> Interpretations { get; set; } = new List<Interpretation>();

    public virtual AppUser? InvitedBy { get; set; }

    public virtual ICollection<Licence> Licences { get; set; } = new List<Licence>();

    public virtual ICollection<MembershipRole> MembershipRoles { get; set; } = new List<MembershipRole>();

    public virtual ICollection<Notification> NotificationOnBehalfOfNavigations { get; set; } = new List<Notification>();

    public virtual ICollection<Notification> NotificationUserNavigations { get; set; } = new List<Notification>();

    public virtual ICollection<OrgUnit> OrgUnits { get; set; } = new List<OrgUnit>();

    public virtual ICollection<Participant> ParticipantAddedByNavigations { get; set; } = new List<Participant>();

    public virtual ICollection<Participant> ParticipantRemovedByNavigations { get; set; } = new List<Participant>();

    public virtual ICollection<Participant> ParticipantUserNavigations { get; set; } = new List<Participant>();

    public virtual ICollection<RegisterLookup> RegisterLookups { get; set; } = new List<RegisterLookup>();

    public virtual ICollection<SecurityPolicy> SecurityPolicies { get; set; } = new List<SecurityPolicy>();

    public virtual ICollection<SoaUnit> SoaUnitApplicabilityDecidedByNavigations { get; set; } = new List<SoaUnit>();

    public virtual ICollection<SoaUnit> SoaUnitRemovedByNavigations { get; set; } = new List<SoaUnit>();

    public virtual ICollection<TeamMember> TeamMembers { get; set; } = new List<TeamMember>();

    public virtual ICollection<TenantObligation> TenantObligationApplicabilityDecidedByNavigations { get; set; } = new List<TenantObligation>();

    public virtual ICollection<TenantObligation> TenantObligationComplianceContactNavigations { get; set; } = new List<TenantObligation>();

    public virtual ICollection<TenantObligation> TenantObligationFirstLineOwnerNavigations { get; set; } = new List<TenantObligation>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopeApplicabilityDecidedByNavigations { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopeOwnerNavigations { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantProduct> TenantProducts { get; set; } = new List<TenantProduct>();

    public virtual ICollection<TenantReachRequest> TenantReachRequestDecidedByNavigations { get; set; } = new List<TenantReachRequest>();

    public virtual ICollection<TenantReachRequest> TenantReachRequestRequestedByNavigations { get; set; } = new List<TenantReachRequest>();

    public virtual ICollection<TenantReach> TenantReaches { get; set; } = new List<TenantReach>();

    public virtual AppUser User { get; set; } = null!;
}
