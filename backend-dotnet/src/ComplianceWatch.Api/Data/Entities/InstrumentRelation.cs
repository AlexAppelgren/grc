using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class InstrumentRelation
{
    public Guid Id { get; set; }

    public string FromRef { get; set; } = null!;

    public string ToRef { get; set; } = null!;

    public string Note { get; set; } = null!;

    public Guid FromInstrumentId { get; set; }

    public Guid ToInstrumentId { get; set; }

    public Guid RelationTypeId { get; set; }

    public virtual Instrument FromInstrument { get; set; } = null!;

    public virtual RelationType RelationType { get; set; } = null!;

    public virtual Instrument ToInstrument { get; set; } = null!;
}
