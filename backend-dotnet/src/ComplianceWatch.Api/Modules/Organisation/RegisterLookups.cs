using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Taxonomy;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Organisation;

[Description("What a supervisor's public register holds on one company, as the organisation keeps it.")]
public sealed record RegisterFacts(
    [property: Description("The company's name in the register.")] string Name,
    [property: Description("Its registration number as the register writes it.")] string RegistrationNumber,
    [property: Description("Its LEI as the register writes it, or empty.")] string Lei,
    [property: Description("Its main business, in the register's own wording.")] string MainBusiness,
    [property: Description("Its other businesses, one name each, in the register's order.")] IReadOnlyList<string> OtherBusinesses,
    [property: Description("Its licences, each line as the register words it.")] IReadOnlyList<RegisterFactsLicence> Licences,
    [property: Description("Its branches abroad.")] IReadOnlyList<RegisterFactsBranch> Branches,
    [property: Description("False once the register no longer lists the company: it then holds no licence.")] bool Listed,
    [property: Description("False when the branch pages could not be read, so the branches are what was read before.")] bool BranchesRead = true);

[Description("One licence line of a public register.")]
public sealed record RegisterFactsLicence(
    [property: Description("The line as the register words it, legal basis included.")] string Text,
    [property: Description("When it was granted, or null.")] DateOnly? GrantedOn);

[Description("A branch abroad in a public register.")]
public sealed record RegisterFactsBranch(
    [property: Description("The branch's name.")] string Name,
    [property: Description("Its country as the register writes it, such as Danmark.")] string CountryName,
    [property: Description("The key of the country jurisdiction it names, or null when none matches.")] string? Jurisdiction);

[Description("The authority whose register a company's facts were read from.")]
public sealed record TenantRegisterAuthority(
    [property: Description("The authority's key.")] string Key,
    [property: Description("Its name.")] string Name);

[Description("A register line and the live scope terms it brings.")]
public sealed record TenantRegisterMappedLine(
    [property: Description("The business name or licence line, worded exactly as the facts hold it.")] string Line,
    [property: Description("The terms it brings, in the order the scope page draws them.")] IReadOnlyList<FootprintTermRef> Terms);

[Description("A legal entity's facts from a public register, with what each line brings into scope. Worked out on every read, stored nowhere.")]
public sealed record TenantRegisterEntry(
    [property: Description("The authority whose register was read.")] TenantRegisterAuthority Authority,
    [property: Description("The facts.")] RegisterFacts Facts,
    [property: Description("Where they were read.")] string SourceUrl,
    [property: Description("When the register was last read.")] DateTime ReadAt,
    [property: Description("When the facts last changed.")] DateTime ChangedAt,
    [property: Description("The lines that bring live scope terms, in the register's order.")] IReadOnlyList<TenantRegisterMappedLine> Mapped,
    [property: Description("The lines not used for the scope: wording the mapping does not know, or whose terms are not live.")] IReadOnlyList<string> Unmapped);

[Description("A lookup to start in the public registers.")]
public sealed record RegisterLookupBody(
    [property: Description("An organisation number, such as 556000-0001, or a 20-character LEI; at most 40 characters.")] string Query);

[Description("A company a lookup found, with what the organisation already says about it, computed when read.")]
public sealed record RegisterLookupEntity(
    [property: Description("Its LEI.")] string Lei,
    [property: Description("Its name in GLEIF.")] string Name,
    [property: Description("Its registration number in GLEIF.")] string RegistrationNumber,
    [property: Description("Its two-letter country, or empty.")] string Country,
    [property: Description("The LEI of the company it was found under, or null for the one the lookup started from.")] string? ParentLei,
    [property: Description("GLEIF's status of the LEI, such as ISSUED or LAPSED.")] string LeiStatus,
    [property: Description("The key of the authority whose register was read for it, or null when no register read covers its country.")] string? Authority,
    [property: Description("The register's facts, or null.")] RegisterFacts? Facts,
    [property: Description("Where the facts were read, or null.")] string? SourceUrl,
    [property: Description("The organisation's legal entity that is this company, or null.")] Guid? ExistingOrgUnitId,
    [property: Description("Whether the screen should tick it: true when the register has facts on it.")] bool Preselected,
    [property: Description("The register lines that map to no scope term.")] IReadOnlyList<string> Unmapped,
    [property: Description("The legal_entity term its main business gives it, or null.")] VocabRef? EntityType);

