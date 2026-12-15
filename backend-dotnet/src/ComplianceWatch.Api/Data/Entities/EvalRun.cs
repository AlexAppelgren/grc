using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class EvalRun
{
    public Guid Id { get; set; }

    public DateTime RunAt { get; set; }

    public string Config { get; set; } = null!;

    public string Metrics { get; set; } = null!;

    public string Results { get; set; } = null!;
}
