using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class PlatformRoleAssignment
{
    public Guid Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid RoleId { get; set; }

    public Guid UserId { get; set; }

    public virtual PlatformRole Role { get; set; } = null!;

    public virtual AppUser User { get; set; } = null!;
}
