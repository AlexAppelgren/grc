using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class DutyOccurrence
{
    public Guid Id { get; set; }

    public DateOnly DueDate { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? CompletedAt { get; set; }

    public string Note { get; set; } = null!;

    public int Version { get; set; }

    public Guid? CompletedById { get; set; }

    public Guid? OrgUnitId { get; set; }

    public Guid? OwnerId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid RecurringDutyId { get; set; }

    public Guid TenantObligationId { get; set; }

    public virtual AppUser? CompletedBy { get; set; }

    public virtual Membership? CompletedByNavigation { get; set; }

    public virtual OrgUnit? OrgUnit { get; set; }

    public virtual AppUser? Owner { get; set; }

    public virtual Membership? OwnerNavigation { get; set; }

    public virtual Team? OwnerTeam { get; set; }

    public virtual RecurringDuty RecurringDuty { get; set; } = null!;

    public virtual TenantObligation TenantObligation { get; set; } = null!;
}
