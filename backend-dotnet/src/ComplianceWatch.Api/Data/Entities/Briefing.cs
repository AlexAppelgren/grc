using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Briefing
{
    public Guid Id { get; set; }

    public DateOnly WeekStart { get; set; }

    public DateTime GeneratedAt { get; set; }

    public DateTime? EmailSentAt { get; set; }

    public virtual ICollection<BriefingItem> BriefingItems { get; set; } = new List<BriefingItem>();
}
