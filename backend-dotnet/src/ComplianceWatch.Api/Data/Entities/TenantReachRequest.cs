using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantReachRequest
{
    public Guid Id { get; set; }

    public DateTime RequestedAt { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? DecidedAt { get; set; }

    public int Version { get; set; }

    public Guid? DecidedById { get; set; }

    public Guid RequestedById { get; set; }

    public virtual AppUser? DecidedBy { get; set; }

    public virtual Membership? DecidedByNavigation { get; set; }

    public virtual AppUser RequestedBy { get; set; } = null!;

    public virtual Membership RequestedByNavigation { get; set; } = null!;

    public virtual ICollection<TenantReach> TenantReaches { get; set; } = new List<TenantReach>();
}
