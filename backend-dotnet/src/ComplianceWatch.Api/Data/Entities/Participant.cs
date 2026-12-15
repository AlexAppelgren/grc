using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Participant
{
    public Guid Id { get; set; }

    public DateTime AddedAt { get; set; }

    public DateTime? RemovedAt { get; set; }

    public Guid AddedById { get; set; }

    public Guid? CaseId { get; set; }

    public Guid? RemovedById { get; set; }

    public Guid? TeamId { get; set; }

    public Guid? TenantObligationId { get; set; }

    public Guid? UserId { get; set; }

    public virtual AppUser AddedBy { get; set; } = null!;

    public virtual Membership AddedByNavigation { get; set; } = null!;

    public virtual ChangeCase? Case { get; set; }

    public virtual AppUser? RemovedBy { get; set; }

    public virtual Membership? RemovedByNavigation { get; set; }

    public virtual Team? Team { get; set; }

    public virtual TenantObligation? TenantObligation { get; set; }

    public virtual AppUser? User { get; set; }

    public virtual Membership? UserNavigation { get; set; }
}
