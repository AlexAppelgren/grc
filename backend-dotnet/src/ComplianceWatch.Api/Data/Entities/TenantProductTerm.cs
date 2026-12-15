using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class TenantProductTerm
{
    public Guid Id { get; set; }

    public Guid ProductId { get; set; }

    public Guid TermId { get; set; }

    public virtual TenantProduct Product { get; set; } = null!;

    public virtual TaxonomyTerm Term { get; set; } = null!;
}
