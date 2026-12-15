using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class DismissalReason
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string? Kind { get; set; }

    public string UsageNote { get; set; } = null!;

    public int SortOrder { get; set; }

    public bool Active { get; set; }

    public bool IsSystem { get; set; }

    public bool IsDefault { get; set; }

    public DateTime Created { get; set; }

    public int Version { get; set; }

    public virtual ICollection<ChangeCase> ChangeCases { get; set; } = new List<ChangeCase>();

    public virtual ICollection<DismissalReasonLabel> DismissalReasonLabels { get; set; } = new List<DismissalReasonLabel>();
}
