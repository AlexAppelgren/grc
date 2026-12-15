using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class MembershipRole
{
    public Guid Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid MembershipId { get; set; }

    public Guid RoleId { get; set; }

    public virtual Membership Membership { get; set; } = null!;

    public virtual TenantRole Role { get; set; } = null!;
}
