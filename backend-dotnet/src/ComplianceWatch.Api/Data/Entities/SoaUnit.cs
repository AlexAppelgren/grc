using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class SoaUnit
{
    public Guid Id { get; set; }

    public string Reference { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string Applicability { get; set; } = null!;

    public string ApplicabilityReason { get; set; } = null!;

    public DateTime? ApplicabilityDecidedAt { get; set; }

    public string StatusNote { get; set; } = null!;

    public int Version { get; set; }

    public DateTime? RemovedAt { get; set; }

    public Guid? ApplicabilityDecidedById { get; set; }

    public Guid ComplianceStatusId { get; set; }

    public Guid? RemovedById { get; set; }

    public Guid ScopeId { get; set; }

    public virtual AppUser? ApplicabilityDecidedBy { get; set; }

    public virtual Membership? ApplicabilityDecidedByNavigation { get; set; }

    public virtual ComplianceStatus ComplianceStatus { get; set; } = null!;

    public virtual ICollection<Gap> Gaps { get; set; } = new List<Gap>();

    public virtual AppUser? RemovedBy { get; set; }

    public virtual Membership? RemovedByNavigation { get; set; }

    public virtual TenantObligationScope Scope { get; set; } = null!;
}
