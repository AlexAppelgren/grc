using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class AgentAccessDepartment
{
    public Guid Id { get; set; }

    public Guid AgentAccessId { get; set; }

    public Guid DepartmentId { get; set; }

    public virtual AgentAccess AgentAccess { get; set; } = null!;

    public virtual OrgUnit Department { get; set; } = null!;
}
