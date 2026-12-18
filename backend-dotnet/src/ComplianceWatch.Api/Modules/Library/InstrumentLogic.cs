using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Search;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Library;

/// <summary>A provision version as the tree and the diffs read it.</summary>
public sealed record ProvisionVersionData(Guid Id, Guid ProvisionId, int VersionNumber, DateOnly? EffectiveFrom, string Precision, string TransitionalNote) : IVersioned;

/// <summary>
/// The instruments inventory and card, the provision tree and a provision's diff, the
/// authorities and the content languages (INV-01, INV-02, INV-04, INV-05, INV-09, FP-03, FP-04).
/// Nothing here writes. What a caller may not read is the same 404 as an id that names nothing.
/// </summary>
public sealed class InstrumentLogic(LibraryCore core, ObligationLogic obligations, SearchLogic search, Caller caller)
{
    private AppDb Db => core.Db;

    private sealed record Inst(
        Guid Id, string StableKey, string ShortName, string OfficialRef, string EliUri, string SourceUrl, bool Binding,
        DateOnly? InForceFrom, string InForceFromPrecision, DateOnly? InForceTo, string InForceToPrecision, string ImplementsNote,
        DateTime? LastVerifiedAt, NamedRef? VerifiedBy, bool Private, Guid LevelId, Guid JurisdictionId, Guid RegimeId, InstrumentAuthorityRef? Authority);

    // --- GET /instruments and POST /instruments/search ---

    public Task<InstrumentPage> List(string? instrument, string? regime, string? q, string[]? jurisdiction, ObligationFilters narrow, (int Limit, int Offset) page, CancellationToken ct) =>
        Page(instrument, regime, q, jurisdiction, narrow, null, page, ct);

    /// <summary>
    /// POST /instruments/search (INV-S25): GET /instruments for the phrase, and the hybrid search over the obligations
    /// for it, as of the date asked. The phrase comes in the body, so it never reaches an address or a request log.
    /// </summary>
    public Task<InstrumentPage> Search(InstrumentSearchRequest body, (int Limit, int Offset) page, CancellationToken ct) =>
        Page(body.Instrument, body.Regime, body.Q, body.Jurisdiction?.ToArray(),
            new ObligationFilters(null, body.DutyType, body.Term?.ToArray(), null, body.TenantTag?.ToArray(), null, null, null, body.Footprint, body.Applicability,
                body.ComplianceStatus, body.Owner, body.OwnerTeam, null),
            body.AsOf ?? "", page, ct);

