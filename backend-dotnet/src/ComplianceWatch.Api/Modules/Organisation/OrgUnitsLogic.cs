using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using FootprintTermRef = ComplianceWatch.Modules.Taxonomy.FootprintTermRef;
using Microsoft.EntityFrameworkCore;
using Reading = ComplianceWatch.Modules.Taxonomy.Reading;
using TermLabels = ComplianceWatch.Modules.Taxonomy.Labels;
using Terms = ComplianceWatch.Modules.Taxonomy.Terms;

namespace ComplianceWatch.Modules.Organisation;

[Description("A unit of the organisation: the group, a legal entity, or a business area, business unit or function.")]
public sealed record TenantOrgUnit(
    [property: Description("The unit's id.")] Guid Id,
    [property: Description("What the unit is, fixed once it exists: group, legal_entity, business_area, business_unit or function."), AllowedValues("group", "legal_entity", "business_area", "business_unit", "function")] string Kind,
    [property: Description("Its name.")] string Name,
    [property: Description("The unit it sits under, or null at the top of the tree.")] Guid? ParentId,
    [property: Description("A legal entity's registration number, else empty.")] string OrgNumber,
    [property: Description("A legal entity's legal entity identifier, else empty.")] string Lei,
    [property: Description("A legal entity's two-letter ISO 3166 country, else empty.")] string CountryCode,
    [property: Description("The legal_entity term a legal entity is scoped with, or null.")] VocabRef? EntityTerm,
    [property: Description("Who heads the unit, or null.")] NamedRef? Head,
    [property: Description("False once deactivated; a unit is never deleted.")] bool Active,
    [property: Description("The version; send it in If-Match to change the unit.")] int Version);

[Description("A unit of the organisation with a legal entity's licences, register facts and scope exclusions.")]
public sealed record TenantOrgUnitRow(
    [property: Description("The unit's id.")] Guid Id,
    [property: Description("What the unit is: group, legal_entity, business_area, business_unit or function."), AllowedValues("group", "legal_entity", "business_area", "business_unit", "function")] string Kind,
    [property: Description("Its name.")] string Name,
    [property: Description("The unit it sits under, or null at the top of the tree.")] Guid? ParentId,
    [property: Description("A legal entity's registration number, else empty.")] string OrgNumber,
    [property: Description("A legal entity's legal entity identifier, else empty.")] string Lei,
    [property: Description("A legal entity's two-letter ISO 3166 country, else empty.")] string CountryCode,
    [property: Description("The legal_entity term a legal entity is scoped with, or null.")] VocabRef? EntityTerm,
    [property: Description("Who heads the unit, or null.")] NamedRef? Head,
    [property: Description("False once deactivated.")] bool Active,
    [property: Description("The version; send it in If-Match to change the unit.")] int Version,
    [property: Description("A legal entity's licences and certificates, withdrawn ones included, by grant date; empty for other units.")] IReadOnlyList<TenantLicence> Licences,
    [property: Description("A legal entity's facts from a public register with what each line brings into scope, or null.")] TenantRegisterEntry? RegisterEntry,
    [property: Description("The scope terms an approved request took out of this legal entity's own scope."), Optional] IReadOnlyList<VocabRef> ScopeExclusions);

[Description("One page of the organisation's units, by name.")]
public sealed record TenantOrgUnitPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<TenantOrgUnitRow> Items,
    [property: Description("How many units there are in all.")] int Total);

[Description("A new unit of the organisation.")]
public sealed record TenantOrgUnitBody(
    [property: Description("What the unit is, fixed once it exists: group, legal_entity, business_area, business_unit or function."), AllowedValues("group", "legal_entity", "business_area", "business_unit", "function")] string Kind,
    [property: Description("Its name, one line of at most 200 visible characters.")] string Name,
    [property: Description("The unit it sits under; null puts it at the top of the tree.")] Guid? ParentId = null,
    [property: Description("A legal entity's registration number, at most 40 characters.")] string OrgNumber = "",
    [property: Description("A legal entity's LEI: 20 letters and digits ending in two digits.")] string Lei = "",
    [property: Description("A legal entity's two-letter ISO 3166 country, such as SE.")] string CountryCode = "",
    [property: Description("The key of a legal_entity term, at most 80 characters; only a legal entity carries one.")] string? EntityTerm = null,
    [property: Description("The active member who heads the unit.")] Guid? HeadUserId = null);

[Description("A change to a unit. A field left out or null keeps its value; the kind never changes.")]
public sealed record TenantOrgUnitPatch(
    [property: Description("A new name, one line of at most 200 visible characters.")] string? Name = null,
    [property: Description("A new parent unit; not the unit itself or one under it.")] Guid? ParentId = null,
    [property: Description("A new registration number, at most 40 characters.")] string? OrgNumber = null,
    [property: Description("A new LEI.")] string? Lei = null,
    [property: Description("A new two-letter country.")] string? CountryCode = null,
    [property: Description("A new legal_entity term key.")] string? EntityTerm = null,
    [property: Description("A new head, an active member.")] Guid? HeadUserId = null,
    [property: Description("False deactivates the unit; nothing is deleted.")] bool? Active = null);

