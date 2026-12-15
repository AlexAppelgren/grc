using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class EntityScopeExclusion
{
    public Guid Id { get; set; }

    public DateTime AddedAt { get; set; }

    public Guid RequestId { get; set; }

    public Guid TermId { get; set; }

    public Guid? AddedById { get; set; }

    public Guid OrgUnitId { get; set; }

    public virtual AppUser? AddedBy { get; set; }

    public virtual OrgUnit OrgUnit { get; set; } = null!;

    public virtual FootprintChangeRequest Request { get; set; } = null!;

    public virtual TaxonomyTerm Term { get; set; } = null!;
}
