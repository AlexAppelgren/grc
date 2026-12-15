using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

using FootprintTermRef = ComplianceWatch.Modules.Taxonomy.FootprintTermRef;

namespace ComplianceWatch.Modules.Register;

/// <summary>How the register names a library obligation: its title, its place and its instrument.</summary>
public sealed record Heading(Guid ObligationId, string StableKey, string Title, string RefLabel, string ShortName, Guid InstrumentId, string InstrumentKey, bool Private, bool UnderStandard)
{
    public string Subject => $"{ShortName}, {RefLabel}";
}

/// <summary>An obligation in the working inventory and the legal entities it spans (D-42).</summary>
public sealed record Offer(Guid ObligationId, Guid InstrumentId, IReadOnlyList<Guid> Spanned)
{
    /// <summary>The row an answer for this entity lands on: its own where the obligation spans two or more, else the whole.</summary>
    public Guid? Target(Guid entityId) => Spanned.Count >= 2 ? entityId : null;
}

/// <summary>
/// The reads every part of the register shares: the reader's language order, labels, headings,
/// the working inventory (FP-03) and which legal entities an obligation spans (D-42). The SEB
/// edition holds one organisation, so what row-level security narrowed in Django reads whole.
/// </summary>
public sealed partial class RegisterReading(AppDb db, Caller caller, RegisterSettings settings)
{
    public const string NotAssessed = "not_assessed";
    public const string Applies = "applies";
    public const string DoesNotApply = "does_not_apply";

    /// <summary>Stored kind to the wire word, and back.</summary>
    public static readonly IReadOnlyDictionary<string, string> WordOf = new Dictionary<string, string>
    {
        [Applies] = "applies", [DoesNotApply] = "not_applicable", [NotAssessed] = "under_assessment",
    };

    public static readonly IReadOnlyDictionary<string, string> KindOf = WordOf.ToDictionary(p => p.Value, p => p.Key);

    /// <summary>The compliance categories, worst first.</summary>
    public static readonly string[] WorstFirst = ["gap", "partly", "not_assessed", "compliant"];

    public static int Rank(string? kind)
    {
        var index = kind is null ? -1 : Array.IndexOf(WorstFirst, kind);
        return index < 0 ? WorstFirst.Length : index;
    }

    // The obligation's own terms plus its instrument's regime and the terms mirroring the
    // jurisdictions its rules reach, as one uuid[] (library reading.scope_term_ids).
    public const string ScopeTermsSql = """
        array_cat(
          ARRAY(SELECT ot.term_id FROM obligation_term ot WHERE ot.obligation_id = o.id),
          ARRAY(SELECT t.id FROM taxonomy_term t LEFT JOIN jurisdiction tj ON tj.id = t.jurisdiction_id
                WHERE t.id = i.regime_id OR t.jurisdiction_id = i.jurisdiction_id OR tj.parent_id = i.jurisdiction_id))
        """;

    private string[]? order;

    /// <summary>Whose language order to read when no person is calling: the person a background run acts for.</summary>
    public Guid? Reader { get; set; }

    /// <summary>The caller's content language order: their locale, the organisation's default language, then English.</summary>
    public async Task<string[]> Order(CancellationToken ct)
    {
        if (order is not null) return order;
        var list = new List<string>();
        if ((Reader ?? caller.UserId) is { } userId
            && await db.AppUsers.Where(u => u.Id == userId && u.Locale != null).Select(u => u.Locale!.Key).FirstOrDefaultAsync(ct) is { } locale)
            list.Add(locale);
        if (await db.Organisations.Where(o => o.DefaultLanguage != null).Select(o => o.DefaultLanguage!.Key).FirstOrDefaultAsync(ct) is { } language)
            list.Add(language);
        list.Add("en");
        return order = [.. list];
    }

    /// <summary>The one label resolver: the first language of the order, the original, any label, then the key.</summary>
    public static string LabelOf(IReadOnlyList<(string Language, string Text, bool Original)> labels, IReadOnlyList<string> order, string key)
    {
        foreach (var code in order)
            foreach (var label in labels)
                if (label.Language == code && label.Text.Length > 0) return label.Text;
        foreach (var label in labels)
            if (label.Original && label.Text.Length > 0) return label.Text;
        foreach (var label in labels)
            if (label.Text.Length > 0) return label.Text;
        return key;
    }

    private sealed class VocabRow
    {
        public Guid Id { get; set; }
        public string Key { get; set; } = "";
        public string? Kind { get; set; }
        public string? Language { get; set; }
        public string? Text { get; set; }
        public bool? IsOriginal { get; set; }
    }

