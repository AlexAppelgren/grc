using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class FootprintTerm
{
    public Guid Id { get; set; }

    public DateTime AddedAt { get; set; }

    public Guid TermId { get; set; }

    public Guid? AddedById { get; set; }

    public virtual AppUser? AddedBy { get; set; }

    public virtual TaxonomyTerm Term { get; set; } = null!;
}