[Description("A licence an authority granted, or a certificate, held by one legal entity.")]
public sealed record TenantLicence(
    [property: Description("The row's id.")] Guid Id,
    [property: Description("The legal entity holding it.")] Guid OrgUnitId,
    [property: Description("Its type, a term obligations are scoped with.")] VocabRef LicenceType,
    [property: Description("The authority's reference, or empty.")] string Reference,
    [property: Description("When it was granted, or null.")] DateOnly? GrantedOn,
    [property: Description("When it was withdrawn, or null while it stands.")] DateOnly? WithdrawnOn,
    [property: Description("A note on its scope.")] string ScopeNote,
    [property: Description("A certificate's issuer, or empty.")] string Issuer,
    [property: Description("A certificate's number, or empty.")] string Number,
    [property: Description("A certificate's scope statement, or empty.")] string ScopeStatement,
    [property: Description("When a certificate was issued, or null.")] DateOnly? IssuedOn,
    [property: Description("When it stops being valid, or null.")] DateOnly? ValidUntil,
    [property: Description("The next audit, or null.")] DateOnly? NextAuditOn,
    [property: Description("Who owns it, or null.")] NamedRef? Owner,
    [property: Description("The services it covers, terms obligations are scoped with.")] IReadOnlyList<VocabRef> ServiceTerms,
    [property: Description("The version; send it in If-Match to change the row.")] int Version);

[Description("A licence or certificate to record on a legal entity.")]
public sealed record TenantLicenceBody(
    [property: Description("Its type: the key of a term obligations are scoped with, at most 80 characters.")] string LicenceType,
    [property: Description("The authority's reference, at most 200 characters.")] string Reference = "",
    [property: Description("When it was granted.")] DateOnly? GrantedOn = null,
    [property: Description("When it was withdrawn; not before it was granted.")] DateOnly? WithdrawnOn = null,
    [property: Description("A note on its scope, at most 4000 characters; named in the audit row, never copied.")] string ScopeNote = "",
    [property: Description("A certificate's issuer, at most 200 characters.")] string Issuer = "",
    [property: Description("A certificate's number, at most 100 characters.")] string Number = "",
    [property: Description("A certificate's scope statement, at most 4000 characters; named in the audit row, never copied.")] string ScopeStatement = "",
    [property: Description("When a certificate was issued.")] DateOnly? IssuedOn = null,
    [property: Description("When it stops being valid; not before it was issued.")] DateOnly? ValidUntil = null,
    [property: Description("The next audit.")] DateOnly? NextAuditOn = null,
    [property: Description("The owner, an active member.")] Guid? OwnerUserId = null,
    [property: Description("The services it covers: at most 50 keys of terms obligations are scoped with.")] IReadOnlyList<string> ServiceTerms = null!);

[Description("A change to a licence or certificate. A field left out or null keeps its value; withdrawnOn withdraws it.")]
public sealed record TenantLicencePatch(
    [property: Description("A new type key.")] string? LicenceType = null,
    [property: Description("A new reference, at most 200 characters.")] string? Reference = null,
    [property: Description("A new grant date.")] DateOnly? GrantedOn = null,
    [property: Description("The withdrawal date.")] DateOnly? WithdrawnOn = null,
    [property: Description("A new scope note, at most 4000 characters.")] string? ScopeNote = null,
    [property: Description("A new issuer, at most 200 characters.")] string? Issuer = null,
    [property: Description("A new number, at most 100 characters.")] string? Number = null,
    [property: Description("A new scope statement, at most 4000 characters.")] string? ScopeStatement = null,
    [property: Description("A new issue date.")] DateOnly? IssuedOn = null,
    [property: Description("A new end of validity.")] DateOnly? ValidUntil = null,
    [property: Description("A new next audit.")] DateOnly? NextAuditOn = null,
    [property: Description("A new owner, an active member.")] Guid? OwnerUserId = null,
    [property: Description("The whole set of services, at most 50 term keys.")] IReadOnlyList<string>? ServiceTerms = null);

[Description("A product the organisation offers, with its scope.")]
public sealed record TenantProductOut(
    [property: Description("The product's id.")] Guid Id,
    [property: Description("Its name, unique in the organisation.")] string Name,
    [property: Description("What it is.")] string Description,
    [property: Description("planned, live or retired; a retired product scopes nothing."), AllowedValues("planned", "live", "retired")] string Status,
    [property: Description("When it launched or will, or null.")] DateOnly? LaunchDate,
    [property: Description("The unit that offers it, or null.")] Guid? OrgUnitId,
    [property: Description("Who owns it, or null.")] NamedRef? Owner,
    [property: Description("Its scope, terms obligations are scoped with.")] IReadOnlyList<VocabRef> Terms,
    [property: Description("The version; send it in If-Match to change the product.")] int Version);

[Description("One page of the organisation's products, by name.")]
public sealed record TenantProductPage(
    [property: Description("The rows, at most limit of them.")] IReadOnlyList<TenantProductOut> Items,
    [property: Description("How many products there are in all.")] int Total);