    /// <summary>
    /// {key, kind, label} for rows of one vocabulary table, in one query. The table name is a
    /// constant of this module's code, never input.
    /// </summary>
    public async Task<Dictionary<Guid, VocabRef>> Vocab(string table, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0) return [];
        if (!VocabularyTables.Contains(table)) throw new ArgumentException("Not a vocabulary table", nameof(table));
#pragma warning disable EF1002 // the table name is one of the constants above; the ids are parameters
        var rows = await db.Database.SqlQueryRaw<VocabRow>(
            $"""
            SELECT v.id AS "Id", v.key AS "Key", v.kind AS "Kind", l.language AS "Language", l.text AS "Text", l.is_original AS "IsOriginal"
            FROM {table} v LEFT JOIN {table}_label l ON l.vocabulary_id = v.id
            WHERE v.id = ANY(@p0) ORDER BY l.language
            """, new Npgsql.NpgsqlParameter("p0", wanted)).ToListAsync(ct);
#pragma warning restore EF1002
        var languages = await Order(ct);
        return rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g =>
        {
            var first = g.First();
            var labels = g.Where(r => r.Language is not null).Select(r => (r.Language!, r.Text!, r.IsOriginal ?? false)).ToList();
            return new VocabRef(first.Key, first.Kind, LabelOf(labels, languages, first.Key));
        });
    }

    public async Task<VocabRef?> MaybeVocab(string table, Guid? id, CancellationToken ct) =>
        id is { } value ? (await Vocab(table, [value], ct))[value] : null;

    private static readonly HashSet<string> VocabularyTables =
        ["compliance_status", "risk_rating", "team", "gap_status", "gap_source", "risk_acceptance_reason", "link_kind", "jurisdiction"];

    private sealed class TermRow
    {
        public Guid Id { get; set; }
        public string Key { get; set; } = "";
        public string Dimension { get; set; } = "";
        public int DimensionOrder { get; set; }
        public int SortOrder { get; set; }
        public string? Language { get; set; }
        public string? Text { get; set; }
        public bool? IsOriginal { get; set; }
    }

    /// <summary>Taxonomy terms as {dimension, key, kind, label}, in the dimension's, then the term's order.</summary>
    public async Task<List<(Guid Id, FootprintTermRef Ref)>> Terms(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0) return [];
        var rows = await db.Database.SqlQuery<TermRow>($"""
            SELECT t.id AS "Id", t.key AS "Key", d.key AS "Dimension", d.sort_order AS "DimensionOrder", t.sort_order AS "SortOrder",
                   l.language AS "Language", l.text AS "Text", l.is_original AS "IsOriginal"
            FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id
            LEFT JOIN taxonomy_term_label l ON l.term_id = t.id
            WHERE t.id = ANY({wanted}) ORDER BY l.language
            """).ToListAsync(ct);
        var languages = await Order(ct);
        return rows.GroupBy(r => r.Id)
            .Select(g => (Row: g.First(), Labels: g.Where(r => r.Language is not null).Select(r => (r.Language!, r.Text!, r.IsOriginal ?? false)).ToList()))
            .OrderBy(x => x.Row.DimensionOrder).ThenBy(x => x.Row.SortOrder).ThenBy(x => x.Row.Key, StringComparer.Ordinal)
            .Select(x => (x.Row.Id, new FootprintTermRef(x.Row.Key, null, LabelOf(x.Labels, languages, x.Row.Key), x.Row.Dimension)))
            .ToList();
    }

    /// <summary>How to name each of these obligations; an id that does not exist is absent.</summary>
    public async Task<Dictionary<Guid, Heading>> Headings(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0) return [];
        var rows = await db.Obligations.Where(o => wanted.Contains(o.Id))
            .Select(o => new
            {
                o.Id, o.StableKey, o.RefLabel, o.InstrumentId, InstrumentKey = o.Instrument.StableKey, o.Instrument.ShortName,
                o.Instrument.OfficialRef, o.Private, Standard = o.Instrument.Level.Kind == "standard",
            })
            .ToListAsync(ct);
        var titles = (await db.ObligationTitles.Where(t => wanted.Contains(t.ObligationId)).ToListAsync(ct)).ToLookup(t => t.ObligationId);
        var languages = await Order(ct);
        return rows.ToDictionary(r => r.Id, r => new Heading(
            r.Id, r.StableKey, Localized(titles[r.Id].ToList(), languages), r.RefLabel, ShownShortName(r.ShortName, r.OfficialRef),
            r.InstrumentId, r.InstrumentKey, r.Private, r.Standard));
    }

    public async Task<Heading> Heading(Guid obligationId, CancellationToken ct) =>
        (await Headings([obligationId], ct)).GetValueOrDefault(obligationId) ?? throw Problems.NotFound("That obligation is not here.");

    /// <summary>A title in the first language of the order that has one, then the original, then any.</summary>
    public static string Localized(IReadOnlyList<ObligationTitle> titles, IReadOnlyList<string> languages)
    {
        var chosen = languages.Select(code => titles.FirstOrDefault(t => t.LanguageId == code)).FirstOrDefault(t => t is not null)
                     ?? titles.FirstOrDefault(t => t.IsOriginal) ?? titles.OrderBy(t => t.LanguageId, StringComparer.Ordinal).FirstOrDefault();
        return chosen?.Text ?? "";
    }

    [GeneratedRegex(@"^(?<kind>[A-ZÆØÅ]{2,4}) nr\.? (?<number>\d+) af \d{1,2}/\d{1,2}/(?<year>\d{4})$")]
    private static partial Regex Danish();

    [GeneratedRegex(@"\((?<union>EU|EC|EEC)\)(?: No)? (?<number>\d+/\d+)$")]
    private static partial Regex UnionAct();

    [GeneratedRegex(@"Directive (?<number>\d{4}/\d+)/(?<union>EU|EC|EEC)$")]
    private static partial Regex UnionDirective();

    [GeneratedRegex(@"^CELEX 3(?<year>\d{4})[RLD](?<number>\d{4})$")]
    private static partial Regex Celex();

    private static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>The name an instrument goes by on screen (D-133): its short name when short enough, else a compact official reference.</summary>
    public string ShownShortName(string shortName, string officialRef)
    {
        var limit = settings.ShortNameMaxWords;
        if (Words(shortName) <= limit) return shortName;
        var reference = officialRef.Trim();
        if (Danish().Match(reference) is { Success: true } danish) return $"{danish.Groups["kind"]} {danish.Groups["number"]}/{danish.Groups["year"]}";
        var union = UnionAct().Match(reference);
        if (!union.Success) union = UnionDirective().Match(reference);
        if (union.Success) return $"{union.Groups["union"]} {union.Groups["number"]}";
        if (Celex().Match(reference) is { Success: true } celex)
            return $"EU {celex.Groups["year"]}/{int.Parse(celex.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture)}";
        return reference.Length > 0 && Words(reference) <= limit ? reference : shortName;
    }

    /// <summary>The bank's active legal entities, by name.</summary>
    public Task<List<OrgUnit>> LegalEntities(CancellationToken ct) =>
        db.OrgUnits.Include(u => u.EntityTerm).Where(u => u.Kind == "legal_entity" && u.Active).OrderBy(u => u.Name).ThenBy(u => u.Id).ToListAsync(ct);

    public static OrgUnit Company(IEnumerable<OrgUnit> entities, Guid orgUnitId) =>
        entities.FirstOrDefault(e => e.Id == orgUnitId) ?? throw Problems.NotFound("That legal entity is not here.");

    private sealed class ScopeRow
    {
        public Guid Id { get; set; }
        public Guid InstrumentId { get; set; }
        public string StableKey { get; set; } = "";
        public Guid[] Terms { get; set; } = [];
    }

    /// <summary>
    /// The obligations' scope term ids, by stable key: of the given obligations, or of one
    /// instrument (by id or by key), or of all; only the working inventory when inFootprint.
    /// </summary>
    private async Task<List<ScopeRow>> Scopes(Guid[]? ids, Guid? instrumentId, string? instrumentKey, bool inFootprint, CancellationToken ct)
    {
        var sql = $"""
            SELECT o.id AS "Id", o.instrument_id AS "InstrumentId", o.stable_key AS "StableKey", s.terms AS "Terms"
            FROM obligation o JOIN instrument i ON i.id = o.instrument_id
            CROSS JOIN LATERAL (SELECT {ScopeTermsSql} AS terms) s
            WHERE (@ids::uuid[] IS NULL OR o.id = ANY(@ids))
              AND (@instrument::uuid IS NULL OR o.instrument_id = @instrument)
              AND (@key::text IS NULL OR i.stable_key = @key)
              AND (NOT @footprint OR taxonomy_in_footprint(s.terms))
            ORDER BY o.stable_key
            """;
        return await db.Database.SqlQueryRaw<ScopeRow>(sql,
            new Npgsql.NpgsqlParameter("ids", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)ids ?? DBNull.Value },
            new Npgsql.NpgsqlParameter("instrument", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)instrumentId ?? DBNull.Value },
            new Npgsql.NpgsqlParameter("key", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)instrumentKey ?? DBNull.Value },
            new Npgsql.NpgsqlParameter("footprint", inFootprint)).ToListAsync(ct);
    }

    /// <summary>Whether each obligation sits in the bank's working inventory (FP-03).</summary>
    public async Task<HashSet<Guid>> InFootprint(IEnumerable<Guid> ids, CancellationToken ct) =>
        (await Scopes([.. ids.Distinct()], null, null, true, ct)).Select(r => r.Id).ToHashSet();

    /// <summary>
    /// Which entities each scope spans (D-42): an entity spans unless its entity type's
    /// dimension is in the scope without its type, or a dimension it excluded is in the scope
    /// with nothing left once the exclusions are taken out.
    /// </summary>
    private async Task<Func<Guid[], List<Guid>>> SpanRule(IReadOnlyList<OrgUnit> entities, CancellationToken ct)
    {
        var entityIds = entities.Select(e => e.Id).ToArray();
        var excluded = await db.EntityScopeExclusions.Where(x => entityIds.Contains(x.OrgUnitId))
            .Select(x => new { x.OrgUnitId, x.Term.DimensionId, x.TermId }).ToListAsync(ct);
        var guarded = entities.Where(e => e.EntityTerm is not null).Select(e => e.EntityTerm!.DimensionId)
            .Concat(excluded.Select(x => x.DimensionId)).Distinct().ToArray();
        var dimensionOf = await db.TaxonomyTerms.Where(t => guarded.Contains(t.DimensionId)).ToDictionaryAsync(t => t.Id, t => t.DimensionId, ct);
        var outside = excluded.GroupBy(x => x.OrgUnitId)
            .ToDictionary(g => g.Key, g => g.GroupBy(x => x.DimensionId).ToDictionary(d => d.Key, d => d.Select(x => x.TermId).ToHashSet()));
        return terms =>
        {
            var carried = terms.Where(dimensionOf.ContainsKey).GroupBy(t => dimensionOf[t]).ToDictionary(g => g.Key, g => g.ToHashSet());
            var spanned = new List<Guid>();
            foreach (var entity in entities)
            {
                if (entity.EntityTerm is { } type && carried.TryGetValue(type.DimensionId, out var ids) && !ids.Contains(type.Id)) continue;
                var gone = outside.GetValueOrDefault(entity.Id) ?? [];
                if (gone.All(d => !carried.TryGetValue(d.Key, out var have) || have.Except(d.Value).Any())) spanned.Add(entity.Id);
            }
            return spanned;
        };
    }

    /// <summary>The legal entities each of these obligations spans, in the organisation's order.</summary>
    public async Task<Dictionary<Guid, List<OrgUnit>>> Spanned(IEnumerable<Guid> obligationIds, CancellationToken ct)
    {
        var wanted = obligationIds.Distinct().ToArray();
        var entities = await LegalEntities(ct);
        var rule = await SpanRule(entities, ct);
        var scopes = (await Scopes(wanted, null, null, false, ct)).ToDictionary(r => r.Id, r => r.Terms);
        return wanted.ToDictionary(id => id, id =>
        {
            var spans = rule(scopes.GetValueOrDefault(id) ?? []);
            return entities.Where(e => spans.Contains(e.Id)).ToList();
        });
    }

    public async Task<List<RegisterSpannedEntity>> SpannedOf(Guid obligationId, CancellationToken ct) =>
        [.. (await Spanned([obligationId], ct))[obligationId].Select(e => new RegisterSpannedEntity(e.Id, e.Name))];

    /// <summary>The working inventory's obligations, by stable key, each with the entities it spans.</summary>
    public async Task<List<Offer>> Offers(IReadOnlyList<OrgUnit> entities, CancellationToken ct, Guid[]? ids = null, Guid? instrumentId = null, string? instrumentKey = null)
    {
        var rule = await SpanRule(entities, ct);
        return [.. (await Scopes(ids, instrumentId, instrumentKey, true, ct)).Select(r => new Offer(r.Id, r.InstrumentId, rule(r.Terms)))];
    }

    public static NamedRef? Person(AppUser? user) => user is null ? null : new NamedRef(user.Id, user.Name);

    /// <summary>Who may be named an owner or a contact: an active member.</summary>
    public async Task RequireMembers(IEnumerable<Guid> userIds, string code, string detail, CancellationToken ct)
    {
        var wanted = userIds.Distinct().ToArray();
        if (wanted.Length == 0) return;
        var found = await db.Memberships.CountAsync(m => wanted.Contains(m.UserId) && m.DeactivatedAt == null, ct);
        if (found != wanted.Length) throw Problems.Of(code, detail);
    }
}
