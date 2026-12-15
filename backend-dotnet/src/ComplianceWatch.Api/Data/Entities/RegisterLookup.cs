using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class RegisterLookup
{
    public Guid Id { get; set; }

    public string Query { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string Error { get; set; } = null!;

    public string Result { get; set; } = null!;

    public Guid RequestedById { get; set; }

    public virtual AppUser RequestedBy { get; set; } = null!;

    public virtual Membership RequestedByNavigation { get; set; } = null!;
}
