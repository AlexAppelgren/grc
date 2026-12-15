using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ScopeItem
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Description { get; set; } = null!;

    public string OfficialReference { get; set; } = null!;

    public string SourceUrl { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid RegimeTermId { get; set; }

    public Guid JurisdictionId { get; set; }

    public virtual ICollection<FootprintChangeScopeItem> FootprintChangeScopeItems { get; set; } = new List<FootprintChangeScopeItem>();

    public virtual ICollection<FootprintHistory> FootprintHistories { get; set; } = new List<FootprintHistory>();

    public virtual Jurisdiction Jurisdiction { get; set; } = null!;

    public virtual TaxonomyTerm RegimeTerm { get; set; } = null!;

    public virtual ResearchRequest? ResearchRequest { get; set; }
}
