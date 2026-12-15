using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ExportJob
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public Guid? SubjectId { get; set; }

    public string Format { get; set; } = null!;

    public string Filters { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? StorageKey { get; set; }

    public string? ContentHash { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public DateTime? DownloadedAt { get; set; }

    public string Error { get; set; } = null!;

    public Guid RequestedById { get; set; }

    public virtual AppUser RequestedBy { get; set; } = null!;
}
