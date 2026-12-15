using System;
using System.Collections.Generic;
using System.Net;

namespace ComplianceWatch.Data.Entities;

public partial class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public byte[] Ticket { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime LastSeenAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public string RevokedReason { get; set; } = null!;

    public IPAddress? Ip { get; set; }

    public string UserAgent { get; set; } = null!;

    public virtual ICollection<StepUpEvent> StepUpEvents { get; set; } = new List<StepUpEvent>();

    public virtual AppUser User { get; set; } = null!;
}
