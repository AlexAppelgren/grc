using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class InternalItem
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;

    public string Reference { get; set; } = null!;

    public string Url { get; set; } = null!;

    public string ExternalSystem { get; set; } = null!;

    public string ExternalRef { get; set; } = null!;

    public DateOnly? LastReviewedOn { get; set; }

    public DateOnly? NextReviewOn { get; set; }

    public bool Active { get; set; }

    public Guid? OrgUnitId { get; set; }

    public Guid KindId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid? OwnerUserId { get; set; }

    public virtual ICollection<InternalLink> InternalLinks { get; set; } = new List<InternalLink>();

    public virtual LinkKind Kind { get; set; } = null!;

    public virtual OrgUnit? OrgUnit { get; set; }

    public virtual Team? OwnerTeam { get; set; }

    public virtual AppUser? OwnerUser { get; set; }

    public virtual Membership? OwnerUserNavigation { get; set; }
}
