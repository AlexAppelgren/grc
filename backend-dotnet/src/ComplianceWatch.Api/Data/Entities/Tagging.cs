using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Tagging
{
    public Guid Id { get; set; }

    public string SubjectType { get; set; } = null!;

    public Guid SubjectId { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid TagId { get; set; }

    public virtual TenantTag Tag { get; set; } = null!;
}