    /// <summary>
    /// The page of instruments. With searchAsOf (the search's date, empty for today) the phrase also runs the hybrid
    /// search over obligations: every filter is read and refused first, so a refused request spends no search and no
    /// model call, then the obligations it finds that every filter lets through list their instruments, best first.
    /// </summary>
    private async Task<InstrumentPage> Page(string? instrument, string? regime, string? q, string[]? jurisdiction, ObligationFilters narrow, string? searchAsOf,
        (int Limit, int Offset) page, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var footprint = ObligationLogic.Footprint(narrow.Footprint, narrow.OutsideFootprint);
        ObligationLogic.Key("instrument", instrument);
        ObligationLogic.Key("regime", regime);
        ObligationLogic.Phrase(q);
        var asOf = ObligationLogic.AsOf(searchAsOf is { Length: > 0 } ? searchAsOf : null) ?? reader.Today;
        var jurisdictions = obligations.Keys("jurisdiction", jurisdiction);
        ObligationLogic.RefuseBeyond(reader, footprint, bankFilters: false);
        // A filter only an obligation has keeps the instruments with at least one obligation it lets through,
        // and each row then counts those; without one an instrument shows whether it has obligations or not.
        var narrowed = narrow.DutyType is not null || narrow.Term is { Length: > 0 } || narrow.TenantTag is { Length: > 0 } || narrow.Applicability is not null
                       || narrow.ComplianceStatus is not null || narrow.Owner is not null || narrow.OwnerTeam is not null;
        Func<SqlArgs, Task<List<string>>> duties = narrowed
            ? args => obligations.Where(narrow, reader, footprint, args, ct)
            : args => Task.FromResult(new List<string> { ObligationView(footprint), LibraryCore.ReachSql(reader, "o", LibraryCore.ObligationScopeSql("o", "i"), args) });
        var args = new SqlArgs();
        var where = new List<string>();
        if (instrument is not null) where.Add($"i.stable_key = {args.P(instrument)}");
        if (regime is not null) where.Add($"i.regime_id IN (SELECT id FROM taxonomy_term WHERE key = {args.P(regime)})");
        if (jurisdictions.Length > 0) where.Add($"i.jurisdiction_id IN (SELECT id FROM jurisdiction WHERE key = ANY({args.P(jurisdictions)}))");
        where.Add(LibraryCore.ViewSql(footprint, reach => LibraryCore.InstrumentScopeSql("i", reach), "i"));
        where.Add(LibraryCore.ReachSql(reader, "i", LibraryCore.InstrumentScopeSql("i"), args));
        // The obligation filters are read and refused here, before any search runs (D in the INV-S25 review).
        if (narrowed) where.Add($"EXISTS (SELECT 1 FROM obligation o WHERE o.instrument_id = i.id AND {string.Join(" AND ", await duties(args))})");

        // The obligations the search finds for q (INV-S25), best first, kept only where every filter lets them through.
        SearchLogic.ObligationMatches? matches = null;
        var found = new List<(Guid Obligation, Guid Instrument)>();
        if (searchAsOf is not null)
        {
            var filters = new SearchFilters(footprint, instrument, jurisdictions.Length == 0 ? null : JsonSerializer.SerializeToElement(jurisdictions), narrow.DutyType, null, narrow.Term ?? []);
            matches = await search.Obligations(caller, q, filters, asOf, ct);
            if (matches.Obligations.Count > 0)
            {
                var foundArgs = new SqlArgs();
                var rank = matches.Obligations.Select((id, n) => (id, n)).ToDictionary(x => x.id, x => x.n);
                found = (await Db.Rows($"""
                    SELECT o.id, o.instrument_id FROM obligation o JOIN instrument i ON i.id = o.instrument_id
                    WHERE o.id = ANY({foundArgs.P(matches.Obligations.ToArray())}) AND {string.Join(" AND ", await duties(foundArgs))}
                    """, foundArgs.Values, r => (r.GetGuid(0), r.GetGuid(1)), ct)).OrderBy(f => rank[f.Item1]).ToList();
            }
        }
        var ranked = found.Select(f => f.Instrument).Distinct().ToArray();
        var named = q is { Length: > 0 } ? Matching("i", args.P(q)) : "FALSE";
        if (q is { Length: > 0 }) where.Add(ranked.Length == 0 ? named : $"({named} OR i.id = ANY({args.P(ranked)}))");
        var from = $"FROM instrument i WHERE {string.Join(" AND ", where)}";
        var total = (await Db.Rows($"SELECT count(*)::int {from}", args.Values, r => r.GetInt32(0), ct))[0];
        var limit = args.P(page.Limit);
        var offset = args.P(page.Offset);
        var first = ranked.Length == 0 ? "" : $"array_position({args.P(ranked)}, i.id) NULLS LAST, ";
        var listed = await Db.Rows($"SELECT i.id, {named} {from} ORDER BY {first}i.stable_key LIMIT {limit} OFFSET {offset}", args.Values, r => (Id: r.GetGuid(0), Named: r.GetBoolean(1)), ct);
        var ids = listed.Select(l => l.Id).ToArray();

        var instruments = await Load(ids, ct);
        var order = reader.Order;
        var scopes = await core.InstrumentScopes(ids, ct);
        var termRefs = await core.Refs("taxonomy_term", scopes.Values.SelectMany(s => s.Values.SelectMany(t => t)).Select(t => t.Id), order, ct);
        var levelRefs = await core.Refs("instrument_level", instruments.Select(i => i.LevelId), order, ct);
        var jurisdictionRefs = await core.Refs("jurisdiction", instruments.Select(i => i.JurisdictionId), order, ct);
        var titles = await core.Texts("instrument_title", "instrument_id", ids, ct);
        var counts = await Counted(ids, duties, ct);
        var held = await ObligationCounts(ids, "all", reader, ct);
        var inScope = await ObligationCounts(ids, "in", reader, ct);
        (Dictionary<Guid, int> Undecided, Dictionary<Guid, int> OpenGaps)? register = reader.OverlayShown ? await RegisterCounts(ids, reader, ct) : null;
        var matched = matches is null ? null
            : await obligations.Rows(found.Where(f => ids.Contains(f.Instrument)).Select(f => f.Obligation).ToArray(), reader, asOf, ct);
        var rows = new List<InstrumentRow>();
        foreach (var (id, byName) in listed)
        {
            var i = instruments.Single(x => x.Id == id);
            var (_, outside) = await core.Verdict(scopes.GetValueOrDefault(i.Id, []), termRefs, order, ct);
            rows.Add(new InstrumentRow(i.Id, i.StableKey, core.ShortName(i.ShortName, i.OfficialRef), LibraryText.Localized(titles.GetValueOrDefault(i.Id, []), order),
                levelRefs[i.LevelId], i.Binding, jurisdictionRefs[i.JurisdictionId], i.Authority, termRefs[i.RegimeId], i.OfficialRef,
                LibraryCore.Date(i.InForceFrom, i.InForceFromPrecision), LibraryCore.Date(i.InForceTo, i.InForceToPrecision), i.ImplementsNote,
                counts.GetValueOrDefault(i.Id), outside.Count == 0, i.Private, i.LastVerifiedAt, i.SourceUrl,
                new InstrumentRowCounts(held.GetValueOrDefault(i.Id), inScope.GetValueOrDefault(i.Id),
                    register?.Undecided.GetValueOrDefault(i.Id), register?.OpenGaps.GetValueOrDefault(i.Id)),
                matched?.Where(m => m.Instrument.Id == i.Id).ToList(), matches is null ? null : byName));
        }
        return new InstrumentPage(rows, total, matches?.Complete);
    }

