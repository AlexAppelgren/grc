using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantObligation
{
    public Guid Id { get; set; }

    public string Applicability { get; set; } = null!;

    public string ApplicabilityReason { get; set; } = null!;

    public DateTime? ApplicabilityDecidedAt { get; set; }

    public string StatusNote { get; set; } = null!;

    public string Process { get; set; } = null!;

    public string System { get; set; } = null!;

    public string EvidenceLocation { get; set; } = null!;

    public DateOnly? NextReviewDate { get; set; }

    public int Version { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Guid? ApplicabilityDecidedById { get; set; }

    public Guid? ComplianceContactId { get; set; }

    public Guid ComplianceStatusId { get; set; }

    public Guid? FirstLineOwnerId { get; set; }

    public Guid ObligationId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid? RiskRatingId { get; set; }

    public virtual AppUser? ApplicabilityDecidedBy { get; set; }

    public virtual Membership? ApplicabilityDecidedByNavigation { get; set; }

    public virtual ICollection<ComplianceAssessment> ComplianceAssessments { get; set; } = new List<ComplianceAssessment>();

    public virtual AppUser? ComplianceContact { get; set; }

    public virtual Membership? ComplianceContactNavigation { get; set; }

    public virtual ComplianceStatus ComplianceStatus { get; set; } = null!;

    public virtual ICollection<DutyOccurrence> DutyOccurrences { get; set; } = new List<DutyOccurrence>();

    public virtual AppUser? FirstLineOwner { get; set; }

    public virtual Membership? FirstLineOwnerNavigation { get; set; }

    public virtual ICollection<Gap> Gaps { get; set; } = new List<Gap>();

    public virtual ICollection<InternalLink> InternalLinks { get; set; } = new List<InternalLink>();

    public virtual ICollection<Interpretation> Interpretations { get; set; } = new List<Interpretation>();

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual Team? OwnerTeam { get; set; }

    public virtual ICollection<Participant> Participants { get; set; } = new List<Participant>();

    public virtual RiskRating? RiskRating { get; set; }

    public virtual ICollection<TenantObligationScope> TenantObligationScopes { get; set; } = new List<TenantObligationScope>();
}
