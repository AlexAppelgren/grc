using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class CaseObligationLink
{
    public Guid Id { get; set; }

    public string Decision { get; set; } = null!;

    public DateTime DecidedAt { get; set; }

    public Guid? DecidedById { get; set; }

    public Guid ObligationId { get; set; }

    public Guid CaseId { get; set; }

    public virtual ChangeCase Case { get; set; } = null!;

    public virtual AppUser? DecidedBy { get; set; }

    public virtual Membership? DecidedByNavigation { get; set; }

    public virtual Obligation Obligation { get; set; } = null!;
}
