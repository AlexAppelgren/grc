using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Source
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;

    public string Url { get; set; } = null!;

    public string CheckFrequency { get; set; } = null!;

    public bool Active { get; set; }

    public Guid? AuthorityId { get; set; }

    public Guid KindId { get; set; }

    public bool Private { get; set; }

    public virtual Authority? Authority { get; set; }

    public virtual SourceKind Kind { get; set; } = null!;

    public virtual ICollection<ResearchRequest> ResearchRequests { get; set; } = new List<ResearchRequest>();

    public virtual ICollection<SourceCheck> SourceChecks { get; set; } = new List<SourceCheck>();
}
