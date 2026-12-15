using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Obligation
{
    public Guid Id { get; set; }

    public string StableKey { get; set; } = null!;

    public string RefLabel { get; set; } = null!;

    public string ProductScope { get; set; } = null!;

    public string TriggerFrequency { get; set; } = null!;

    public string Retention { get; set; } = null!;

    public string SanctionExposure { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string CreatedOrigin { get; set; } = null!;

    public Guid? CreatedByAgentRun { get; set; }

    public string CreatedModel { get; set; } = null!;

    public string SourceUrl { get; set; } = null!;

    public string SourceLabel { get; set; } = null!;

    public DateTime? LastVerifiedAt { get; set; }

    public string VerifiedOrigin { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public Guid InstrumentId { get; set; }

    public Guid DutyTypeId { get; set; }

    public Guid? VerifiedById { get; set; }

    public Guid? VerifiedByAgentId { get; set; }

    public bool Private { get; set; }

    public virtual ICollection<CaseObligationLink> CaseObligationLinks { get; set; } = new List<CaseObligationLink>();

    public virtual ICollection<ChangeObligation> ChangeObligations { get; set; } = new List<ChangeObligation>();

    public virtual DutyType DutyType { get; set; } = null!;

    public virtual Instrument Instrument { get; set; } = null!;

    public virtual ICollection<ObligationProvision> ObligationProvisions { get; set; } = new List<ObligationProvision>();

    public virtual ICollection<ObligationRelation> ObligationRelationFromObligations { get; set; } = new List<ObligationRelation>();

    public virtual ICollection<ObligationRelation> ObligationRelationToObligations { get; set; } = new List<ObligationRelation>();

    public virtual ICollection<ObligationTag> ObligationTags { get; set; } = new List<ObligationTag>();

    public virtual ICollection<ObligationTerm> ObligationTerms { get; set; } = new List<ObligationTerm>();

    public virtual ObligationTitle? ObligationTitle { get; set; }

    public virtual ICollection<ObligationVersion> ObligationVersions { get; set; } = new List<ObligationVersion>();

    public virtual ICollection<RecurringDuty> RecurringDuties { get; set; } = new List<RecurringDuty>();

    public virtual TenantObligation? TenantObligation { get; set; }

    public virtual AppUser? VerifiedBy { get; set; }

    public virtual Agent? VerifiedByAgent { get; set; }
}
