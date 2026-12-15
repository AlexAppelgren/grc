using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class CommentRevision
{
    public Guid Id { get; set; }

    public string Body { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid CommentId { get; set; }

    public Guid EditedById { get; set; }

    public virtual Comment Comment { get; set; } = null!;

    public virtual AppUser EditedBy { get; set; } = null!;

    public virtual Membership EditedByNavigation { get; set; } = null!;
}
