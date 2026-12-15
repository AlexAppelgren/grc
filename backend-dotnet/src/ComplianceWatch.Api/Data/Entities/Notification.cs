using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Notification
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public string SubjectType { get; set; } = null!;

    public Guid SubjectId { get; set; }

    public string Title { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? ReadAt { get; set; }

    public DateTime? EmailedAt { get; set; }

    public Guid? OnBehalfOfId { get; set; }

    public Guid UserId { get; set; }

    public virtual AppUser? OnBehalfOf { get; set; }

    public virtual Membership? OnBehalfOfNavigation { get; set; }

    public virtual AppUser User { get; set; } = null!;

    public virtual Membership UserNavigation { get; set; } = null!;
}
