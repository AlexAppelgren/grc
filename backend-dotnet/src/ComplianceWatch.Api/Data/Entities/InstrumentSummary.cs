using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class InstrumentSummary
{
    public Guid Id { get; set; }

    public string Text { get; set; } = null!;

    public bool IsOriginal { get; set; }

    public bool IsMachine { get; set; }

    public Guid InstrumentId { get; set; }

    public string LanguageId { get; set; } = null!;

    public virtual Instrument Instrument { get; set; } = null!;

    public virtual Language Language { get; set; } = null!;
}
