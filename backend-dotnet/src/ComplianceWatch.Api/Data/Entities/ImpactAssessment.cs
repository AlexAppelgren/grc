using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ImpactAssessment
{
    public Guid Id { get; set; }

    public string Applies { get; set; } = null!;

    public string Why { get; set; } = null!;

    public string WhatMustChange { get; set; } = null!;

    public DateOnly? InternalDeadline { get; set; }

    public bool Saved { get; set; }

    public DateTime? SavedAt { get; set; }

    public int Version { get; set; }

    public Guid CaseId { get; set; }

    public Guid? EffortId { get; set; }

    public Guid? SavedById { get; set; }

    public virtual ChangeCase Case { get; set; } = null!;

    public virtual EffortSize? Effort { get; set; }

    public virtual AppUser? SavedBy { get; set; }

    public virtual Membership? SavedByNavigation { get; set; }
}
