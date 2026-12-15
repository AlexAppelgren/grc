using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class FootprintChangeRequest
{
    public Guid Id { get; set; }

    public DateTime RequestedAt { get; set; }

    public string Preview { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime? DecidedAt { get; set; }

    public string DecisionNote { get; set; } = null!;

    public bool SoleApprover { get; set; }

    public int Version { get; set; }

    public Guid? DecidedById { get; set; }

    public Guid RequestedById { get; set; }

    public bool RequesterSoleApprover { get; set; }

    public virtual AppUser? DecidedBy { get; set; }

    public virtual ICollection<EntityScopeExclusion> EntityScopeExclusions { get; set; } = new List<EntityScopeExclusion>();

    public virtual ICollection<FootprintChangeAdd> FootprintChangeAdds { get; set; } = new List<FootprintChangeAdd>();

    public virtual ICollection<FootprintChangeEntityTerm> FootprintChangeEntityTerms { get; set; } = new List<FootprintChangeEntityTerm>();

    public virtual ICollection<FootprintChangeRemove> FootprintChangeRemoves { get; set; } = new List<FootprintChangeRemove>();

    public virtual ICollection<FootprintChangeScopeItem> FootprintChangeScopeItems { get; set; } = new List<FootprintChangeScopeItem>();

    public virtual ICollection<FootprintHistory> FootprintHistories { get; set; } = new List<FootprintHistory>();

    public virtual AppUser RequestedBy { get; set; } = null!;
}
