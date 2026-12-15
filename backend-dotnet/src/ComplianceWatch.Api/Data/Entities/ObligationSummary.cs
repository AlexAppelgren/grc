using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationSummary
{
    public Guid Id { get; set; }

    public string Text { get; set; } = null!;

    public bool IsOriginal { get; set; }

    public bool IsMachine { get; set; }

    public string LanguageId { get; set; } = null!;

    public Guid VersionId { get; set; }

    public virtual Language Language { get; set; } = null!;

    public virtual ObligationVersion Version { get; set; } = null!;
}
