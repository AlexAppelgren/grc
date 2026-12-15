using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ProblemReport
{
    public Guid Id { get; set; }

    public string SubjectType { get; set; } = null!;

    public Guid SubjectId { get; set; }

    public string Text { get; set; } = null!;

    public int? VersionNumber { get; set; }

    public string Status { get; set; } = null!;

    public string ResolutionNote { get; set; } = null!;

    public DateTime? ClosedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public string? LanguageId { get; set; }

    public Guid? ClosedById { get; set; }

    public Guid ReporterId { get; set; }

    public virtual AppUser? ClosedBy { get; set; }

    public virtual Language? Language { get; set; }

    public virtual AppUser Reporter { get; set; } = null!;
}
