using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationTitle
{
    public Guid Id { get; set; }

    public string Text { get; set; } = null!;

    public bool IsOriginal { get; set; }

    public bool IsMachine { get; set; }

    public string LanguageId { get; set; } = null!;

    public Guid ObligationId { get; set; }

    public virtual Language Language { get; set; } = null!;

    public virtual Obligation Obligation { get; set; } = null!;
}
