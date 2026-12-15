using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class RegisterEntry
{
    public Guid Id { get; set; }

    public string Facts { get; set; } = null!;

    public string SourceUrl { get; set; } = null!;

    public DateTime ReadAt { get; set; }

    public DateTime ChangedAt { get; set; }

    public int Version { get; set; }

    public Guid OrgUnitId { get; set; }

    public Guid AuthorityId { get; set; }

    public virtual Authority Authority { get; set; } = null!;

    public virtual OrgUnit OrgUnit { get; set; } = null!;
}