    /// <summary>The footprint view of an obligation <c>o</c> under its instrument <c>i</c>.</summary>
    private static string ObligationView(string footprint) => LibraryCore.ViewSql(footprint, reach => LibraryCore.ObligationScopeSql("o", "i", reach), "i");

    /// <summary>
    /// From the organisation's register, per instrument: the obligations in its scope nobody has decided yet, as
    /// GET /obligations with applicability under_assessment counts them, and the open or remediating gaps on those
    /// in its scope, as the home page counts them. Two queries for the whole page, never one per row.
    /// </summary>
    private async Task<(Dictionary<Guid, int> Undecided, Dictionary<Guid, int> OpenGaps)> RegisterCounts(Guid[] ids, LibraryReader reader, CancellationToken ct)
    {
        var undecided = await Counted(ids, args => Task.FromResult(new List<string>
        {
            ObligationView("in"), LibraryCore.ReachSql(reader, "o", LibraryCore.ObligationScopeSql("o", "i"), args),
            $"NOT EXISTS (SELECT 1 FROM tenant_obligation te WHERE te.obligation_id = o.id AND {ObligationLogic.AnswerSql} <> 'under_assessment')",
        }), ct);
        var gapArgs = new SqlArgs();
        var gaps = await Db.Rows($"""
            SELECT o.instrument_id, count(*)::int FROM gap g
            JOIN gap_status gs ON gs.id = g.status_id JOIN tenant_obligation te ON te.id = g.tenant_obligation_id
            JOIN obligation o ON o.id = te.obligation_id JOIN instrument i ON i.id = o.instrument_id
            WHERE o.instrument_id = ANY({gapArgs.P(ids)}) AND gs.kind = ANY({gapArgs.P(Home.RoadmapLogic.OpenGaps)})
              AND {ObligationView("in")} AND {LibraryCore.ReachSql(reader, "o", LibraryCore.ObligationScopeSql("o", "i"), gapArgs)}
            GROUP BY o.instrument_id
            """, gapArgs.Values, r => (r.GetGuid(0), r.GetInt32(1)), ct);
        return (undecided, gaps.ToDictionary(r => r.Item1, r => r.Item2));
    }

    /// <summary>The official reference, short name or a title in any language containing the phrase, ignoring case.</summary>
    private static string Matching(string i, string phrase) =>
        $"(strpos(lower({i}.official_ref), lower({phrase})) > 0 OR strpos(lower({i}.short_name), lower({phrase})) > 0 "
        + $"OR EXISTS (SELECT 1 FROM instrument_title mt WHERE mt.instrument_id = {i}.id AND strpos(lower(mt.text), lower({phrase})) > 0))";

    /// <summary>How many obligations of each instrument GET /obligations would list under the same footprint value and reader.</summary>
    private Task<Dictionary<Guid, int>> ObligationCounts(Guid[] ids, string footprint, LibraryReader reader, CancellationToken ct) =>
        Counted(ids, args => Task.FromResult(new List<string> { ObligationView(footprint), LibraryCore.ReachSql(reader, "o", LibraryCore.ObligationScopeSql("o", "i"), args) }), ct);

