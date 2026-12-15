using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ChangeCase
{
    public Guid Id { get; set; }

    public string Status { get; set; } = null!;

    public bool UrgencyConfirmed { get; set; }

    public bool FootprintMatch { get; set; }

    public string SoWhatText { get; set; } = null!;

    public bool SoWhatConfirmed { get; set; }

    public DateTime? SoWhatConfirmedAt { get; set; }

    public DateOnly? BriefingWeek { get; set; }

    public DateTime? TriagedAt { get; set; }

    public DateTime? DismissedAt { get; set; }

    public DateTime? SignoffRequestedAt { get; set; }

    public string ClosedNote { get; set; } = null!;

    public DateTime? ClosedAt { get; set; }

    public DateTime? TriageDueAt { get; set; }

    public int Version { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Guid ChangeId { get; set; }

    public Guid? CloseReasonId { get; set; }

    public Guid? DismissedById { get; set; }

    public Guid? DismissedReasonId { get; set; }

    public Guid? OwnerId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid? SignedOffById { get; set; }

    public Guid? SignoffRequestedById { get; set; }

    public Guid? SoWhatConfirmedById { get; set; }

    public Guid? SubStatusId { get; set; }

    public Guid? TriagedById { get; set; }

    public Guid UrgencyId { get; set; }

    public virtual ICollection<CaseAction> Actions { get; set; } = new List<CaseAction>();

    public virtual ICollection<BriefingItem> BriefingItems { get; set; } = new List<BriefingItem>();

    public virtual ICollection<CaseObligationLink> CaseObligationLinks { get; set; } = new List<CaseObligationLink>();

    public virtual ICollection<CaseTransition> CaseTransitions { get; set; } = new List<CaseTransition>();

    public virtual RegulatoryChange Change { get; set; } = null!;

    public virtual CloseReason? CloseReason { get; set; }

    public virtual AppUser? DismissedBy { get; set; }

    public virtual Membership? DismissedByNavigation { get; set; }

    public virtual DismissalReason? DismissedReason { get; set; }

    public virtual ICollection<Evidence> Evidences { get; set; } = new List<Evidence>();

    public virtual ImpactAssessment? ImpactAssessment { get; set; }

    public virtual AppUser? Owner { get; set; }

    public virtual Membership? OwnerNavigation { get; set; }

    public virtual Team? OwnerTeam { get; set; }

    public virtual ICollection<Participant> Participants { get; set; } = new List<Participant>();

    public virtual AppUser? SignedOffBy { get; set; }

    public virtual Membership? SignedOffByNavigation { get; set; }

    public virtual AppUser? SignoffRequestedBy { get; set; }

    public virtual Membership? SignoffRequestedByNavigation { get; set; }

    public virtual AppUser? SoWhatConfirmedBy { get; set; }

    public virtual Membership? SoWhatConfirmedByNavigation { get; set; }

    public virtual CaseSubStatus? SubStatus { get; set; }

    public virtual AppUser? TriagedBy { get; set; }

    public virtual Membership? TriagedByNavigation { get; set; }

    public virtual Urgency Urgency { get; set; } = null!;
}
