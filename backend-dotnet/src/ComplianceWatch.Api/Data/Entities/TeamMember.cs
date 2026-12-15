using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TeamMember
{
    public Guid Id { get; set; }

    public Guid TeamId { get; set; }

    public Guid UserId { get; set; }

    public virtual Team Team { get; set; } = null!;

    public virtual AppUser User { get; set; } = null!;

    public virtual Membership UserNavigation { get; set; } = null!;
}
