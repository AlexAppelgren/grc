using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Provision
{
    public Guid Id { get; set; }

    public string StableKey { get; set; } = null!;

    public string RefLabel { get; set; } = null!;

    public string Heading { get; set; } = null!;

    public string Path { get; set; } = null!;

    public int SortOrder { get; set; }

    public string Status { get; set; } = null!;

    public Guid InstrumentId { get; set; }

    public Guid? ParentId { get; set; }

    public Guid KindId { get; set; }

    public virtual Instrument Instrument { get; set; } = null!;

    public virtual ICollection<Provision> InverseParent { get; set; } = new List<Provision>();

    public virtual ProvisionKind Kind { get; set; } = null!;

    public virtual ICollection<ObligationProvision> ObligationProvisions { get; set; } = new List<ObligationProvision>();

    public virtual Provision? Parent { get; set; }

    public virtual ICollection<ProvisionVersion> ProvisionVersions { get; set; } = new List<ProvisionVersion>();
}
