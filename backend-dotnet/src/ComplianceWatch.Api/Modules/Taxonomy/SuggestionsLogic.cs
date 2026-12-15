using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Feedback;
using ComplianceWatch.Platform.Auth;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>One authority's mapping from register wording to (dimension, key) terms.</summary>
internal sealed record RegisterMapping(
    Dictionary<string, List<(string Dimension, string Key)>> Categories,
    List<(string Phrase, List<(string Dimension, string Key)> Terms, bool Exact)> Licences)
{
    private static readonly Lazy<Dictionary<string, RegisterMapping>> All = new(Load);

    public static RegisterMapping For(string authority) => All.Value.GetValueOrDefault(authority) ?? new RegisterMapping([], []);

    private static Dictionary<string, RegisterMapping> Load()
    {
        static List<(string, string)> Terms(JsonElement list) =>
            list.EnumerateArray().Select(t => t.GetString()!.Split(':')).Select(p => (p[0], p[1])).ToList();
        var mappings = new Dictionary<string, RegisterMapping>();
        using var document = JsonDocument.Parse(RegisterTermsJson.Text);
        foreach (var authority in document.RootElement.EnumerateObject())
        {
            if (authority.Name == "about") continue;
            var categories = authority.Value.GetProperty("categories").EnumerateObject().ToDictionary(c => c.Name, c => Terms(c.Value));
            var licences = authority.Value.GetProperty("licences").EnumerateArray().Select(rule =>
            {
                var exact = rule.TryGetProperty("equals", out var equals);
                var phrase = (exact ? equals : rule.GetProperty("contains")).GetString()!.Trim().ToLowerInvariant();
                return (phrase, Terms(rule.GetProperty("terms")), exact);
            }).ToList();
            mappings[authority.Name] = new RegisterMapping(categories, licences);
        }
        return mappings;
    }

    /// <summary>The terms a licence line gives, or null when it matches no phrase.</summary>
    public List<(string Dimension, string Key)>? LicenceTerms(string text)
    {
        var line = text.Trim().ToLowerInvariant();
        var hits = Licences.Where(l => l.Exact ? l.Phrase == line : line.Contains(l.Phrase, StringComparison.Ordinal)).ToList();
        return hits.Count == 0 ? null : hits.SelectMany(h => h.Terms).ToList();
    }

    /// <summary>Every term the mapping can produce: a term outside it is a choice no licence answers.</summary>
    public IEnumerable<(string Dimension, string Key)> Derivable => Categories.Values.SelectMany(t => t).Concat(Licences.SelectMany(l => l.Terms));
}

/// <summary>
/// The regulatory scope suggested from the legal entities' public register facts (FP-05):
/// terms to add and remove, and what each company's own scope should leave out. A suggestion
/// changes nothing; a person asks for it as a request, which a second person approves.
/// </summary>
internal sealed class SuggestionsLogic(AppDb db, Caller caller, FootprintLogic footprint)
{
    private const string MarketDimension = "jurisdiction";
    private static readonly string[] EntityScopeDimensions = ["regime", "service_type", "licensed_activity"];

    private sealed class Company(Guid id, string name)
    {
        public Guid Id { get; } = id;
        public string Name { get; } = name;
        public Dictionary<string, HashSet<string>> Derived { get; } = [];
        public Dictionary<(string, string), List<string>> Sources { get; } = [];
        public bool KnownBusiness { get; set; }
        public string MainBusiness { get; set; } = "";
        public Dictionary<string, List<string?>> Markets { get; } = [];
    }

    private static List<string> Strings(JsonElement facts, string name) =>
        facts.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Select(e => e.GetString() ?? "").ToList() : [];

