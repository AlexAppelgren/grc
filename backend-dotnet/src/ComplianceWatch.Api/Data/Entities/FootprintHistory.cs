using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class FootprintHistory
{
    public long Id { get; set; }

    public string Action { get; set; } = null!;

    public DateTime ChangedAt { get; set; }

    public Guid? StepUpEventId { get; set; }

    public string Reason { get; set; } = null!;

    public Guid? RequestId { get; set; }

    public Guid? ScopeItemId { get; set; }

    public Guid? TermId { get; set; }

    public Guid? ChangedById { get; set; }

    public Guid? OrgUnitId { get; set; }

    public virtual AppUser? ChangedBy { get; set; }

    public virtual OrgUnit? OrgUnit { get; set; }

    public virtual FootprintChangeRequest? Request { get; set; }

    public virtual ScopeItem? ScopeItem { get; set; }

    public virtual TaxonomyTerm? Term { get; set; }
}
