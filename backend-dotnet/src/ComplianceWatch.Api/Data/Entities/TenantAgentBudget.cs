using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantAgentBudget
{
    public Guid Id { get; set; }

    public decimal MonthlyCap { get; set; }

    public string Currency { get; set; } = null!;

    public DateTime UpdatedAt { get; set; }

    public Guid? UpdatedById { get; set; }

    public virtual AppUser? UpdatedBy { get; set; }
}