    public async Task<FootprintSuggestions> Suggestions(CancellationToken ct)
    {
        var entries = await db.RegisterEntries.Where(e => e.OrgUnit.Active && e.OrgUnit.Kind == "legal_entity")
            .OrderBy(e => e.OrgUnit.Name).ThenBy(e => e.OrgUnitId).ThenBy(e => e.Authority.Key)
            .Select(e => new { e.OrgUnitId, Name = e.OrgUnit.Name, e.OrgUnit.CountryCode, Authority = e.Authority.Key, e.Facts, e.ReadAt }).ToListAsync(ct);
        var companies = new Dictionary<Guid, Company>();
        var derivable = new Dictionary<string, HashSet<string>>();
        foreach (var entry in entries)
        {
            var mapping = RegisterMapping.For(entry.Authority);
            foreach (var (dimension, key) in mapping.Derivable) Add(derivable, dimension, key);
            using var document = JsonDocument.Parse(entry.Facts);
            var facts = document.RootElement;
            if (!(facts.TryGetProperty("listed", out var listed) && listed.ValueKind == JsonValueKind.True)) continue;
            if (!companies.TryGetValue(entry.OrgUnitId, out var company)) companies[entry.OrgUnitId] = company = new Company(entry.OrgUnitId, entry.Name);
            var main = facts.TryGetProperty("mainBusiness", out var m) ? m.GetString() ?? "" : "";
            foreach (var business in Strings(facts, "otherBusinesses").Prepend(main))
                foreach (var term in mapping.Categories.GetValueOrDefault(business) ?? [])
                    Source(company, term, business);
            if (facts.TryGetProperty("licences", out var licences))
                foreach (var licence in licences.EnumerateArray())
                {
                    var text = licence.GetProperty("text").GetString() ?? "";
                    foreach (var term in mapping.LicenceTerms(text) ?? []) Source(company, term, text);
                }
            if (mapping.Categories.ContainsKey(main))
            {
                company.KnownBusiness = true;
                company.MainBusiness = main;
            }
            if (!string.IsNullOrEmpty(entry.CountryCode)) MarketOf(company, entry.CountryCode.ToLowerInvariant()).Add(null);
            if (facts.TryGetProperty("branches", out var branches))
                foreach (var branch in branches.EnumerateArray())
                    if (branch.TryGetProperty("jurisdiction", out var j) && j.GetString() is { Length: > 0 } market)
                        MarketOf(company, market).Add(branch.GetProperty("name").GetString());
        }
        DateTime? readAt = entries.Count == 0 ? null : entries.Max(e => e.ReadAt);
        if (companies.Count == 0) return new FootprintSuggestions([], [], [], [], readAt);

        var restricting = await footprint.Restricting(ct);
        var dimensions = derivable.Keys.Where(restricting.All.Contains).ToList();
        var wanted = dimensions.Append(MarketDimension).ToList();
        var terms = (await Terms.Infos(db.TaxonomyTerms.Where(t => t.Active && t.Dimension.Active && wanted.Contains(t.Dimension.Key))).ToListAsync(ct))
            .Where(t => t.Dimension != MarketDimension || t.JurisdictionId != null).ToDictionary(t => (t.Dimension, t.Key));
        var live = new Dictionary<string, HashSet<string>>();
        foreach (var (dimension, key) in terms.Keys) Add(live, dimension, key);
        var scope = await footprint.Footprint(ct);
        var adds = new Dictionary<(string, string), List<(Company, string?)>>();
        var removes = new Dictionary<(string, string), List<(Company, string?)>>();
        List<(Company, string?)> Reasons(string dimension, string key) => companies.Values
            .Where(c => c.Derived.GetValueOrDefault(dimension)?.Contains(key) == true)
            .SelectMany(c => (c.Sources.GetValueOrDefault((dimension, key)) ?? [null!]).Select(line => (c, (string?)line))).ToList();
        foreach (var dimension in dimensions)
        {
            var liveKeys = live.GetValueOrDefault(dimension) ?? [];
            var bound = derivable[dimension].Intersect(liveKeys).ToHashSet();
            var held = companies.Values.SelectMany(c => c.Derived.GetValueOrDefault(dimension) ?? []).Where(liveKeys.Contains).ToHashSet();
            var current = scope.GetValueOrDefault(dimension) ?? [];
            if (current.Count == 0)
            {
                if (held.Count > 0 && bound.Except(held).Any())
                    foreach (var key in held.Union(liveKeys.Except(bound))) adds[(dimension, key)] = Reasons(dimension, key);
                continue;
            }
            foreach (var key in held.Except(current)) adds[(dimension, key)] = Reasons(dimension, key);
            var gone = current.Intersect(bound).Except(held).ToList();
            if (gone.Count > 0 && current.Except(gone).Any())
                foreach (var key in gone) removes[(dimension, key)] = [];
        }
        var currentMarkets = scope.GetValueOrDefault(MarketDimension) ?? [];
        foreach (var company in companies.Values)
            foreach (var (market, lines) in company.Markets)
                if (live.GetValueOrDefault(MarketDimension)?.Contains(market) == true && !currentMarkets.Contains(market))
                {
                    if (!adds.TryGetValue((MarketDimension, market), out var reasons)) adds[(MarketDimension, market)] = reasons = [];
                    reasons.AddRange(lines.Select(line => (company, line)));
                }

        var unitIds = companies.Keys.ToList();
        var outside = (await db.EntityScopeExclusions.Where(e => unitIds.Contains(e.OrgUnitId))
            .Select(e => new { e.OrgUnitId, Dimension = e.Term.Dimension.Key, e.Term.Key }).ToListAsync(ct))
            .GroupBy(e => e.OrgUnitId).ToDictionary(g => g.Key, g => g.Select(e => (e.Dimension, e.Key)).ToHashSet());
        var excludes = new List<(Company, List<(string, string)>)>();
        var includes = new List<(Company, List<(string, string)>)>();
        foreach (var company in companies.Values.Where(c => c.KnownBusiness))
        {
            var should = EntityScopeDimensions.SelectMany(d => (derivable.GetValueOrDefault(d) ?? []).Intersect(live.GetValueOrDefault(d) ?? [])
                .Except(company.Derived.GetValueOrDefault(d) ?? []).Select(k => (d, k))).ToHashSet();
            var already = outside.GetValueOrDefault(company.Id) ?? [];
            var more = Ordered(should.Except(already), terms);
            if (more.Count > 0) excludes.Add((company, more));
            var back = Ordered(already.Except(should).Where(terms.ContainsKey), terms);
            if (back.Count > 0) includes.Add((company, back));
        }
        var used = Ordered(adds.Keys.Concat(removes.Keys).Concat(excludes.Concat(includes).SelectMany(e => e.Item2)).Distinct(), terms);
        var refs = await Terms.Refs(db, used.Select(p => terms[p]).ToList(), await Reading.LanguageOrder(db, caller, ct), ct);
        var labelled = used.Select((p, i) => (p, refs[i])).ToDictionary(x => x.p, x => x.Item2);
        FootprintSuggestionLine Line((string, string) pair, List<(Company, string?)> behind) =>
            new(labelled[pair], behind.Select(b => new FootprintSuggestionReason(new NamedRef(b.Item1.Id, b.Item1.Name), b.Item2)).ToList());
        FootprintEntitySuggestion CompanyLine(Company company, List<(string, string)> pairs) =>
            new(new NamedRef(company.Id, company.Name), company.MainBusiness, pairs.Select(p => labelled[p]).ToList());
        return new FootprintSuggestions(
            used.Where(adds.ContainsKey).Select(p => Line(p, adds[p])).ToList(),
            used.Where(removes.ContainsKey).Select(p => Line(p, removes[p])).ToList(),
            excludes.Select(e => CompanyLine(e.Item1, e.Item2)).ToList(),
            includes.Select(e => CompanyLine(e.Item1, e.Item2)).ToList(),
            readAt);
    }

    private static void Add(Dictionary<string, HashSet<string>> map, string dimension, string key)
    {
        if (!map.TryGetValue(dimension, out var keys)) map[dimension] = keys = [];
        keys.Add(key);
    }

    private static void Source(Company company, (string Dimension, string Key) term, string line)
    {
        Add(company.Derived, term.Dimension, term.Key);
        if (!company.Sources.TryGetValue(term, out var lines)) company.Sources[term] = lines = [];
        lines.Add(line);
    }

    private static List<string?> MarketOf(Company company, string market)
    {
        if (!company.Markets.TryGetValue(market, out var lines)) company.Markets[market] = lines = [];
        return lines;
    }

    private static List<(string, string)> Ordered(IEnumerable<(string, string)> pairs, Dictionary<(string, string), TermInfo> terms) =>
        pairs.Where(terms.ContainsKey).OrderBy(p => terms[p].DimensionOrder).ThenBy(p => terms[p].SortOrder).ThenBy(p => terms[p].Key, StringComparer.Ordinal).ToList();
}
