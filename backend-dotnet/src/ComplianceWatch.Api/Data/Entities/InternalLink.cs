using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class InternalLink
{
    public Guid Id { get; set; }

    public string Label { get; set; } = null!;

    public string Url { get; set; } = null!;

    public string ExternalRef { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? RemovedAt { get; set; }

    public Guid CreatedById { get; set; }

    public Guid? InternalItemId { get; set; }

    public Guid? RemovedById { get; set; }

    public Guid TenantObligationId { get; set; }

    public virtual AppUser CreatedBy { get; set; } = null!;

    public virtual Membership CreatedByNavigation { get; set; } = null!;

    public virtual InternalItem? InternalItem { get; set; }

    public virtual AppUser? RemovedBy { get; set; }

    public virtual Membership? RemovedByNavigation { get; set; }

    public virtual TenantObligation TenantObligation { get; set; } = null!;
}
