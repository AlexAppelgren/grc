using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class CaseAction
{
    public Guid Id { get; set; }

    public string Title { get; set; } = null!;

    public DateOnly DueDate { get; set; }

    public DateTime? DoneAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? RemovedAt { get; set; }

    public int Version { get; set; }

    public Guid CreatedById { get; set; }

    public Guid? DoneById { get; set; }

    public Guid OwnerId { get; set; }

    public Guid? RemovedById { get; set; }

    public Guid CaseId { get; set; }

    public virtual ChangeCase Case { get; set; } = null!;

    public virtual AppUser CreatedBy { get; set; } = null!;

    public virtual Membership CreatedByNavigation { get; set; } = null!;

    public virtual AppUser? DoneBy { get; set; }

    public virtual Membership? DoneByNavigation { get; set; }

    public virtual AppUser Owner { get; set; } = null!;

    public virtual Membership OwnerNavigation { get; set; } = null!;

    public virtual AppUser? RemovedBy { get; set; }

    public virtual Membership? RemovedByNavigation { get; set; }
}