[Description("A lookup in the public registers and, once it succeeded, the companies it found, parents first.")]
public sealed record RegisterLookupOut(
    [property: Description("The lookup's id.")] Guid Id,
    [property: Description("The number or LEI looked up.")] string Query,
    [property: Description("queued, running, succeeded or failed."), AllowedValues("queued", "running", "succeeded", "failed")] string Status,
    [property: Description("Why it failed: lookup_not_found, lookup_ambiguous or register_unavailable; null otherwise."), AllowedValues("lookup_not_found", "lookup_ambiguous", "register_unavailable")] string? Error,
    [property: Description("When it was started.")] DateTime CreatedAt,
    [property: Description("When it finished, or null.")] DateTime? CompletedAt,
    [property: Description("The companies found, parents first; empty until it succeeded.")] IReadOnlyList<RegisterLookupEntity> Entities);

[Description("The companies of a lookup to add to the organisation.")]
public sealed record RegisterApplyBody(
    [property: Description("Their LEIs, 1 to 100, each at most 20 characters.")] IReadOnlyList<string> Leis);

[Description("What applying a lookup did.")]
public sealed record RegisterApplyOut(
    [property: Description("How many legal entities were added.")] int Created,
    [property: Description("How many companies the organisation already had and were linked.")] int Linked,
    [property: Description("The chosen companies' units, in the lookup's order.")] IReadOnlyList<TenantOrgUnit> OrgUnits);

/// <summary>A company as a lookup stores it in register_lookup.result.</summary>
internal sealed record RegisterLookupCompany(string Lei, string Name, string RegistrationNumber, string Country, string? ParentLei, string LeiStatus,
    string? Authority, RegisterFacts? Facts, string? SourceUrl);

internal sealed record RegisterLookupResult(IReadOnlyList<RegisterLookupCompany> Entities);

internal sealed record RegisterRow(Guid OrgUnitId, string Authority, string AuthorityName, string Facts, string SourceUrl, DateTime ReadAt, DateTime ChangedAt);

internal sealed record LiveTerm((string Dimension, string Key) Pair, Guid Id, string Key);

/// <summary>
/// From a supervisor's register to scope terms (TEN-07, FP-05; PUBLIC_REGISTERS.md 4.1, D-121).
/// The mapping (Taxonomy/RegisterTermsJson.cs) turns a register's own wording into term keys:
/// business names exactly, licence lines by phrase. Unknown wording is listed as unmapped;
/// nothing is guessed, and a key the live taxonomy does not hold is dropped where a term is read.
/// </summary>
internal static class RegisterReading
{
    private const string EntityDimension = "legal_entity";

    public static RegisterFacts Read(string json) => JsonSerializer.Deserialize<RegisterFacts>(json, JsonOptions.Api)!;

    public static string Stored<T>(T value) => JsonSerializer.Serialize(value, JsonOptions.Api);

    /// <summary>
    /// Every business name in the register's comma-joined text, in its order. Known names are found
    /// longest first, each only as a whole comma-separated item, so "Riksbolag, livförsäkringar" is one name.
    /// </summary>
    public static List<string> Split(string authority, string text)
    {
        var found = new List<(int Position, string Name)>();
        var rest = text;
        foreach (var name in RegisterMapping.For(authority).Categories.Keys.OrderByDescending(n => n.Length))
        {
            var pattern = new Regex($@"(?:^|(?<=,))\s*{Regex.Escape(name)}\s*(?=,|$)");
            found.AddRange(pattern.Matches(rest).Select(m => (m.Index, name)));
            // Blank what was found, keeping its length and its commas, so positions stay put.
            rest = pattern.Replace(rest, m => string.Concat(m.Value.Select(c => c == ',' ? ',' : ' ')));
        }
        foreach (Match match in Regex.Matches(rest, "[^,]+"))
            if (match.Value.Trim().Length > 0) found.Add((match.Index, match.Value.Trim()));
        return found.OrderBy(f => f.Position).Select(f => f.Name).ToList();
    }

    /// <summary>
    /// Every business name and licence line with the (dimension, key) pairs it gives, in the
    /// register's order. Null for wording the mapping does not know; no pair for wording it knows
    /// and maps to nothing, and for every line of a company the register no longer lists.
    /// </summary>
    public static List<(string Line, List<(string Dimension, string Key)>? Terms)> LineTerms(string authority, RegisterFacts facts)
    {
        var mapping = RegisterMapping.For(authority);
        var lines = facts.OtherBusinesses.Prepend(facts.MainBusiness).Where(n => n.Length > 0)
            .Select(n => (Line: n, Terms: mapping.Categories.GetValueOrDefault(n))).ToList();
        lines.AddRange(facts.Licences.Select(l => (l.Text, mapping.LicenceTerms(l.Text))));
        return lines.Select(l => (l.Line, l.Terms is null ? null : facts.Listed ? l.Terms.Distinct().ToList() : [])).ToList();
    }

