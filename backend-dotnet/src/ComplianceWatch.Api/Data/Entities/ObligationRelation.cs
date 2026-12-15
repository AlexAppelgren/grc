using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationRelation
{
    public Guid Id { get; set; }

    public Guid FromObligationId { get; set; }

    public Guid ToObligationId { get; set; }

    public Guid RelationTypeId { get; set; }

    public virtual Obligation FromObligation { get; set; } = null!;

    public virtual RelationType RelationType { get; set; } = null!;

    public virtual Obligation ToObligation { get; set; } = null!;
}