[Description("A new product.")]
public sealed record TenantProductBody(
    [property: Description("Its name, one line of at most 200 visible characters, unique in the organisation.")] string Name,
    [property: Description("What it is, at most 4000 characters; named in the audit row, never copied.")] string Description = "",
    [property: Description("planned, live or retired; live by default."), AllowedValues("planned", "live", "retired")] string Status = "live",
    [property: Description("When it launched or will.")] DateOnly? LaunchDate = null,
    [property: Description("The unit that offers it.")] Guid? OrgUnitId = null,
    [property: Description("The owner, an active member.")] Guid? OwnerUserId = null,
    [property: Description("Its scope: at most 50 keys of terms obligations are scoped with.")] IReadOnlyList<string> Terms = null!);

[Description("A change to a product. A field left out or null keeps its value; status retired retires it.")]
public sealed record TenantProductPatch(
    [property: Description("A new name, unique in the organisation.")] string? Name = null,
    [property: Description("A new description, at most 4000 characters.")] string? Description = null,
    [property: Description("planned, live or retired."), AllowedValues("planned", "live", "retired")] string? Status = null,
    [property: Description("A new launch date.")] DateOnly? LaunchDate = null,
    [property: Description("A new unit.")] Guid? OrgUnitId = null,
    [property: Description("A new owner, an active member.")] Guid? OwnerUserId = null,
    [property: Description("The whole scope, at most 50 term keys.")] IReadOnlyList<string>? Terms = null);

/// <summary>
/// The organisation's units, a legal entity's licences and certificates, and the products
/// (TEN-02, D-21, D-43, ADM-01). Written under vocab.manage, audited with the fields that
/// changed before and after, and deactivated, withdrawn or retired, never deleted. Free text a
/// person typed never enters the audit row; <c>rewritten</c> names the text fields that changed.
/// </summary>
internal sealed class OrgUnitsLogic(AppDb db, Caller caller, Auditor auditor)
{
    private const string EntityDimension = "legal_entity";
    private static readonly string[] ProductStatuses = ["planned", "live", "retired"];

    public Task<IReadOnlyList<string>> Order(CancellationToken ct) => Labels.Order(db, caller.UserId, ct);

    // --- Shared ---
    private async Task<Guid> ActiveMember(Guid userId, CancellationToken ct) =>
        await db.Memberships.AnyAsync(m => m.UserId == userId && m.DeactivatedAt == null, ct)
            ? userId : throw Problems.Of("unknown_member", "That person is not an active member of your organisation.");

