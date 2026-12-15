using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ChangeEvent
{
    public Guid Id { get; set; }

    public string Label { get; set; } = null!;

    public DateOnly? EventDate { get; set; }

    public string DatePrecision { get; set; } = null!;

    public bool Occurred { get; set; }

    public int SortOrder { get; set; }

    public string SourceUrl { get; set; } = null!;

    public Guid ChangeId { get; set; }

    public virtual RegulatoryChange Change { get; set; } = null!;
}
