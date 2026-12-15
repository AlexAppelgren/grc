using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class PlatformRole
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

    public List<string> Permissions { get; set; } = null!;

    public string? EntraAppRole { get; set; }

    public virtual ICollection<PlatformRoleAssignment> PlatformRoleAssignments { get; set; } = new List<PlatformRoleAssignment>();

    public virtual ICollection<PlatformRoleLabel> PlatformRoleLabels { get; set; } = new List<PlatformRoleLabel>();
}
