using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ComplianceStatus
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

    public int Ordinal { get; set; }

    public virtual ICollection<ComplianceAssessment> ComplianceAssessments { get; set; } = new List<ComplianceAssessment>();

    public virtual ICollection<ComplianceStatusLabel> ComplianceStatusLabels { get; set; } = new List<ComplianceStatusLabel>();

    public virtual ICollection<SoaUnit> SoaUnits { get; set; } = new List<SoaUnit>();

    public virtual ICollection<TenantObligationScope> TenantObligationScopes { get; set; } = new List<TenantObligationScope>();

    public virtual ICollection<TenantObligation> TenantObligations { get; set; } = new List<TenantObligation>();
}
