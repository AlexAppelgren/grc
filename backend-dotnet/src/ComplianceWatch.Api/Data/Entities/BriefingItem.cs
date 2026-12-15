using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class BriefingItem
{
    public Guid Id { get; set; }

    public int Rank { get; set; }

    public Guid BriefingId { get; set; }

    public Guid CaseId { get; set; }

    public virtual Briefing Briefing { get; set; } = null!;

    public virtual ChangeCase Case { get; set; } = null!;
}
