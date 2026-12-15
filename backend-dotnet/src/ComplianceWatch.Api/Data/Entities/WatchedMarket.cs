using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class WatchedMarket
{
    public Guid Id { get; set; }

    public DateTime AddedAt { get; set; }

    public Guid? AddedById { get; set; }

    public Guid JurisdictionId { get; set; }

    public virtual AppUser? AddedBy { get; set; }

    public virtual Jurisdiction Jurisdiction { get; set; } = null!;
}