    public static List<string> Unmapped(string authority, RegisterFacts facts) =>
        LineTerms(authority, facts).Where(l => l.Terms is null).Select(l => l.Line).ToList();

    /// <summary>The company's type: the first legal_entity key its main business maps to, or null.</summary>
    public static string? EntityType(string authority, RegisterFacts facts) =>
        (RegisterMapping.For(authority).Categories.GetValueOrDefault(facts.MainBusiness) ?? []).Where(t => t.Dimension == EntityDimension)
            .Select(t => t.Key).FirstOrDefault();

    /// <summary>Each live term the mappings of these authorities can give, in the order the scope page draws terms in.</summary>
    public static async Task<List<LiveTerm>> LiveTerms(AppDb db, IEnumerable<string> authorities, CancellationToken ct)
    {
        var pairs = authorities.Distinct().SelectMany(a => RegisterMapping.For(a).Derivable).ToHashSet();
        if (pairs.Count == 0) return [];
        var dimensions = pairs.Select(p => p.Dimension).Distinct().ToList();
        var keys = pairs.Select(p => p.Key).Distinct().ToList();
        var terms = await db.TaxonomyTerms.Where(t => t.Active && t.Dimension.Active && dimensions.Contains(t.Dimension.Key) && keys.Contains(t.Key))
            .OrderBy(t => t.Dimension.SortOrder).ThenBy(t => t.SortOrder).ThenBy(t => t.Key)
            .Select(t => new { t.Id, t.Key, Dimension = t.Dimension.Key }).ToListAsync(ct);
        return terms.Where(t => pairs.Contains((t.Dimension, t.Key))).Select(t => new LiveTerm((t.Dimension, t.Key), t.Id, t.Key)).ToList();
    }

    /// <summary>
    /// The facts with what each line brings into scope (TEN-S15). A line with a live term is mapped
    /// under it; wording the mapping does not know, and a line none of whose terms is live, is
    /// unmapped, never dropped in silence; wording it knows to add nothing is in neither list.
    /// </summary>
    public static TenantRegisterEntry Entry(RegisterRow row, IReadOnlyList<(LiveTerm Term, FootprintTermRef Ref)> gives)
    {
        var facts = Read(row.Facts);
        var mapped = new List<TenantRegisterMappedLine>();
        var unmapped = new List<string>();
        foreach (var (line, pairs) in LineTerms(row.Authority, facts))
        {
            var terms = gives.Where(g => pairs?.Contains(g.Term.Pair) == true).Select(g => g.Ref).ToList();
            if (terms.Count > 0) mapped.Add(new TenantRegisterMappedLine(line, terms));
            else if (pairs is null || pairs.Count > 0) unmapped.Add(line);
        }
        return new TenantRegisterEntry(new TenantRegisterAuthority(row.Authority, row.AuthorityName), facts, row.SourceUrl, row.ReadAt, row.ChangedAt, mapped, unmapped);
    }

    /// <summary>Key to the live legal_entity term it names, labelled in the reader's language.</summary>
    public static async Task<Dictionary<string, VocabRef>> EntityTerms(AppDb db, OrgUnitsLogic units, IReadOnlyCollection<string> keys, IReadOnlyList<string> order, CancellationToken ct)
    {
        if (keys.Count == 0) return [];
        var terms = await db.TaxonomyTerms.Where(t => t.Dimension.Key == EntityDimension && keys.Contains(t.Key) && t.Active).OrderBy(t => t.Key)
            .Select(t => new { t.Id, t.Key }).ToListAsync(ct);
        var refs = await units.TermRefs(terms.Select(t => (t.Id, t.Key)), order, ct);
        return terms.ToDictionary(t => t.Key, t => refs[t.Id]);
    }

    /// <summary>The library authority whose register is read for companies of the country, or null.</summary>
    public static async Task<(Guid Id, string Key)?> AuthorityForCountry(AppDb db, IRegisters registers, string country, CancellationToken ct)
    {
        if (country.Length == 0) return null;
        var keys = registers.Authorities.ToList();
        var code = country.ToLowerInvariant();
        var found = await db.Authorities.Where(a => keys.Contains(a.Key) && a.Jurisdiction.Key == code).OrderBy(a => a.Key)
            .Select(a => new { a.Id, a.Key }).FirstOrDefaultAsync(ct);
        return found is null ? null : (found.Id, found.Key);
    }

