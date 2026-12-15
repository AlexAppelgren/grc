using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Authority
{
    public Guid Id { get; set; }

    public string Key { get; set; } = null!;

    public string ShortName { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string Url { get; set; } = null!;

    public Guid JurisdictionId { get; set; }

    public virtual ICollection<Instrument> Instruments { get; set; } = new List<Instrument>();

    public virtual Jurisdiction Jurisdiction { get; set; } = null!;

    public virtual ICollection<Licence> Licences { get; set; } = new List<Licence>();

    public virtual ICollection<RecurringDuty> RecurringDuties { get; set; } = new List<RecurringDuty>();

    public virtual ICollection<RegisterEntry> RegisterEntries { get; set; } = new List<RegisterEntry>();

    public virtual ICollection<RegulatoryChange> RegulatoryChanges { get; set; } = new List<RegulatoryChange>();

    public virtual ICollection<Source> Sources { get; set; } = new List<Source>();
}
