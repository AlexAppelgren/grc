using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationTerm
{
    public Guid Id { get; set; }

    public Guid ObligationId { get; set; }

    public Guid TermId { get; set; }

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual TaxonomyTerm Term { get; set; } = null!;
}