    /// <summary>A register's read as the facts the organisation keeps: other businesses split into names, each branch's country matched to a jurisdiction.</summary>
    public static async Task<RegisterFacts> FactsOf(AppDb db, string authority, LicenceFacts read, CancellationToken ct)
    {
        var labels = await db.JurisdictionLabels.Where(l => l.Vocabulary.Active && l.Vocabulary.Kind == "country")
            .OrderBy(l => l.Vocabulary.SortOrder).ThenBy(l => l.Language).Select(l => new { l.Text, l.Vocabulary.Key }).ToListAsync(ct);
        // A register writes countries in its own language (Danmark), which is one of the labels;
        // the EBA's register writes the ISO code (DK), which is the jurisdiction's key.
        var names = new Dictionary<string, string>();
        foreach (var key in labels.Select(l => l.Key)) names[key] = key;
        foreach (var label in labels) names[label.Text.ToLowerInvariant()] = label.Key;
        return new RegisterFacts(read.Name, read.RegistrationNumber, read.Lei, read.MainBusiness, Split(authority, read.OtherBusinesses),
            read.Licences.Select(l => new RegisterFactsLicence(l.Text, l.GrantedOn)).ToList(),
            read.Branches.Select(b => new RegisterFactsBranch(b.Name, b.CountryName, names.GetValueOrDefault(b.CountryName.ToLowerInvariant()))).ToList(),
            Listed: true, BranchesRead: read.BranchesRead);
    }

    /// <summary>A read whose branch pages could not be read says nothing about the branches: what was stored stays.</summary>
    public static RegisterFacts KeepingBranches(RegisterFacts stored, RegisterFacts fresh) =>
        fresh.BranchesRead ? fresh : fresh with { Branches = stored.Branches, BranchesRead = stored.BranchesRead };

    /// <summary>
    /// Stores changed facts on an entry with an audit event naming what was added and removed:
    /// licences, branches and businesses, by their wording and names.
    /// </summary>
    public static async Task Change(AppDb db, Auditor auditor, RegisterEntry entry, RegisterFacts facts, string sourceUrl, DateTime readAt, Actor actor, CancellationToken ct)
    {
        var old = Read(entry.Facts);
        entry.Facts = Stored(facts);
        entry.SourceUrl = sourceUrl;
        entry.ReadAt = entry.ChangedAt = readAt;
        entry.Version += 1;
        await db.SaveChangesAsync(ct);
        static List<string> Added(IEnumerable<string> before, IEnumerable<string> after) => after.Distinct().Except(before).ToList();
        var lists = new (string Name, List<string> Before, List<string> After)[]
        {
            ("licences", old.Licences.Select(l => l.Text).ToList(), facts.Licences.Select(l => l.Text).ToList()),
            ("branches", old.Branches.Select(b => b.Name).ToList(), facts.Branches.Select(b => b.Name).ToList()),
            ("businesses", old.OtherBusinesses.Prepend(old.MainBusiness).ToList(), facts.OtherBusinesses.Prepend(facts.MainBusiness).ToList()),
        };
        var after = new Dictionary<string, object?>();
        foreach (var (name, before, now) in lists)
        {
            after[$"{name}Added"] = Added(before, now);
            after[$"{name}Removed"] = Added(now, before);
        }
        after["listed"] = facts.Listed;
        after["version"] = entry.Version;
        await auditor.Record(new AuditEntry("register_entry.changed", "register_entry", entry.Id, facts.Name, "A public register's facts on a company changed.",
            new { listed = old.Listed, version = entry.Version - 1 }, after, Actor: actor), ct);
    }
}

/// <summary>
/// The public registers' lookups (TEN-07; PUBLIC_REGISTERS.md 3.1, 5.2). Starting one writes a
/// queued row and hands it to the worker; the organisation changes only when a person applies
/// the result, and applying writes no licence row and no scope term.
/// </summary>
internal sealed class RegisterLookupLogic(AppDb db, Caller caller, Auditor auditor, RegistersSettings settings, TimeProvider clock, OrgUnitsLogic units)
{
    public const string Topic = "register_lookup.started";
    private const string Subject = "register_lookup";