    /// <summary>How many obligations <c>o</c> of each instrument <c>i</c> meet the conditions, in one query.</summary>
    private async Task<Dictionary<Guid, int>> Counted(Guid[] ids, Func<SqlArgs, Task<List<string>>> conditions, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var args = new SqlArgs();
        var sql = $"""
            SELECT o.instrument_id, count(*)::int FROM obligation o JOIN instrument i ON i.id = o.instrument_id
            WHERE o.instrument_id = ANY({args.P(ids)}) AND {string.Join(" AND ", await conditions(args))}
            GROUP BY o.instrument_id
            """;
        return (await Db.Rows(sql, args.Values, r => (r.GetGuid(0), r.GetInt32(1)), ct)).ToDictionary(r => r.Item1, r => r.Item2);
    }

    // --- GET /instruments/{id} ---

    public async Task<InstrumentDetail> Get(string id, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var i = await Visible(reader, LibraryCore.ParseId(id, "instrument_id"), ct);
        var order = reader.Order;
        var titles = (await core.Texts("instrument_title", "instrument_id", [i.Id], ct)).GetValueOrDefault(i.Id, []);
        var summaries = (await core.Texts("instrument_summary", "instrument_id", [i.Id], ct)).GetValueOrDefault(i.Id, []);
        var (implements, implementedBy) = await Implementation(i, reader, ct);
        // The new duties for a shared instrument still waiting in the review queue; none are counted for a private one.
        var waiting = i.Private ? 0 : (await Db.Rows("""
            SELECT count(*)::int FROM proposal WHERE status = 'open' AND kind = 'new_obligation' AND NOT private AND payload ->> 'instrument' = $1
            """, r => r.GetInt32(0), ct, i.StableKey))[0];
        var all = await ObligationCounts([i.Id], "all", reader, ct);
        var inScope = await ObligationCounts([i.Id], "in", reader, ct);
        return new InstrumentDetail(
            i.Id, i.StableKey, core.ShortName(i.ShortName, i.OfficialRef), LibraryText.Localized(titles, order),
            (await core.Refs("instrument_level", [i.LevelId], order, ct))[i.LevelId], i.Binding,
            (await core.Refs("jurisdiction", [i.JurisdictionId], order, ct))[i.JurisdictionId], i.Authority,
            (await core.Refs("taxonomy_term", [i.RegimeId], order, ct))[i.RegimeId], i.OfficialRef, i.EliUri,
            LibraryCore.Date(i.InForceFrom, i.InForceFromPrecision), LibraryCore.Date(i.InForceTo, i.InForceToPrecision), i.ImplementsNote,
            i.SourceUrl, i.LastVerifiedAt, i.VerifiedBy, i.Private, await Lineage(i.Id, reader, ct),
            LibraryText.Localized(summaries, order), titles.Select(LibraryText.Of).ToList(), summaries.Select(LibraryText.Of).ToList(),
            implements, implementedBy,
            new InstrumentObligationCounts(all.GetValueOrDefault(i.Id), inScope.GetValueOrDefault(i.Id), waiting));
    }

    /// <summary>Both directions of an instrument's relations, to instruments the reader may open only (INV-01, INV-07).</summary>
    private async Task<List<InstrumentLineageRef>> Lineage(Guid id, LibraryReader reader, CancellationToken ct)
    {
        var lineage = new List<(Guid Type, string Direction, ObligationInstrumentRef Other, string Note, string FromRef, string ToRef)>();
        foreach (var (direction, mine, other) in new[] { ("outgoing", "from_instrument_id", "to_instrument_id"), ("incoming", "to_instrument_id", "from_instrument_id") })
        {
            var args = new SqlArgs();
            var sql = $"""
                SELECT r.relation_type_id, x.id, x.stable_key, x.short_name, x.official_ref, r.note, r.from_ref, r.to_ref
                FROM instrument_relation r JOIN instrument x ON x.id = r.{other}
                WHERE r.{mine} = {args.P(id)} AND r.{other} IN ({LibraryCore.ReadableInstrumentsSql(reader, args)})
                ORDER BY x.stable_key
                """;
            lineage.AddRange(await Db.Rows(sql, args.Values, r => (r.GetGuid(0), direction,
                new ObligationInstrumentRef(r.GetGuid(1), r.GetString(2), core.ShortName(r.GetString(3), r.GetString(4))), r.GetString(5), r.GetString(6), r.GetString(7)), ct));
        }
        var types = await core.Refs("relation_type", lineage.Select(l => l.Type), reader.Order, ct);
        return lineage.Select(l => new InstrumentLineageRef(types[l.Type], l.Direction, l.Other, l.Note, l.FromRef, l.ToRef)).ToList();
    }

