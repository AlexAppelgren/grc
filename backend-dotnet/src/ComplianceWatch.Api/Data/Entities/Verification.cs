using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Verification
{
    public Guid Id { get; set; }

    public string SubjectType { get; set; } = null!;

    public Guid SubjectId { get; set; }

    public DateTime VerifiedAt { get; set; }

    public string Outcome { get; set; } = null!;

    public string Note { get; set; } = null!;

    public Guid? VerifiedById { get; set; }

    public virtual AppUser? VerifiedBy { get; set; }
}
