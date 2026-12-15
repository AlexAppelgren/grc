using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Organisation
{
    public Guid Id { get; set; }

    public string Name { get; set; } = null!;

    public string Timezone { get; set; } = null!;

    public bool AiEnabled { get; set; }

    public List<short> ReminderDaysBefore { get; set; } = null!;

    public List<short> ReviewReminderDaysBefore { get; set; } = null!;

    public short EscalateAfterDays { get; set; }

    public string EscalateToRole { get; set; } = null!;

    public string DigestWeekday { get; set; } = null!;

    public short TriageTargetHours { get; set; }

    public DateTime Created { get; set; }

    public Guid? DefaultLanguageId { get; set; }

    public virtual Language? DefaultLanguage { get; set; }
}