    private static void OneLine(string field, string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > max
            || value.EnumerateRunes().Any(r => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            throw Problems.Invalid(field, "validation_error", $"Give one line of at most {max} visible characters.");
    }

    private static void Max(string field, string? value, int max)
    {
        if (value is { } v && v.Length > max) throw Problems.Invalid(field, "validation_error", $"Give at most {max} characters.");
    }

    private static void MaxItems(string field, IReadOnlyList<string>? keys)
    {
        if (keys is { Count: > 50 }) throw Problems.Invalid(field, "validation_error", "Give at most 50 keys.");
    }

    private static string? Iso(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The fields whose value moved, before and after.</summary>
    private static (Dictionary<string, object?> Before, Dictionary<string, object?> After) Changed(Dictionary<string, object?> before, Dictionary<string, object?> after)
    {
        var keys = after.Keys.Where(k => JsonSerializer.Serialize(before.GetValueOrDefault(k), JsonOptions.Api) != JsonSerializer.Serialize(after[k], JsonOptions.Api)).ToList();
        return (keys.ToDictionary(k => k, before.GetValueOrDefault), keys.ToDictionary(k => k, k => after[k]));
    }

    /// <summary>The row, locked for the write, or 404; 409 stale_write when If-Match named another version.</summary>
    private static async Task<T> Locked<T>(IQueryable<T> rows, int? expectedVersion, Func<T, int> version, CancellationToken ct) where T : class
    {
        var row = await rows.AsTracking().SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();
        if (expectedVersion is { } expected) IfMatch.Check(expected, version(row));
        return row;
    }

    // --- Terms (apps/tenants/terms.py) ---
    /// <summary>
    /// The active terms these keys name among the dimensions obligations are scoped with, in the
    /// order given, or 422 unknown_key naming each key that names none or more than one. A
    /// mirrored dimension tags no record (FP-04), so its terms are not offered.
    /// </summary>
    public async Task<List<(Guid Id, string Key)>> ScopeTerms(IEnumerable<string> keys, CancellationToken ct)
    {
        var wanted = keys.Distinct().ToList();
        if (wanted.Count == 0) return [];
        var found = await db.TaxonomyTerms
            .Where(t => t.Active && wanted.Contains(t.Key) && t.Dimension.Active && (t.Dimension.Kind == "scope" || t.Dimension.Kind == "opt_in")
                && !db.TaxonomyTerms.Any(m => m.DimensionId == t.DimensionId && m.JurisdictionId != null))
            .Select(t => new { t.Id, t.Key }).ToListAsync(ct);
        var refused = wanted.Where(k => found.Count(t => t.Key == k) != 1).ToList();
        if (refused.Count > 0)
            throw Problems.Of("unknown_key", $"Not a term obligations are scoped with, or a key two dimensions share: {string.Join(", ", refused.Take(12))}. Read the live terms at GET /taxonomy/terms.");
        return wanted.Select(k => found.Single(t => t.Key == k)).Select(t => (t.Id, t.Key)).ToList();
    }

    /// <summary>Each term as a reference in the reader's language, labels read in one query.</summary>
    public async Task<Dictionary<Guid, VocabRef>> TermRefs(IEnumerable<(Guid Id, string Key)> terms, IReadOnlyList<string> order, CancellationToken ct)
    {
        var distinct = terms.DistinctBy(t => t.Id).ToList();
        var labels = await TermLabels.For(db, "taxonomy_term", distinct.Select(t => t.Id), ct, owner: "term_id");
        return distinct.ToDictionary(t => t.Id, t => new VocabRef(t.Key, null, Reading.LabelOf(labels.Texts(t.Id), order, null, t.Key)));
    }

    // --- Units ---
    private sealed record UnitRow(Guid Id, string Kind, string Name, Guid? ParentId, string OrgNumber, string Lei, string CountryCode,
        Guid? EntityTermId, string? EntityTermKey, NamedRef? Head, bool Active, int Version);

    private IQueryable<UnitRow> UnitRows(IQueryable<OrgUnit> units) => units.Select(u => new UnitRow(u.Id, u.Kind, u.Name, u.ParentId, u.OrgNumber,
        u.Lei, u.CountryCode, u.EntityTermId, u.EntityTerm == null ? null : u.EntityTerm.Key,
        u.HeadUser == null ? null : new NamedRef(u.HeadUser.Id, u.HeadUser.Name), u.Active, u.Version));

    private static TenantOrgUnit UnitOut(UnitRow u, Dictionary<Guid, VocabRef> refs) => new(u.Id, u.Kind, u.Name, u.ParentId, u.OrgNumber, u.Lei,
        u.CountryCode, u.EntityTermId is { } term ? refs[term] : null, u.Head, u.Active, u.Version);

    private static IEnumerable<(Guid, string)> UnitTerms(IEnumerable<UnitRow> units) =>
        units.Where(u => u.EntityTermId is not null).Select(u => (u.EntityTermId!.Value, u.EntityTermKey!));

    /// <summary>These units, in the order given, as the organisation's routes answer one.</summary>
    public async Task<List<TenantOrgUnit>> UnitsOut(IReadOnlyList<Guid> ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        var rows = (await UnitRows(db.OrgUnits.Where(u => ids.Contains(u.Id))).ToListAsync(ct)).ToDictionary(u => u.Id);
        var refs = await TermRefs(UnitTerms(rows.Values), order, ct);
        return ids.Select(id => UnitOut(rows[id], refs)).ToList();
    }

    private static Dictionary<string, object?> Snapshot(OrgUnit unit, string? entityTerm) => new()
    {
        ["kind"] = unit.Kind, ["name"] = unit.Name, ["parentId"] = unit.ParentId?.ToString(), ["orgNumber"] = unit.OrgNumber, ["lei"] = unit.Lei,
        ["countryCode"] = unit.CountryCode, ["entityTerm"] = entityTerm, ["headUserId"] = unit.HeadUserId?.ToString(), ["active"] = unit.Active,
    };

    private async Task<string?> TermKey(Guid? id, CancellationToken ct) =>
        id is { } termId ? await db.TaxonomyTerms.Where(t => t.Id == termId).Select(t => t.Key).SingleAsync(ct) : null;

    /// <summary>The unit to sit under, or 404; 422 when it is <paramref name="unit"/> or sits under it.</summary>
    private async Task<Guid> Parent(Guid parentId, Guid? unit, CancellationToken ct)
    {
        Guid? ancestor = await db.OrgUnits.Where(u => u.Id == parentId).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();
        var seen = new HashSet<Guid>();
        while (unit is not null && ancestor is { } at && seen.Add(at))
        {
            if (at == unit) throw Problems.Invalid("parentId", "validation_error", "A unit cannot sit under itself or under a unit below it.");
            ancestor = await db.OrgUnits.Where(u => u.Id == at).Select(u => u.ParentId).SingleAsync(ct);
        }
        return parentId;
    }

    private async Task ApplyUnit(OrgUnit unit, bool adding, string? name, Guid? parentId, string? orgNumber, string? lei, string? countryCode,
        string? entityTerm, Guid? headUserId, bool? active, CancellationToken ct)
    {
        if (unit.Kind != "legal_entity" && new[] { orgNumber, lei, countryCode, entityTerm }.Any(v => !string.IsNullOrEmpty(v)))
            throw Problems.Invalid("kind", "validation_error", "Only a legal entity carries a registration number, an LEI, a country or a legal-entity term.");
        if (name is not null) OneLine("name", name, 200);
        Max("orgNumber", orgNumber, 40);
        Max("entityTerm", entityTerm, 80);
        if (!string.IsNullOrEmpty(lei) && !RegisterText.Lei().IsMatch(lei.Trim().ToUpperInvariant()))
            throw Problems.Invalid("lei", "validation_error", "An LEI is 20 letters and digits, ending in two digits.");
        if (!string.IsNullOrEmpty(countryCode) && !(countryCode.Trim().Length == 2 && countryCode.Trim().ToUpperInvariant().All(char.IsAsciiLetterUpper)))
            throw Problems.Invalid("countryCode", "validation_error", "A country is its two-letter ISO 3166 code, such as SE.");
        if (name is not null) unit.Name = name.Trim();
        if (orgNumber is not null) unit.OrgNumber = orgNumber.Trim();
        if (lei is not null) unit.Lei = lei.Trim().ToUpperInvariant();
        if (countryCode is not null) unit.CountryCode = countryCode.Trim().ToUpperInvariant();
        if (entityTerm is not null) unit.EntityTermId = (await Terms.TermByRef(db, EntityDimension, entityTerm, ct)).Id;
        if (parentId is { } parent) unit.ParentId = await Parent(parent, adding ? null : unit.Id, ct);
        if (headUserId is { } head) unit.HeadUserId = await ActiveMember(head, ct);
        if (active is { } on) unit.Active = on;
    }

    public async Task<TenantOrgUnitPage> List((int Limit, int Offset) page, CancellationToken ct)
    {
        var order = await Order(ct);
        var units = await UnitRows(db.OrgUnits.OrderBy(u => u.Name).ThenBy(u => u.Id).Skip(page.Offset).Take(page.Limit)).ToListAsync(ct);
        var entities = units.Where(u => u.Kind == "legal_entity").Select(u => u.Id).ToList();
        var licences = await LicenceRows(db.Licences.Where(l => entities.Contains(l.OrgUnitId)).OrderBy(l => l.GrantedOn).ThenBy(l => l.Id), ct);
        var registered = (await db.RegisterEntries.Where(e => entities.Contains(e.OrgUnitId))
                .OrderBy(e => e.OrgUnitId).ThenBy(e => e.Authority.Key).ThenBy(e => e.Id)
                .Select(e => new RegisterRow(e.OrgUnitId, e.Authority.Key, e.Authority.Name, e.Facts, e.SourceUrl, e.ReadAt, e.ChangedAt)).ToListAsync(ct))
            .GroupBy(e => e.OrgUnitId).ToDictionary(g => g.Key, g => g.First());
        var live = await RegisterReading.LiveTerms(db, registered.Values.Select(r => r.Authority), ct);
        var outside = await db.EntityScopeExclusions.Where(x => entities.Contains(x.OrgUnitId))
            .OrderBy(x => x.Term.Dimension.SortOrder).ThenBy(x => x.Term.SortOrder).ThenBy(x => x.Term.Key)
            .Select(x => new { x.OrgUnitId, x.TermId, x.Term.Key }).ToListAsync(ct);
        var refs = await TermRefs(UnitTerms(units).Concat(LicenceTerms(licences)).Concat(outside.Select(x => (x.TermId, x.Key)))
            .Concat(live.Select(t => (t.Id, t.Key))), order, ct);
        var gives = live.Select(t => (t, new FootprintTermRef(t.Key, null, refs[t.Id].Label, t.Pair.Dimension))).ToList();
        var held = LicencesOut(licences, refs).ToLookup(l => l.OrgUnitId);
        var excluded = outside.ToLookup(x => x.OrgUnitId, x => refs[x.TermId]);
        var items = units.Select(u => UnitOut(u, refs)).Select(u => new TenantOrgUnitRow(u.Id, u.Kind, u.Name, u.ParentId, u.OrgNumber, u.Lei, u.CountryCode,
            u.EntityTerm, u.Head, u.Active, u.Version, held[u.Id].ToList(),
            registered.TryGetValue(u.Id, out var entry) ? RegisterReading.Entry(entry, gives) : null, excluded[u.Id].ToList())).ToList();
        return new TenantOrgUnitPage(items, await db.OrgUnits.CountAsync(ct));
    }

    public async Task<TenantOrgUnit> Create(TenantOrgUnitBody body, CancellationToken ct)
    {
        if (!OrgUnitKinds.All.Contains(body.Kind))
            throw Problems.Invalid("kind", "validation_error", $"A unit is one of: {string.Join(", ", OrgUnitKinds.All)}.");
        OneLine("name", body.Name, 200);
        var unit = new OrgUnit { Id = Guid.CreateVersion7(), Kind = body.Kind, Name = "", OrgNumber = "", Lei = "", CountryCode = "", Active = true, Version = 1 };
        await ApplyUnit(unit, true, body.Name, body.ParentId, body.OrgNumber, body.Lei, body.CountryCode, body.EntityTerm, body.HeadUserId, null, ct);
        db.OrgUnits.Add(unit);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("org_unit.created", "org_unit", unit.Id, unit.Name, "Added a unit to the organisation.",
            After: Snapshot(unit, await TermKey(unit.EntityTermId, ct))), ct);
        return (await UnitsOut([unit.Id], await Order(ct), ct))[0];
    }

    public async Task<TenantOrgUnit> Update(Guid id, TenantOrgUnitPatch body, int? expectedVersion, CancellationToken ct)
    {
        var unit = await Locked(db.OrgUnits.FromSql($"SELECT * FROM org_unit WHERE id = {id} FOR UPDATE"), expectedVersion, u => u.Version, ct);
        var before = Snapshot(unit, await TermKey(unit.EntityTermId, ct));
        await ApplyUnit(unit, false, body.Name, body.ParentId, body.OrgNumber, body.Lei, body.CountryCode, body.EntityTerm, body.HeadUserId, body.Active, ct);
        var (was, now) = Changed(before, Snapshot(unit, await TermKey(unit.EntityTermId, ct)));
        unit.Version += 1;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("org_unit.updated", "org_unit", unit.Id, unit.Name, "Changed a unit of the organisation.", was, now), ct);
        return (await UnitsOut([unit.Id], await Order(ct), ct))[0];
    }

