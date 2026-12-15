using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationTag
{
    public Guid Id { get; set; }

    public Guid ObligationId { get; set; }

    public Guid TagId { get; set; }

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual LibraryTag Tag { get; set; } = null!;
}