    /// <summary>
    /// What this instrument implements and what implements it (INV-09), read from implementsNote by
    /// official number both ways among the instruments the reader may open, each with the duties under it.
    /// </summary>
    private async Task<(List<InstrumentLinkRef>, List<InstrumentLinkRef>)> Implementation(Inst instrument, LibraryReader reader, CancellationToken ct)
    {
        var own = LibraryText.Numbers(instrument.OfficialRef);
        var named = LibraryText.Numbers(instrument.ImplementsNote);
        if (own.Count == 0 && named.Count == 0) return ([], []);
        var args = new SqlArgs();
        var sql = $"""
            SELECT i.id, i.stable_key, i.short_name, i.official_ref, i.implements_note, i.jurisdiction_id, j.sort_order
            FROM instrument i JOIN jurisdiction j ON j.id = i.jurisdiction_id
            WHERE i.id <> {args.P(instrument.Id)} AND i.id IN ({LibraryCore.ReadableInstrumentsSql(reader, args)})
              AND (EXISTS (SELECT 1 FROM unnest({args.P(named.ToArray())}::text[]) n WHERE strpos(i.official_ref, n) > 0)
                OR EXISTS (SELECT 1 FROM unnest({args.P(own.ToArray())}::text[]) n WHERE strpos(i.implements_note, n) > 0))
            ORDER BY i.stable_key
            """;
        var candidates = await Db.Rows(sql, args.Values, r => (Id: r.GetGuid(0), Key: r.GetString(1), ShortName: r.GetString(2), OfficialRef: r.GetString(3),
            Note: r.GetString(4), Jurisdiction: r.GetGuid(5), Sort: r.GetInt32(6)), ct);
        var implements = candidates.Where(c => LibraryText.Numbers(c.OfficialRef).Overlaps(named)).ToList();
        var implementedBy = candidates.Where(c => LibraryText.Numbers(c.Note).Overlaps(own)).ToList();
        var linked = implements.Concat(implementedBy).Select(c => c.Id).Distinct().ToArray();
        var held = await ObligationCounts(linked, "all", reader, ct);
        var inScope = await ObligationCounts(linked, "in", reader, ct);
        var jurisdictions = await core.Refs("jurisdiction", candidates.Select(c => c.Jurisdiction), reader.Order, ct);
        List<InstrumentLinkRef> Links(IEnumerable<(Guid Id, string Key, string ShortName, string OfficialRef, string Note, Guid Jurisdiction, int Sort)> rows) => rows
            .OrderBy(c => c.Sort).ThenBy(c => c.ShortName.ToLowerInvariant(), StringComparer.Ordinal)
            .Select(c => new InstrumentLinkRef(c.Id, c.Key, core.ShortName(c.ShortName, c.OfficialRef), jurisdictions[c.Jurisdiction],
                new InstrumentLinkObligationCounts(held.GetValueOrDefault(c.Id), inScope.GetValueOrDefault(c.Id)))).ToList();
        return (Links(implements), Links(implementedBy));
    }

    // --- GET /instruments/{id}/provisions ---

