using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ObligationProvision
{
    public Guid Id { get; set; }

    public Guid ObligationId { get; set; }

    public Guid ProvisionId { get; set; }

    public virtual Obligation Obligation { get; set; } = null!;

    public virtual Provision Provision { get; set; } = null!;
}
