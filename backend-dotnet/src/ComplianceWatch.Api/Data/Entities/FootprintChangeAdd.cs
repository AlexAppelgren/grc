using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class FootprintChangeAdd
{
    public Guid Id { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid RequestId { get; set; }

    public Guid TermId { get; set; }

    public virtual FootprintChangeRequest Request { get; set; } = null!;

    public virtual TaxonomyTerm Term { get; set; } = null!;
}
