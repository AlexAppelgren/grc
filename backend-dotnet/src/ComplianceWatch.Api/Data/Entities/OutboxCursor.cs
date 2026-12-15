using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class OutboxCursor
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;

    public DateTime? LastCreated { get; set; }

    public Guid? LastId { get; set; }

    public DateTime? RetryNotBefore { get; set; }

    public DateTime Updated { get; set; }
}
