using System;
using System.Collections.Generic;
using System.Net;

namespace ComplianceWatch.Data.Entities;

public partial class LoginEvent
{
    public long Id { get; set; }

    public DateTime OccurredAt { get; set; }

    public string Email { get; set; } = null!;

    public string Method { get; set; } = null!;

    public string Event { get; set; } = null!;

    public bool Success { get; set; }

    public string FailureReason { get; set; } = null!;

    public IPAddress? Ip { get; set; }

    public string UserAgent { get; set; } = null!;

    public Guid? UserId { get; set; }

    public Guid? MachinePrincipalId { get; set; }

    public virtual MachinePrincipal? MachinePrincipal { get; set; }

    public virtual AppUser? User { get; set; }
}
