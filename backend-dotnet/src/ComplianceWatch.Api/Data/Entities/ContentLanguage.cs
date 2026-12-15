using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ContentLanguage
{
    public Guid Id { get; set; }

    public int SortOrder { get; set; }

    public Guid LanguageId { get; set; }

    public virtual Language Language { get; set; } = null!;
}
