using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class CalendarFeed
{
    public Guid Id { get; set; }

    public string TokenPrefix { get; set; } = null!;

    public string TokenHash { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? LastUsedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public Guid UserId { get; set; }

    public virtual AppUser User { get; set; } = null!;
}