    /// <summary>
    /// The verbatim provision tree of one instrument (INV-02), every table read once for the
    /// whole tree. asOf decides only which version each node names as in force; every version stays listed.
    /// </summary>
    public async Task<List<ProvisionNode>> Tree(string id, string? asOfText, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var instrumentId = LibraryCore.ParseId(id, "instrument_id");
        var asOf = ObligationLogic.AsOf(asOfText) ?? reader.Today;
        var instrument = await Visible(reader, instrumentId, ct);
        var order = reader.Order;
        var provisions = await Db.Rows("""
            SELECT id, stable_key, kind_id, ref_label, heading, path, parent_id FROM provision WHERE instrument_id = $1 ORDER BY sort_order, stable_key
            """, r => (Id: r.GetGuid(0), Key: r.GetString(1), Kind: r.GetGuid(2), Ref: r.GetString(3), Heading: r.GetString(4), Path: r.GetString(5), Parent: r.Get<Guid?>(6)), ct, instrument.Id);
        var ids = provisions.Select(p => p.Id).ToArray();
        var kinds = await core.Refs("provision_kind", provisions.Select(p => p.Kind), order, ct);
        var versions = await ProvisionVersions(Db, ids, ct);
        var texts = await core.Texts("provision_text", "version_id", versions.Select(v => v.Id).ToArray(), ct);
        var args = new SqlArgs();
        var citing = await Db.Rows($"""
            SELECT op.provision_id, o.id, o.ref_label FROM obligation_provision op JOIN obligation o ON o.id = op.obligation_id
            WHERE op.provision_id = ANY({args.P(ids)}) AND o.id IN ({LibraryCore.ReadableObligationsSql(reader, args)})
            ORDER BY o.stable_key
            """, args.Values, r => (Provision: r.GetGuid(0), Obligation: r.GetGuid(1), Ref: r.GetString(2)), ct);
        var titles = await core.Texts("obligation_title", "obligation_id", citing.Select(c => c.Obligation).Distinct().ToArray(), ct);

        ProvisionNode Node((Guid Id, string Key, Guid Kind, string Ref, string Heading, string Path, Guid? Parent) p)
        {
            var own = versions.Where(v => v.ProvisionId == p.Id).ToList();
            return new ProvisionNode(p.Id, p.Key, kinds[p.Kind], p.Ref, p.Heading, p.Path,
                provisions.Where(c => c.Parent == p.Id).Select(Node).ToList(),
                VersionRows(own, texts, order), LibraryText.InForce(own, asOf)?.VersionNumber,
                citing.Where(c => c.Provision == p.Id).Select(c => new ProvisionCitedObligation(c.Obligation, LibraryText.Localized(titles.GetValueOrDefault(c.Obligation, []), order), c.Ref)).ToList());
        }

        return provisions.Where(p => p.Parent is null).Select(Node).ToList();
    }

    /// <summary>A provision's versions with the end derived as for an obligation, its transitional note, the text picked for the reader and every language it holds (D-142).</summary>
    private static List<ProvisionVersionRow> VersionRows(List<ProvisionVersionData> versions, Dictionary<Guid, List<TextRow>> texts, IReadOnlyList<string> order) =>
        versions.Select((v, index) =>
        {
            var next = index + 1 < versions.Count ? versions[index + 1] : null;
            var ends = next?.EffectiveFrom is { } from && (v.EffectiveFrom is null || from > v.EffectiveFrom) ? new PartialDate(from.AddDays(-1), next.Precision) : null;
            var held = texts.GetValueOrDefault(v.Id, []);
            return new ProvisionVersionRow(v.VersionNumber, LibraryCore.Date(v.EffectiveFrom, v.Precision), ends, v.TransitionalNote,
                LibraryText.Localized(LibraryText.LawRead(held), order), LibraryText.LawTexts(held));
        }).ToList();

    public static Task<List<ProvisionVersionData>> ProvisionVersions(AppDb db, Guid[] provisionIds, CancellationToken ct) => db.Rows("""
        SELECT id, provision_id, version_number, effective_from, effective_from_precision, transitional_note
        FROM provision_version WHERE provision_id = ANY($1) ORDER BY version_number
        """, r => new ProvisionVersionData(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.Get<DateOnly?>(3), r.GetString(4), r.GetString(5)), ct, provisionIds);

    // --- GET /provisions/{id}/diff ---