    // --- Licences and certificates (D-43, ADR 0037) ---
    private sealed record LicenceRow(Licence Row, string TypeKey, NamedRef? Owner, List<(Guid Id, string Key)> Services);

    private async Task<List<LicenceRow>> LicenceRows(IQueryable<Licence> licences, CancellationToken ct)
    {
        var rows = await licences.Select(l => new
        {
            Row = l, TypeKey = l.LicenceType.Key, Owner = l.OwnerUser == null ? null : new NamedRef(l.OwnerUser.Id, l.OwnerUser.Name),
        }).ToListAsync(ct);
        var ids = rows.Select(r => r.Row.Id).ToList();
        var services = (await db.LicenceServiceTerms.Where(s => ids.Contains(s.LicenceId)).OrderBy(s => s.Term.SortOrder).ThenBy(s => s.Term.Key)
            .Select(s => new { s.LicenceId, s.TermId, s.Term.Key }).ToListAsync(ct)).ToLookup(s => s.LicenceId, s => (s.TermId, s.Key));
        return rows.Select(r => new LicenceRow(r.Row, r.TypeKey, r.Owner, services[r.Row.Id].ToList())).ToList();
    }

    private static IEnumerable<(Guid, string)> LicenceTerms(IEnumerable<LicenceRow> licences) =>
        licences.SelectMany(l => l.Services.Prepend((l.Row.LicenceTypeId, l.TypeKey)));

