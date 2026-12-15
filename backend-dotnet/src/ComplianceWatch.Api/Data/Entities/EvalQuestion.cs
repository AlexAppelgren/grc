using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class EvalQuestion
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string Question { get; set; } = null!;

    public List<string> Expected { get; set; } = null!;

    public string MatchKind { get; set; } = null!;

    public DateOnly? AsOf { get; set; }

    public string Via { get; set; } = null!;

    public string Notes { get; set; } = null!;

    public bool Active { get; set; }

    public string Lang { get; set; } = null!;

    public virtual Language LangNavigation { get; set; } = null!;
}
