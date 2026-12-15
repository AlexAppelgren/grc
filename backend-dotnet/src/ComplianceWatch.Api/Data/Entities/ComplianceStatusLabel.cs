using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ComplianceStatusLabel
{
    public Guid Id { get; set; }

    public string Language { get; set; } = null!;

    public string Text { get; set; } = null!;

    public bool IsOriginal { get; set; }

    public bool IsMachine { get; set; }

    public Guid VocabularyId { get; set; }

    public virtual ComplianceStatus Vocabulary { get; set; } = null!;
}