    private static IEnumerable<TenantLicence> LicencesOut(IEnumerable<LicenceRow> licences, Dictionary<Guid, VocabRef> refs) => licences.Select(l =>
        new TenantLicence(l.Row.Id, l.Row.OrgUnitId, refs[l.Row.LicenceTypeId], l.Row.Reference, l.Row.GrantedOn, l.Row.WithdrawnOn, l.Row.ScopeNote,
            l.Row.Issuer, l.Row.Number, l.Row.ScopeStatement, l.Row.IssuedOn, l.Row.ValidUntil, l.Row.NextAuditOn, l.Owner,
            l.Services.Select(s => refs[s.Id]).ToList(), l.Row.Version));

    private async Task<TenantLicence> LicenceOut(Guid id, CancellationToken ct)
    {
        var rows = await LicenceRows(db.Licences.Where(l => l.Id == id), ct);
        return LicencesOut(rows, await TermRefs(LicenceTerms(rows), await Order(ct), ct)).Single();
    }

    private async Task<Dictionary<string, object?>> Snapshot(Licence licence, CancellationToken ct) => new()
    {
        ["orgUnitId"] = licence.OrgUnitId.ToString(), ["licenceType"] = await TermKey(licence.LicenceTypeId, ct), ["reference"] = licence.Reference,
        ["issuer"] = licence.Issuer, ["number"] = licence.Number, ["grantedOn"] = Iso(licence.GrantedOn), ["withdrawnOn"] = Iso(licence.WithdrawnOn),
        ["issuedOn"] = Iso(licence.IssuedOn), ["validUntil"] = Iso(licence.ValidUntil), ["nextAuditOn"] = Iso(licence.NextAuditOn),
        ["ownerUserId"] = licence.OwnerUserId?.ToString(),
        ["serviceTerms"] = await db.LicenceServiceTerms.Where(s => s.LicenceId == licence.Id).OrderBy(s => s.Term.Key).Select(s => s.Term.Key).ToListAsync(ct),
    };

    /// <summary>Set the fields a create or change sends; the text fields that changed, by name.</summary>
    private async Task<List<string>> ApplyLicence(Licence licence, TenantLicencePatch fields, CancellationToken ct)
    {
        Max("licenceType", fields.LicenceType, 80);
        Max("reference", fields.Reference, 200);
        Max("issuer", fields.Issuer, 200);
        Max("number", fields.Number, 100);
        Max("scopeNote", fields.ScopeNote, 4000);
        Max("scopeStatement", fields.ScopeStatement, 4000);
        MaxItems("serviceTerms", fields.ServiceTerms);
        if (fields.LicenceType is not null) licence.LicenceTypeId = (await ScopeTerms([fields.LicenceType], ct))[0].Id;
        licence.Reference = fields.Reference ?? licence.Reference;
        licence.Issuer = fields.Issuer ?? licence.Issuer;
        licence.Number = fields.Number ?? licence.Number;
        licence.GrantedOn = fields.GrantedOn ?? licence.GrantedOn;
        licence.WithdrawnOn = fields.WithdrawnOn ?? licence.WithdrawnOn;
        licence.IssuedOn = fields.IssuedOn ?? licence.IssuedOn;
        licence.ValidUntil = fields.ValidUntil ?? licence.ValidUntil;
        licence.NextAuditOn = fields.NextAuditOn ?? licence.NextAuditOn;
        var rewritten = new List<string>();
        if (fields.ScopeNote is { } note && note != licence.ScopeNote)
        {
            licence.ScopeNote = note;
            rewritten.Add("scopeNote");
        }
        if (fields.ScopeStatement is { } statement && statement != licence.ScopeStatement)
        {
            licence.ScopeStatement = statement;
            rewritten.Add("scopeStatement");
        }
        if (fields.OwnerUserId is { } owner) licence.OwnerUserId = await ActiveMember(owner, ct);
        if ((licence.GrantedOn, licence.WithdrawnOn) is ({ } granted, { } withdrawn) && withdrawn < granted
            || (licence.IssuedOn, licence.ValidUntil) is ({ } issued, { } until) && until < issued)
            throw Problems.Invalid("withdrawnOn", "validation_error", "An end date cannot come before the date it starts from.");
        return rewritten;
    }

