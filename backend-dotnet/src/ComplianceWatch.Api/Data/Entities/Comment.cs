using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Comment
{
    public Guid Id { get; set; }

    public string SubjectType { get; set; } = null!;

    public Guid SubjectId { get; set; }

    public string Body { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? EditedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public Guid AuthorId { get; set; }

    public virtual AppUser Author { get; set; } = null!;

    public virtual Membership AuthorNavigation { get; set; } = null!;

    public virtual ICollection<CommentMention> CommentMentions { get; set; } = new List<CommentMention>();

    public virtual ICollection<CommentRevision> CommentRevisions { get; set; } = new List<CommentRevision>();
}
