using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantReach
{
    public Guid Id { get; set; }

    public bool Enabled { get; set; }

    public DateTime? ChangedAt { get; set; }

    public Guid? ChangedById { get; set; }

    public Guid? RequestId { get; set; }

    public virtual AppUser? ChangedBy { get; set; }

    public virtual Membership? ChangedByNavigation { get; set; }

    public virtual TenantReachRequest? Request { get; set; }
}
