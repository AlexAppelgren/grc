using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class CommentMention
{
    public Guid Id { get; set; }

    public Guid CommentId { get; set; }

    public Guid UserId { get; set; }

    public virtual Comment Comment { get; set; } = null!;

    public virtual AppUser User { get; set; } = null!;

    public virtual Membership UserNavigation { get; set; } = null!;
}
