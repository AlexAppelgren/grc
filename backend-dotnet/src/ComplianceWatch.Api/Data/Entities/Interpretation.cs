using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Interpretation
{
    public Guid Id { get; set; }

    public int VersionNumber { get; set; }

    public string Body { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? SupersededAt { get; set; }

    public Guid AuthorId { get; set; }

    public Guid TenantObligationId { get; set; }

    public virtual AppUser Author { get; set; } = null!;

    public virtual Membership AuthorNavigation { get; set; } = null!;

    public virtual TenantObligation TenantObligation { get; set; } = null!;
}
