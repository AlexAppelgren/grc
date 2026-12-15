using System;
using System.Collections.Generic;

namespace ComplianceWatch.Data.Entities;

public partial class Licence
{
    public Guid Id { get; set; }

    public string Reference { get; set; } = null!;

    public DateOnly? GrantedOn { get; set; }

    public DateOnly? WithdrawnOn { get; set; }

    public string ScopeNote { get; set; } = null!;

    public string Issuer { get; set; } = null!;

    public string Number { get; set; } = null!;

    public string ScopeStatement { get; set; } = null!;

    public DateOnly? IssuedOn { get; set; }

    public DateOnly? ValidUntil { get; set; }

    public DateOnly? NextAuditOn { get; set; }

    public int Version { get; set; }

    public Guid OrgUnitId { get; set; }

    public Guid? AuthorityId { get; set; }

    public Guid LicenceTypeId { get; set; }

    public Guid? OwnerTeamId { get; set; }

    public Guid? OwnerUserId { get; set; }

    public virtual Authority? Authority { get; set; }

    public virtual ICollection<LicenceServiceTerm> LicenceServiceTerms { get; set; } = new List<LicenceServiceTerm>();

    public virtual TaxonomyTerm LicenceType { get; set; } = null!;

    public virtual OrgUnit OrgUnit { get; set; } = null!;

    public virtual Team? OwnerTeam { get; set; }

    public virtual AppUser? OwnerUser { get; set; }

    public virtual Membership? OwnerUserNavigation { get; set; }
}
