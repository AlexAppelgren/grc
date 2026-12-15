using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class ProvisionVersion
{
    public Guid Id { get; set; }

    public int VersionNumber { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public string EffectiveFromPrecision { get; set; } = null!;

    public DateOnly? EffectiveTo { get; set; }

    public string EffectiveToPrecision { get; set; } = null!;

    public string TransitionalNote { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid ProvisionId { get; set; }

    public Guid? AppliedByProposalId { get; set; }

    public virtual Proposal? AppliedByProposal { get; set; }

    public virtual Provision Provision { get; set; } = null!;

    public virtual ProvisionText? ProvisionText { get; set; }
}
