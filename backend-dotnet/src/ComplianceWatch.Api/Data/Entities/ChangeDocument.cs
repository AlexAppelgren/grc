using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ChangeDocument
{
    public Guid Id { get; set; }

    public string Url { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string Publisher { get; set; } = null!;

    public DateTime? FetchedAt { get; set; }

    public string ContentHash { get; set; } = null!;

    public bool IsPrimary { get; set; }

    public bool IsDuplicate { get; set; }

    public List<string> RiskFlags { get; set; } = null!;

    public Guid ChangeId { get; set; }

    public virtual RegulatoryChange Change { get; set; } = null!;
}