    private async Task SetServices(Guid licenceId, List<(Guid Id, string Key)> terms, CancellationToken ct)
    {
        var wanted = terms.Select(t => t.Id).ToList();
        await db.LicenceServiceTerms.Where(s => s.LicenceId == licenceId && !wanted.Contains(s.TermId)).ExecuteDeleteAsync(ct);
        var held = await db.LicenceServiceTerms.Where(s => s.LicenceId == licenceId).Select(s => s.TermId).ToListAsync(ct);
        db.LicenceServiceTerms.AddRange(wanted.Except(held).Select(t => new LicenceServiceTerm { Id = Guid.CreateVersion7(), LicenceId = licenceId, TermId = t }));
        await db.SaveChangesAsync(ct);
    }

    public async Task<TenantLicence> CreateLicence(Guid orgUnitId, TenantLicenceBody body, CancellationToken ct)
    {
        var kind = await db.OrgUnits.Where(u => u.Id == orgUnitId).Select(u => u.Kind).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();
        if (kind != "legal_entity") throw Problems.Invalid("orgUnitId", "validation_error", "Only a legal entity holds licences and certificates.");
        if (string.IsNullOrWhiteSpace(body.LicenceType)) throw Problems.Invalid("licenceType", "validation_error", "Give the licence's type.");
        var licence = new Licence
        {
            Id = Guid.CreateVersion7(), OrgUnitId = orgUnitId, Reference = "", ScopeNote = "", Issuer = "", Number = "", ScopeStatement = "", Version = 1,
        };
        var rewritten = await ApplyLicence(licence, new TenantLicencePatch(body.LicenceType, body.Reference, body.GrantedOn, body.WithdrawnOn, body.ScopeNote,
            body.Issuer, body.Number, body.ScopeStatement, body.IssuedOn, body.ValidUntil, body.NextAuditOn, body.OwnerUserId, body.ServiceTerms), ct);
        var services = await ScopeTerms(body.ServiceTerms ?? [], ct);
        db.Licences.Add(licence);
        await db.SaveChangesAsync(ct);
        await SetServices(licence.Id, services, ct);
        var after = await Snapshot(licence, ct);
        after["rewritten"] = rewritten;
        await auditor.Record(new AuditEntry("licence.created", "licence", licence.Id, (string)after["licenceType"]!, "Recorded a licence or certificate.",
            After: after), ct);
        return await LicenceOut(licence.Id, ct);
    }