    public async Task<VersionDiff> Diff(string id, int? fromVersion, int? toVersion, string? lang, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var provisionId = LibraryCore.ParseId(id, "provision_id");
        ObligationLogic.CheckDiffQuery(fromVersion, toVersion, lang);
        var args = new SqlArgs();
        var found = await Db.Rows($"SELECT p.id FROM provision p WHERE p.id = {args.P(provisionId)} AND p.instrument_id IN ({LibraryCore.ReadableInstrumentsSql(reader, args)})",
            args.Values, r => r.GetGuid(0), ct);
        if (found.Count == 0) throw Problems.NotFound(LibraryCore.NotFound);
        var versions = await ProvisionVersions(Db, [provisionId], ct);
        if (versions.Count < 2 && (fromVersion is null || toVersion is null))
            throw Problems.Invalid("from", "too_few_versions", "There are not two versions of this provision to compare.");
        ProvisionVersionData Numbered(int number) =>
            versions.FirstOrDefault(v => v.VersionNumber == number) ?? throw Problems.Of("unknown_key", $"This provision has no version {number}.");
        var older = fromVersion is { } f ? Numbered(f) : versions[^2];
        var newer = toVersion is { } t ? Numbered(t) : versions[^1];
        var texts = await core.Texts("provision_text", "version_id", [older.Id, newer.Id], ct);
        var compared = LibraryText.VersionDiff(LibraryText.LawRead(texts.GetValueOrDefault(older.Id, [])), LibraryText.LawRead(texts.GetValueOrDefault(newer.Id, [])),
                           reader.Order, lang, core.Limits)
                       ?? throw Problems.Invalid("lang", "no_common_language", "These two versions have no language in common, so there is nothing to compare.");
        // A provision's text version records no approval of its own, so it carries no confirmation.
        return new VersionDiff(older.VersionNumber, newer.VersionNumber, LibraryCore.Date(older.EffectiveFrom, older.Precision),
            LibraryCore.Date(newer.EffectiveFrom, newer.Precision), null, null, compared.Language, compared.IsMachine, compared.Segments);
    }

    // --- GET /authorities and GET /reference/languages ---

    /// <summary>Every issuing authority, ordered by key's characters (a database collation would order hyphens differently).</summary>
    public async Task<List<LibraryAuthority>> Authorities(CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var rows = await Db.Authorities.Select(a => new { a.Id, a.Key, a.ShortName, a.Name, a.JurisdictionId, a.Url }).ToListAsync(ct);
        var jurisdictions = await core.Refs("jurisdiction", rows.Select(r => r.JurisdictionId), reader.Order, ct);
        return rows.OrderBy(r => r.Key, StringComparer.Ordinal)
            .Select(r => new LibraryAuthority(r.Id, r.Key, r.ShortName, r.Name, jurisdictions[r.JurisdictionId], r.Url)).ToList();
    }

    /// <summary>Every active content language as key, null kind and its own name, in key order (I18N-01).</summary>
    public Task<List<VocabRef>> Languages(CancellationToken ct) =>
        Db.Languages.Where(l => l.Active).OrderBy(l => l.Key).Select(l => new VocabRef(l.Key, null, l.Name)).ToListAsync(ct);

    // --- Shared pieces ---

    private async Task<Inst> Visible(LibraryReader reader, Guid id, CancellationToken ct)
    {
        var args = new SqlArgs();
        var found = await Db.Rows($"SELECT i.id FROM instrument i WHERE i.id = {args.P(id)} AND {LibraryCore.ReachSql(reader, "i", LibraryCore.InstrumentScopeSql("i"), args)}",
            args.Values, r => r.GetGuid(0), ct);
        if (found.Count == 0) throw Problems.NotFound(LibraryCore.NotFound);
        return (await Load([id], ct))[0];
    }

    private Task<List<Inst>> Load(Guid[] ids, CancellationToken ct) => Db.Rows("""
        SELECT i.id, i.stable_key, i.short_name, i.official_ref, i.eli_uri, i.source_url, i.binding,
               i.in_force_from, i.in_force_from_precision, i.in_force_to, i.in_force_to_precision, i.implements_note,
               i.last_verified_at, u.id, u.name, i.private, i.level_id, i.jurisdiction_id, i.regime_id,
               a.key, a.name, a.short_name, a.url
        FROM instrument i LEFT JOIN app_user u ON u.id = i.verified_by_id LEFT JOIN authority a ON a.id = i.authority_id
        WHERE i.id = ANY($1)
        """, r => new Inst(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetBoolean(6),
        r.Get<DateOnly?>(7), r.GetString(8), r.Get<DateOnly?>(9), r.GetString(10), r.GetString(11), r.Get<DateTime?>(12),
        r.IsDBNull(13) ? null : new NamedRef(r.GetGuid(13), r.GetString(14)), r.GetBoolean(15), r.GetGuid(16), r.GetGuid(17), r.GetGuid(18),
        r.IsDBNull(19) ? null : new InstrumentAuthorityRef(r.GetString(19), r.GetString(20), r.GetString(21), r.GetString(22))), ct, ids);
}