    /// <summary>
    /// An LEI (upper-cased) or a registration number as typed, else 422 invalid_query before
    /// anything is written. One lookup at a time, and at most REGISTERS_LOOKUPS_PER_HOUR an hour:
    /// each holds a worker and sends the registers hundreds of requests.
    /// </summary>
    public async Task<RegisterLookupOut> Start(string query, CancellationToken ct)
    {
        query = (query ?? "").Trim();
        if (RegisterText.Lei().IsMatch(query.ToUpperInvariant())) query = query.ToUpperInvariant();
        else if (!RegisterText.RegistrationNumber().IsMatch(query))
            throw Problems.Of("invalid_query", "Type an organisation number, such as 556000-0001, or a 20-character LEI.");
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({Subject}))", ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var stale = now.AddSeconds(-2 * settings.JobSeconds);
        if (await db.RegisterLookups.AnyAsync(l => (l.Status == "queued" || l.Status == "running") && l.CreatedAt > stale, ct))
            throw new ProblemException(409, "lookup_in_progress", "A lookup in the public registers is already running. Wait for it to finish.");
        var hourAgo = now.AddHours(-1);
        if (await db.RegisterLookups.CountAsync(l => l.CreatedAt > hourAgo, ct) >= settings.LookupsPerHour)
            throw Problems.Of("rate_limited", $"Your organisation has started {settings.LookupsPerHour} lookups in the last hour. Try again later.");
        var lookup = new RegisterLookup
        {
            Id = Guid.CreateVersion7(), Query = query, Status = "queued", CreatedAt = now, Error = "", Result = "{}", RequestedById = caller.RequireUserId(),
        };
        db.RegisterLookups.Add(lookup);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("register_lookup.started", Subject, lookup.Id, query, "Started a lookup in the public registers.",
            After: new { query }, Topic: Topic, Payload: new { lookupId = lookup.Id }), ct);
        return await Out(lookup, ct);
    }

    public async Task<RegisterLookupOut> Read(Guid id, CancellationToken ct) =>
        await Out(await db.RegisterLookups.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw Problems.NotFound(), ct);

    private static IReadOnlyList<RegisterLookupCompany> Companies(RegisterLookup lookup) =>
        JsonSerializer.Deserialize<RegisterLookupResult>(lookup.Result, JsonOptions.Api)?.Entities ?? [];

    private sealed record Entity(Guid Id, string Lei, string OrgNumber, string CountryCode);

    private Task<List<Entity>> LegalEntities(CancellationToken ct) => db.OrgUnits.Where(u => u.Kind == "legal_entity" && u.Active)
        .OrderBy(u => u.Name).ThenBy(u => u.Id).Select(u => new Entity(u.Id, u.Lei, u.OrgNumber, u.CountryCode)).ToListAsync(ct);

    /// <summary>The active legal entity that is this company: the same LEI, else the same registration number (digits compared) in the same country or with none recorded.</summary>
    private static Entity? Match(List<Entity> entities, RegisterLookupCompany company)
    {
        var number = RegisterText.Digits(company.RegistrationNumber);
        return entities.FirstOrDefault(u => u.Lei.Length > 0 && u.Lei == company.Lei)
            ?? entities.FirstOrDefault(u => number.Length > 0 && RegisterText.Digits(u.OrgNumber) == number && (u.CountryCode.Length == 0 || u.CountryCode == company.Country));
    }

    private static string? EntityType(RegisterLookupCompany company) =>
        company.Facts is null || company.Authority is null ? null : RegisterReading.EntityType(company.Authority, company.Facts);

    /// <summary>The lookup with what the organisation already says about each company computed now, so it is never stale.</summary>
    private async Task<RegisterLookupOut> Out(RegisterLookup lookup, CancellationToken ct)
    {
        var companies = Companies(lookup);
        var entities = await LegalEntities(ct);
        var refs = await RegisterReading.EntityTerms(db, units, companies.Select(EntityType).OfType<string>().ToHashSet(), await units.Order(ct), ct);
        var rows = companies.Select(c => new RegisterLookupEntity(c.Lei, c.Name, c.RegistrationNumber, c.Country, c.ParentLei, c.LeiStatus, c.Authority,
            c.Facts, c.SourceUrl, Match(entities, c)?.Id, c.Facts is not null,
            c.Facts is not null && c.Authority is not null ? RegisterReading.Unmapped(c.Authority, c.Facts) : [],
            EntityType(c) is { } type ? refs.GetValueOrDefault(type) : null)).ToList();
        return new RegisterLookupOut(lookup.Id, lookup.Query, lookup.Status, lookup.Error.Length > 0 ? lookup.Error : null, lookup.CreatedAt, lookup.CompletedAt, rows);
    }

    /// <summary>
    /// Adds the chosen companies, parents first; every refusal comes before any write. One the
    /// organisation has is linked and left as it is; any other is added as a legal entity under
    /// the nearest chosen company above it, else under the group, and each gets its facts stored.
    /// </summary>
    public async Task<RegisterApplyOut> Apply(Guid id, RegisterApplyBody body, CancellationToken ct)
    {
        if (body.Leis is null || body.Leis.Count is 0 or > 100 || body.Leis.Any(l => l is null || l.Length > 20))
            throw Problems.Invalid("leis", "validation_error", "Choose 1 to 100 companies by LEI.");
        var lookup = await db.RegisterLookups.FromSql($"SELECT * FROM register_lookup WHERE id = {id} FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct)
            ?? throw Problems.NotFound();
        if (lookup.Status != "succeeded")
            throw Problems.Of("lookup_not_done", "This lookup has not finished. Wait until it has, then add the companies.");
        var companies = Companies(lookup);
        var byLei = companies.ToDictionary(c => c.Lei);
        var unknown = body.Leis.Distinct().Where(l => !byLei.ContainsKey(l)).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_lei", $"Not a company this lookup found: {string.Join(", ", unknown.Take(5))}.");
        var chosen = companies.Where(c => body.Leis.Contains(c.Lei)).ToList();
        var entities = await LegalEntities(ct);
        var group = await db.OrgUnits.Where(u => u.Kind == "group" && u.Active).OrderBy(u => u.Name).ThenBy(u => u.Id).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
        var order = await units.Order(ct);
        var refs = await RegisterReading.EntityTerms(db, units, chosen.Select(EntityType).OfType<string>().ToHashSet(), order, ct);
        var authorityKeys = chosen.Select(c => c.Authority).OfType<string>().Distinct().ToList();
        var authorities = await db.Authorities.Where(a => authorityKeys.Contains(a.Key)).ToDictionaryAsync(a => a.Key, a => a.Id, ct);
        var placed = new Dictionary<string, Guid>();
        var created = 0;
        var actor = caller.Actor;
        foreach (var company in chosen)
        {
            if (Match(entities, company) is { } existing) placed[company.Lei] = existing.Id;
            else
            {
                var type = EntityType(company);
                var parent = PlacedAncestor(company, byLei, placed) ?? group;
                placed[company.Lei] = (await units.Create(new TenantOrgUnitBody("legal_entity", company.Name, parent, company.RegistrationNumber, company.Lei,
                    company.Country, type is not null && refs.ContainsKey(type) ? type : null), ct)).Id;
                created++;
            }
            if (company.Facts is not null && company.Authority is not null && authorities.TryGetValue(company.Authority, out var authority) && lookup.CompletedAt is { } read)
                await Store(placed[company.Lei], authority, company.Facts, company.SourceUrl ?? "", read, actor, ct);
        }
        await auditor.Record(new AuditEntry("register_lookup.applied", Subject, lookup.Id, lookup.Query,
            "Added the chosen companies from the public registers to the organisation.", After: new { created, linked = chosen.Count - created }), ct);
        return new RegisterApplyOut(created, chosen.Count - created, await units.UnitsOut(chosen.Select(c => placed[c.Lei]).ToList(), order, ct));
    }

    /// <summary>The unit of the nearest company above this one that was chosen, if any.</summary>
    private static Guid? PlacedAncestor(RegisterLookupCompany company, Dictionary<string, RegisterLookupCompany> byLei, Dictionary<string, Guid> placed)
    {
        var parent = company.ParentLei;
        var seen = new HashSet<string>();
        while (parent is not null && !placed.ContainsKey(parent) && byLei.ContainsKey(parent) && seen.Add(parent)) parent = byLei[parent].ParentLei;
        return parent is not null && placed.TryGetValue(parent, out var unit) ? unit : null;
    }

    /// <summary>A company's facts from a lookup: stored the first time, changed when they differ and are newer, left alone otherwise.</summary>
    private async Task Store(Guid unitId, Guid authorityId, RegisterFacts facts, string sourceUrl, DateTime readAt, Actor actor, CancellationToken ct)
    {
        var entry = await db.RegisterEntries.FromSql($"SELECT * FROM register_entry WHERE org_unit_id = {unitId} AND authority_id = {authorityId} FOR UPDATE")
            .AsTracking().SingleOrDefaultAsync(ct);
        if (entry is null)
        {
            entry = new RegisterEntry
            {
                Id = Guid.CreateVersion7(), OrgUnitId = unitId, AuthorityId = authorityId, Facts = RegisterReading.Stored(facts), SourceUrl = sourceUrl,
                ReadAt = readAt, ChangedAt = readAt, Version = 1,
            };
            db.RegisterEntries.Add(entry);
            await db.SaveChangesAsync(ct);
            await auditor.Record(new AuditEntry("register_entry.created", "register_entry", entry.Id, facts.Name, "Stored a company's facts from a public register.",
                After: new { orgUnitId = unitId.ToString(), licences = facts.Licences.Count, branches = facts.Branches.Count, listed = facts.Listed }, Actor: actor), ct);
        }
        else if (entry.ReadAt < readAt)
        {
            facts = RegisterReading.KeepingBranches(RegisterReading.Read(entry.Facts), facts);
            if (RegisterReading.Stored(RegisterReading.Read(entry.Facts)) != RegisterReading.Stored(facts))
                await RegisterReading.Change(db, auditor, entry, facts, sourceUrl, readAt, actor, ct);
        }
    }
}

