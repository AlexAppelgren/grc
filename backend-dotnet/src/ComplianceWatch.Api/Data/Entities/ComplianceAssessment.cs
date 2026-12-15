using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ComplianceAssessment
{
    public Guid Id { get; set; }

    public string Method { get; set; } = null!;

    public string Rationale { get; set; } = null!;

    public DateOnly? NextReviewDate { get; set; }

    public DateTime AssessedAt { get; set; }

    public Guid AssessedById { get; set; }

    public Guid? RiskRatingId { get; set; }

    public Guid StatusId { get; set; }

    public Guid TenantObligationId { get; set; }

    public Guid? ScopeId { get; set; }

    public virtual AppUser AssessedBy { get; set; } = null!;

    public virtual Membership AssessedByNavigation { get; set; } = null!;

    public virtual RiskRating? RiskRating { get; set; }

    public virtual TenantObligationScope? Scope { get; set; }

    public virtual ComplianceStatus Status { get; set; } = null!;

    public virtual TenantObligation TenantObligation { get; set; } = null!;
}