    public async Task<TenantLicence> UpdateLicence(Guid id, TenantLicencePatch body, int? expectedVersion, CancellationToken ct)
    {
        var licence = await Locked(db.Licences.FromSql($"SELECT * FROM licence WHERE id = {id} FOR UPDATE"), expectedVersion, l => l.Version, ct);
        var before = await Snapshot(licence, ct);
        var rewritten = await ApplyLicence(licence, body, ct);
        if (body.ServiceTerms is not null) await SetServices(licence.Id, await ScopeTerms(body.ServiceTerms, ct), ct);
        var (was, now) = Changed(before, await Snapshot(licence, ct));
        now["rewritten"] = rewritten;
        licence.Version += 1;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("licence.updated", "licence", licence.Id, (string)before["licenceType"]!, "Changed a licence or certificate.",
            was, now), ct);
        return await LicenceOut(licence.Id, ct);
    }

    // --- Products (TEN-02) ---
    private async Task<List<TenantProductOut>> ProductsOut(IQueryable<TenantProduct> products, CancellationToken ct)
    {
        var rows = await products.Select(p => new
        {
            p.Id, p.Name, p.Description, p.Status, p.LaunchDate, p.OrgUnitId, p.Version,
            Owner = p.OwnerUser == null ? null : new NamedRef(p.OwnerUser.Id, p.OwnerUser.Name),
        }).ToListAsync(ct);
        var ids = rows.Select(r => r.Id).ToList();
        var terms = await db.TenantProductTerms.Where(t => ids.Contains(t.ProductId)).OrderBy(t => t.Term.SortOrder).ThenBy(t => t.Term.Key)
            .Select(t => new { t.ProductId, t.TermId, t.Term.Key }).ToListAsync(ct);
        var refs = await TermRefs(terms.Select(t => (t.TermId, t.Key)), await Order(ct), ct);
        var byProduct = terms.ToLookup(t => t.ProductId, t => refs[t.TermId]);
        return rows.Select(p => new TenantProductOut(p.Id, p.Name, p.Description, p.Status, p.LaunchDate, p.OrgUnitId, p.Owner, byProduct[p.Id].ToList(), p.Version)).ToList();
    }

    private async Task<Dictionary<string, object?>> Snapshot(TenantProduct product, CancellationToken ct) => new()
    {
        ["name"] = product.Name, ["status"] = product.Status, ["launchDate"] = Iso(product.LaunchDate), ["orgUnitId"] = product.OrgUnitId?.ToString(),
        ["ownerUserId"] = product.OwnerUserId?.ToString(),
        ["terms"] = await db.TenantProductTerms.Where(t => t.ProductId == product.Id).OrderBy(t => t.Term.Key).Select(t => t.Term.Key).ToListAsync(ct),
    };

    /// <summary>Set the fields a create or change sends; description when it changed.</summary>
    private async Task<List<string>> ApplyProduct(TenantProduct product, TenantProductPatch fields, CancellationToken ct)
    {
        if (fields.Name is not null) OneLine("name", fields.Name, 200);
        Max("description", fields.Description, 4000);
        MaxItems("terms", fields.Terms);
        if (fields.Status is { } status && !ProductStatuses.Contains(status))
            throw Problems.Invalid("status", "validation_error", "A product is planned, live or retired.");
        if (fields.Name is { } name && name != product.Name)
        {
            if (await db.TenantProducts.AnyAsync(p => p.Name == name && p.Id != product.Id, ct))
                throw Problems.Invalid("name", "validation_error", "Your organisation already has a product with that name.");
            product.Name = name;
        }
        product.Status = fields.Status ?? product.Status;
        product.LaunchDate = fields.LaunchDate ?? product.LaunchDate;
        if (fields.OrgUnitId is { } unit)
            product.OrgUnitId = await db.OrgUnits.AnyAsync(u => u.Id == unit, ct) ? unit : throw Problems.NotFound();
        if (fields.OwnerUserId is { } owner) product.OwnerUserId = await ActiveMember(owner, ct);
        if (fields.Description is { } description && description != product.Description)
        {
            product.Description = description;
            return ["description"];
        }
        return [];
    }

    private async Task SetTerms(Guid productId, List<(Guid Id, string Key)> terms, CancellationToken ct)
    {
        var wanted = terms.Select(t => t.Id).ToList();
        await db.TenantProductTerms.Where(t => t.ProductId == productId && !wanted.Contains(t.TermId)).ExecuteDeleteAsync(ct);
        var held = await db.TenantProductTerms.Where(t => t.ProductId == productId).Select(t => t.TermId).ToListAsync(ct);
        db.TenantProductTerms.AddRange(wanted.Except(held).Select(t => new TenantProductTerm { Id = Guid.CreateVersion7(), ProductId = productId, TermId = t }));
        await db.SaveChangesAsync(ct);
    }

    public async Task<TenantProductPage> Products((int Limit, int Offset) page, CancellationToken ct) => new(
        await ProductsOut(db.TenantProducts.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(page.Offset).Take(page.Limit), ct),
        await db.TenantProducts.CountAsync(ct));

    public async Task<TenantProductOut> CreateProduct(TenantProductBody body, CancellationToken ct)
    {
        OneLine("name", body.Name, 200);
        var product = new TenantProduct { Id = Guid.CreateVersion7(), Name = "", Description = "", Status = "live", Version = 1 };
        var rewritten = await ApplyProduct(product, new TenantProductPatch(body.Name, body.Description, body.Status, body.LaunchDate, body.OrgUnitId,
            body.OwnerUserId, body.Terms), ct);
        var terms = await ScopeTerms(body.Terms ?? [], ct);
        db.TenantProducts.Add(product);
        await db.SaveChangesAsync(ct);
        await SetTerms(product.Id, terms, ct);
        var after = await Snapshot(product, ct);
        after["rewritten"] = rewritten;
        await auditor.Record(new AuditEntry("product.created", "product", product.Id, product.Name, "Added a product.", After: after), ct);
        return (await ProductsOut(db.TenantProducts.Where(p => p.Id == product.Id), ct))[0];
    }

    public async Task<TenantProductOut> UpdateProduct(Guid id, TenantProductPatch body, int? expectedVersion, CancellationToken ct)
    {
        var product = await Locked(db.TenantProducts.FromSql($"SELECT * FROM tenant_product WHERE id = {id} FOR UPDATE"), expectedVersion, p => p.Version, ct);
        var before = await Snapshot(product, ct);
        var rewritten = await ApplyProduct(product, body, ct);
        if (body.Terms is not null) await SetTerms(product.Id, await ScopeTerms(body.Terms, ct), ct);
        var (was, now) = Changed(before, await Snapshot(product, ct));
        now["rewritten"] = rewritten;
        product.Version += 1;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("product.updated", "product", product.Id, product.Name, "Changed a product.", was, now), ct);
        return (await ProductsOut(db.TenantProducts.Where(p => p.Id == product.Id), ct))[0];
    }
}
