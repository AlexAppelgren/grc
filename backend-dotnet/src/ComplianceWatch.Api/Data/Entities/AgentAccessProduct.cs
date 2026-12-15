using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AgentAccessProduct
{
    public Guid Id { get; set; }

    public Guid AgentAccessId { get; set; }

    public Guid ProductId { get; set; }

    public virtual AgentAccess AgentAccess { get; set; } = null!;

    public virtual TenantProduct Product { get; set; } = null!;
}
