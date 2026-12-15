using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Feedback
{
    public Guid Id { get; set; }

    public int Number { get; set; }

    public Guid CategoryId { get; set; }

    public Guid StatusId { get; set; }

    public string Title { get; set; } = null!;

    public string Description { get; set; } = null!;

    public string PagePath { get; set; } = null!;

    public string AppVersion { get; set; } = null!;

    public string UserAgent { get; set; } = null!;

    public Guid CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public string Response { get; set; } = null!;

    public Guid? RespondedById { get; set; }

    public DateTime? RespondedAt { get; set; }

    public int Version { get; set; }

    public virtual FeedbackCategory Category { get; set; } = null!;

    public virtual AppUser CreatedBy { get; set; } = null!;

    public virtual AppUser? RespondedBy { get; set; }

    public virtual FeedbackStatus Status { get; set; } = null!;
}
