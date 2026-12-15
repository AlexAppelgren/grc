using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Instrument
{
    public Guid Id { get; set; }

    public string StableKey { get; set; } = null!;

    public string ShortName { get; set; } = null!;

    public string OfficialRef { get; set; } = null!;

    public string EliUri { get; set; } = null!;

    public string SourceUrl { get; set; } = null!;

    public bool Binding { get; set; }

    public DateOnly? InForceFrom { get; set; }

    public string InForceFromPrecision { get; set; } = null!;

    public DateOnly? InForceTo { get; set; }

    public string InForceToPrecision { get; set; } = null!;

    public string ImplementsNote { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string CreatedOrigin { get; set; } = null!;

    public Guid? CreatedByAgentRun { get; set; }

    public DateTime? LastVerifiedAt { get; set; }

    public string VerifiedOrigin { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid? AuthorityId { get; set; }

    public Guid JurisdictionId { get; set; }

    public Guid LevelId { get; set; }

    public Guid RegimeId { get; set; }

    public Guid? VerifiedById { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public bool Private { get; set; }

    public virtual Authority? Authority { get; set; }

    public virtual ICollection<InstrumentRelation> InstrumentRelationFromInstruments { get; set; } = new List<InstrumentRelation>();

    public virtual ICollection<InstrumentRelation> InstrumentRelationToInstruments { get; set; } = new List<InstrumentRelation>();

    public virtual InstrumentSummary? InstrumentSummary { get; set; }

    public virtual InstrumentTitle? InstrumentTitle { get; set; }

    public virtual Jurisdiction Jurisdiction { get; set; } = null!;

    public virtual InstrumentLevel Level { get; set; } = null!;

    public virtual ICollection<Obligation> Obligations { get; set; } = new List<Obligation>();

    public virtual ICollection<Provision> Provisions { get; set; } = new List<Provision>();

    public virtual TaxonomyTerm Regime { get; set; } = null!;

    public virtual AppUser? VerifiedBy { get; set; }

    public virtual Agent? VerifiedByAgent { get; set; }
}
