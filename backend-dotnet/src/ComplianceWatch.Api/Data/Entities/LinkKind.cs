using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class LinkKind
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

    public virtual ICollection<InternalItem> InternalItems { get; set; } = new List<InternalItem>();

    public virtual ICollection<LinkKindLabel> LinkKindLabels { get; set; } = new List<LinkKindLabel>();
}
