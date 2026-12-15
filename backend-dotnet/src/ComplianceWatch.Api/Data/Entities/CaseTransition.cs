using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class CaseTransition
{
    public Guid Id { get; set; }

    public string FromStatus { get; set; } = null!;

    public string ToStatus { get; set; } = null!;

    public DateTime At { get; set; }

    public string Note { get; set; } = null!;

    public Guid? ByUserId { get; set; }

    public Guid CaseId { get; set; }

    public virtual AppUser? ByUser { get; set; }

    public virtual Membership? ByUserNavigation { get; set; }

    public virtual ChangeCase Case { get; set; } = null!;
}
