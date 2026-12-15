using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class LicenceServiceTerm
{
    public Guid Id { get; set; }

    public Guid LicenceId { get; set; }

    public Guid TermId { get; set; }

    public virtual Licence Licence { get; set; } = null!;

    public virtual TaxonomyTerm Term { get; set; } = null!;
}