/// <summary>
/// The worker's half of a lookup, in the dispatcher's transaction: find the company in GLEIF,
/// walk the companies under it, read each one's register, then store the result or fail whole,
/// never partially. Only a queued lookup runs, under a row lock, so a second delivery changes nothing.
/// </summary>
internal sealed class RegisterLookupRunner(AppDb db, Auditor auditor, IRegisters registers, RegistersSettings settings, TimeProvider clock) : IOutboxHandler
{
    private static readonly Actor Runner = Actor.System("register lookup");

    public IReadOnlyCollection<string> Topics { get; } = [RegisterLookupLogic.Topic];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var id = JsonElement.Parse(evt.Payload).GetProperty("lookupId").GetGuid();
        var lookup = await db.RegisterLookups.FromSql($"SELECT * FROM register_lookup WHERE id = {id} FOR UPDATE").AsTracking().SingleOrDefaultAsync(ct);
        if (lookup is null || lookup.Status != "queued") return;
        List<RegisterLookupCompany> companies;
        try
        {
            var found = await registers.Find(lookup.Query, ct);
            if (found.Count != 1)
            {
                await Finish(lookup, found.Count == 0 ? "lookup_not_found" : "lookup_ambiguous", [], ct);
                return;
            }
            var deadline = RegisterText.DeadlineIn(settings.JobSeconds);
            var covered = new Dictionary<string, (Guid Id, string Key)?>();
            companies = [];
            foreach (var company in await Group(found[0], deadline, ct))
            {
                RegisterText.InTime(deadline);
                companies.Add(await WithFacts(company, covered, deadline, ct));
            }
        }
        catch (RegisterUnavailable)
        {
            await Finish(lookup, "register_unavailable", [], ct);
            return;
        }
        await Finish(lookup, "", companies, ct);
    }

    /// <summary>The company and the companies under it, breadth first, at most REGISTERS_MAX_ENTITIES.</summary>
    private async Task<List<LeiCompany>> Group(LeiCompany root, long deadline, CancellationToken ct)
    {
        var companies = new List<LeiCompany> { root };
        var seen = new HashSet<string> { root.Lei };
        for (var index = 0; index < companies.Count && companies.Count < settings.MaxEntities; index++)
        {
            RegisterText.InTime(deadline);
            foreach (var child in await registers.Children(companies[index].Lei, deadline, ct))
                if (companies.Count < settings.MaxEntities && seen.Add(child.Lei)) companies.Add(child);
        }
        return companies;
    }

    /// <summary>GLEIF's company with the facts of its country's register, where one is read.</summary>
    private async Task<RegisterLookupCompany> WithFacts(LeiCompany company, Dictionary<string, (Guid Id, string Key)?> covered, long deadline, CancellationToken ct)
    {
        if (!covered.TryGetValue(company.Country, out var authority))
            covered[company.Country] = authority = await RegisterReading.AuthorityForCountry(db, registers, company.Country, ct);
        LicenceFacts? read = null;
        if (authority is { } a && RegisterText.RegistrationNumber().IsMatch(company.RegistrationNumber))
            read = await registers.LicenceFacts(a.Key, company.RegistrationNumber, deadline, ct);
        return new RegisterLookupCompany(company.Lei, company.Name, company.RegistrationNumber, company.Country, company.ParentLei, company.LeiStatus,
            authority?.Key, read is null ? null : await RegisterReading.FactsOf(db, authority!.Value.Key, read, ct), read?.SourceUrl);
    }

    private async Task Finish(RegisterLookup lookup, string code, List<RegisterLookupCompany> companies, CancellationToken ct)
    {
        lookup.Status = code.Length > 0 ? "failed" : "succeeded";
        lookup.Error = code;
        lookup.Result = RegisterReading.Stored(new RegisterLookupResult(companies));
        lookup.CompletedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("register_lookup.finished", "register_lookup", lookup.Id, lookup.Query,
            code.Length > 0 ? "A lookup in the public registers failed." : "A lookup in the public registers finished.",
            After: new { status = lookup.Status, error = code.Length > 0 ? code : null, companies = companies.Count, withFacts = companies.Count(c => c.Facts is not null) },
            Actor: Runner), ct);
    }
}

