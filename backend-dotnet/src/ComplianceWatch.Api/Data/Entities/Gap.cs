using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Gap
{
    public Guid Id { get; set; }

    public string Title { get; set; } = null!;

    public string Description { get; set; } = null!;

    public DateTime IdentifiedAt { get; set; }

    public DateOnly? TargetDate { get; set; }

    public string Remediation { get; set; } = null!;

    public string AcceptanceNote { get; set; } = null!;

    public DateTime? AcceptanceRequestedAt { get; set; }

    public DateTime? AcceptedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public int Version { get; set; }

    public Guid? AcceptanceReasonId { get; set; }

    public Guid? AcceptanceRequestedById { get; set; }

    public Guid? AcceptedById { get; set; }

    public Guid? ClosedById { get; set; }

    public Guid IdentifiedById { get; set; }

    public Guid? OrgUnitId { get; set; }

    public Guid? OwnerId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid SeverityId { get; set; }

    public Guid SourceId { get; set; }

    public Guid StatusId { get; set; }

    public Guid? UnitId { get; set; }

    public Guid TenantObligationId { get; set; }

    public virtual RiskAcceptanceReason? AcceptanceReason { get; set; }

    public virtual AppUser? AcceptanceRequestedBy { get; set; }

    public virtual Membership? AcceptanceRequestedByNavigation { get; set; }

    public virtual AppUser? AcceptedBy { get; set; }

    public virtual Membership? AcceptedByNavigation { get; set; }

    public virtual AppUser? ClosedBy { get; set; }

    public virtual Membership? ClosedByNavigation { get; set; }

    public virtual AppUser IdentifiedBy { get; set; } = null!;

    public virtual Membership IdentifiedByNavigation { get; set; } = null!;

    public virtual OrgUnit? OrgUnit { get; set; }

    public virtual AppUser? Owner { get; set; }

    public virtual Membership? OwnerNavigation { get; set; }

    public virtual Team? OwnerTeam { get; set; }

    public virtual RiskRating Severity { get; set; } = null!;

    public virtual GapSource Source { get; set; } = null!;

    public virtual GapStatus Status { get; set; } = null!;

    public virtual TenantObligation TenantObligation { get; set; } = null!;

    public virtual SoaUnit? Unit { get; set; }
}
