using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class SecurityPolicy
{
    public Guid Id { get; set; }

    public string CredentialPolicy { get; set; } = null!;

    public string AllowedAuthenticators { get; set; } = null!;

    public DateOnly? DeviceBoundFrom { get; set; }

    public int? SessionIdleMinutes { get; set; }

    public int? SessionAbsoluteHours { get; set; }

    public DateTime UpdatedAt { get; set; }

    public Guid? UpdatedById { get; set; }

    public virtual AppUser? UpdatedBy { get; set; }

    public virtual Membership? UpdatedByNavigation { get; set; }
}
