using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class EmailMessage
{
    public Guid Id { get; set; }

    public string ToEmail { get; set; } = null!;

    public string Template { get; set; } = null!;

    public string Subject { get; set; } = null!;

    public string? SubjectType { get; set; }

    public Guid? SubjectId { get; set; }

    public string Status { get; set; } = null!;

    public string ProviderMessageId { get; set; } = null!;

    public DateTime QueuedAt { get; set; }

    public DateTime? SentAt { get; set; }

    public DateOnly SentOn { get; set; }

    public string Error { get; set; } = null!;

    public Guid? UserId { get; set; }

    public virtual AppUser? User { get; set; }

    public virtual Membership? UserNavigation { get; set; }
}
