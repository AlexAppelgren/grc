using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantObligationScope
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

    public Guid ComplianceStatusId { get; set; }

    public Guid OrgUnitId { get; set; }

    public Guid? OwnerId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid? ProductId { get; set; }

    public Guid? RiskRatingId { get; set; }

    public Guid TenantObligationId { get; set; }

    public virtual AppUser? ApplicabilityDecidedBy { get; set; }

    public virtual Membership? ApplicabilityDecidedByNavigation { get; set; }

    public virtual ICollection<ComplianceAssessment> ComplianceAssessments { get; set; } = new List<ComplianceAssessment>();

    public virtual ComplianceStatus ComplianceStatus { get; set; } = null!;

    public virtual OrgUnit OrgUnit { get; set; } = null!;

    public virtual AppUser? Owner { get; set; }

    public virtual Membership? OwnerNavigation { get; set; }

    public virtual Team? OwnerTeam { get; set; }

    public virtual TenantProduct? Product { get; set; }

    public virtual RiskRating? RiskRating { get; set; }

    public virtual ICollection<SoaUnit> SoaUnits { get; set; } = new List<SoaUnit>();

    public virtual TenantObligation TenantObligation { get; set; } = null!;
}
