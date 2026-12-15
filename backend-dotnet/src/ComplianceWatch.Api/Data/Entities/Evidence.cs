using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Evidence
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string StorageKey { get; set; } = null!;

    public string Url { get; set; } = null!;

    public string ContentHash { get; set; } = null!;

    public long? SizeBytes { get; set; }

    public string MimeType { get; set; } = null!;

    public DateTime UploadedAt { get; set; }

    public DateTime? RemovedAt { get; set; }

    public string ScanState { get; set; } = null!;

    public DateTime? ScannedAt { get; set; }

    public Guid CaseId { get; set; }

    public Guid UploadedById { get; set; }

    public virtual ChangeCase Case { get; set; } = null!;

    public virtual AppUser UploadedBy { get; set; } = null!;

    public virtual Membership UploadedByNavigation { get; set; } = null!;
}
