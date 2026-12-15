using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class FootprintChangeScopeItem
{
    public Guid Id { get; set; }

    public string Action { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid RequestId { get; set; }

    public Guid ScopeItemId { get; set; }

    public virtual FootprintChangeRequest Request { get; set; } = null!;

    public virtual ScopeItem ScopeItem { get; set; } = null!;
}
