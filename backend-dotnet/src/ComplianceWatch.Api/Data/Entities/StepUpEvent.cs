using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class StepUpEvent
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid SessionId { get; set; }

    public string Acrs { get; set; } = null!;

    public DateTime AuthTime { get; set; }

    public DateTime Created { get; set; }

    public virtual UserSession Session { get; set; } = null!;

    public virtual AppUser User { get; set; } = null!;
}