/// <summary>
/// The nightly re-read (TEN-08): once REGISTERS_RECHECK_HOUR (UTC) has come, the register is
/// read again for every entry of an active legal entity not yet read since then. A change is
/// stored with its audit event, an unchanged read moves the read date, and a register that
/// cannot be read is skipped and tried again at the next run. A register is read with no
/// transaction open and no row locked, and each entry is then stored in a transaction of its
/// own, so a slow register holds nothing and what was read stays read when a later one fails.
/// Nothing logs a number or a name.
/// </summary>
internal sealed class RegisterRecheck(AppDb db, Auditor auditor, IRegisters registers, RegistersSettings settings, TimeProvider clock,
    ILogger<RegisterRecheck> log) : IScheduledJob
{
    private static readonly Actor Reader = Actor.System("register re-read");

    public string Name => "register-recheck";

    // Every half hour, so the hour is never missed; the read date keeps it to once a day.
    public TimeSpan Every => TimeSpan.FromMinutes(30);

    public async Task Run(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (now.Hour != settings.RecheckHour) return;
        var since = now.Date.AddHours(settings.RecheckHour);
        var due = await db.RegisterEntries.Where(e => e.OrgUnit.Active && e.ReadAt < since)
            .OrderBy(e => e.OrgUnitId).ThenBy(e => e.AuthorityId).ThenBy(e => e.Id)
            .Select(e => new { e.Id, e.Facts, Authority = e.Authority.Key }).ToListAsync(ct);
        var deadline = RegisterText.DeadlineIn(settings.JobSeconds);
        foreach (var entry in due)
        {
            if (Environment.TickCount64 > deadline)
            {
                // The rest keep their facts and read date, and are read again at the next run.
                log.LogWarning("register re-read stopped at its time limit {RegisterEntryId}", entry.Id);
                break;
            }
            var number = RegisterReading.Read(entry.Facts).RegistrationNumber;
            var at = clock.GetUtcNow().UtcDateTime;
            LicenceFacts? read;
            try
            {
                if (!RegisterText.RegistrationNumber().IsMatch(number)) throw new RegisterUnavailable("the stored number cannot be looked up");
                read = await registers.LicenceFacts(entry.Authority, number, deadline, ct);
            }
            catch (RegisterUnavailable)
            {
                log.LogWarning("register re-read skipped {RegisterEntryId}", entry.Id);
                continue;
            }
            await db.InTransaction(() => Store(entry.Id, since, read, at, ct), ct);
        }
    }

    /// <summary>Stores what the register answered. The entry is locked and read again: a lookup may have stored newer facts while the register answered, and then this read is dropped.</summary>
    private async Task Store(Guid entryId, DateTime since, LicenceFacts? read, DateTime at, CancellationToken ct)
    {
        var entry = await db.RegisterEntries.FromSql($"SELECT * FROM register_entry WHERE id = {entryId} AND read_at < {since} FOR UPDATE")
            .AsTracking().Include(e => e.Authority).SingleOrDefaultAsync(ct);
        if (entry is null) return;
        var stored = RegisterReading.Read(entry.Facts);
        var fresh = read is null
            ? stored with { Licences = [], Branches = [], Listed = false }
            : RegisterReading.KeepingBranches(stored, await RegisterReading.FactsOf(db, entry.Authority.Key, read, ct));
        if (RegisterReading.Stored(fresh) != RegisterReading.Stored(stored))
        {
            await RegisterReading.Change(db, auditor, entry, fresh, read?.SourceUrl ?? entry.SourceUrl, at, Reader, ct);
            return;
        }
        entry.ReadAt = at;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("register_entry.read", "register_entry", entry.Id, stored.Name,
            "A public register was read again and nothing had changed.", After: new { readAt = at.ToString("O") }, Actor: Reader), ct);
    }
}
