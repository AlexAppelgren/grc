using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

// What a proposal is checked against (PRO-01, INV-01 to INV-09, FP-S12, D-35): the library as it
// is now, read when the proposal is made, again over a reviewer's correction and again when it is
// applied, so nothing unappliable waits in the queue and nothing stale is written. Every refusal
// carries Django's code and sentence.

/// <summary>A shared record's titles and summaries per language, as the translation door reads them (D-129).</summary>
internal sealed record RecordTexts(
    string Target, Guid Id, string Key, string ShortName, string SourceUrl, int? Version,
    Dictionary<string, string> Titles, string TitleOriginal, Dictionary<string, string> Summaries, string SummaryOriginal);

internal sealed class ProposalChecks(AppDb db, ProposalsSettings settings, TimeProvider clock)
{
    public const string MirroredRefusal =
        "Those terms mirror the markets the platform covers and follow them on every deploy: none is " +
        "added or renamed through a proposal, and a record is never tagged with one. A record's " +
        "market comes from its instrument or its authority.";

    public const string PrivateProvisions = "An instrument of your organisation's own holds no provisions: propose its duties as obligations.";

    private static readonly string[] Precisions = ["day", "month", "quarter", "year"];
    private DateOnly? today;

    public AppDb Db => db;
    public ProposalsSettings Settings => settings;

    /// <summary>Today in the organisation's time zone: the date a version in force is read on.</summary>
    public async Task<DateOnly> Today(CancellationToken ct)
    {
        if (today is { } known) return known;
        var zone = await db.Organisations.Select(o => o.Timezone).SingleOrDefaultAsync(ct) ?? "Europe/Stockholm";
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(zone));
        today = DateOnly.FromDateTime(local.DateTime);
        return today.Value;
    }

    // --- Library reads ---

    /// <summary>The active terms `dimension:key`, or 422 naming every one that is not a term. Never handed an empty list.</summary>
    public async Task<List<TaxonomyTerm>> TermsOf(IReadOnlyCollection<string> refs, CancellationToken ct)
    {
        var pairs = new List<(string Dimension, string Key)>();
        foreach (var reference in refs)
        {
            var colon = reference.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
                throw Problems.Of("validation_error", $"'{reference}' is not a term. Write it as dimension:key, for example service_type:advice.");
            pairs.Add((reference[..colon], reference[(colon + 1)..]));
        }
        var keys = pairs.Select(p => p.Key).Distinct().ToList();
        var candidates = await db.TaxonomyTerms.Include(t => t.Dimension)
            .Where(t => keys.Contains(t.Key) && t.Active && t.Dimension.Active).ToListAsync(ct);
        var found = candidates.Where(t => refs.Contains($"{t.Dimension.Key}:{t.Key}"))
            .GroupBy(t => $"{t.Dimension.Key}:{t.Key}").ToDictionary(g => g.Key, g => g.First());
        var unknown = refs.Where(r => !found.ContainsKey(r)).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key", $"Not a term: {string.Join(", ", unknown)}. GET /taxonomy/terms lists the terms of every dimension.");
        return [.. found.Values];
    }

    /// <summary>The shared obligation while it is active, with its instrument and level, or 422 `unknown_key` (PRO-01, INV-07).</summary>
    public async Task<Obligation> ActiveObligation(Guid id, CancellationToken ct)
    {
        var obligation = await db.Obligations.Include(o => o.Instrument).ThenInclude(i => i.Level)
                             .FirstOrDefaultAsync(o => o.Id == id && !o.Private, ct)
                         ?? throw Problems.Of("unknown_key", "That obligation is not here.");
        if (obligation.Status != "active")
            throw Problems.Of("unknown_key", "That obligation is retired: propose a change to one that is in force.");
        return obligation;
    }

    public async Task<Instrument> ActiveInstrument(string key, CancellationToken ct)
    {
        var instrument = await db.Instruments.Include(i => i.Level).Include(i => i.Jurisdiction).ThenInclude(j => j.DefaultLanguage)
                             .FirstOrDefaultAsync(i => i.StableKey == key, ct)
                         ?? throw Problems.Of("unknown_key", $"'{key}' is not an instrument the library holds.");
        if (instrument.Status != "active")
            throw Problems.Of("unknown_key", $"'{key}' is retired: propose the duty under an instrument in force.");
        return instrument;
    }

    public async Task<Provision> ActiveProvision(Guid id, CancellationToken ct)
    {
        var provision = await db.Provisions.Include(p => p.Instrument).ThenInclude(i => i.Level)
                            .Include(p => p.Instrument).ThenInclude(i => i.Jurisdiction).ThenInclude(j => j.DefaultLanguage)
                            .FirstOrDefaultAsync(p => p.Id == id && !p.Instrument.Private, ct)
                        ?? throw Problems.Of("unknown_key", "That provision is not here.");
        if (provision.Status != "active")
            throw Problems.Of("unknown_key", "That provision is retired: propose a change to one that is in force.");
        return provision;
    }

    public async Task<bool> StableKeyTaken(string subject, string key, CancellationToken ct)
    {
        var taken = subject switch
        {
            "instrument" => db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM instrument WHERE lower(stable_key) = lower({key})"),
            "provision" => db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM provision WHERE lower(stable_key) = lower({key})"),
            _ => db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM obligation WHERE lower(stable_key) = lower({key})"),
        };
        return (await taken.ToListAsync(ct))[0] > 0;
    }

    public async Task<Authority> AuthorityOf(string key, CancellationToken ct) =>
        await db.Authorities.FirstOrDefaultAsync(a => a.Key == key, ct)
        ?? throw Problems.Of("unknown_key", $"'{key}' is not an authority the library holds.");

    public async Task<(InstrumentLevel Level, Jurisdiction Jurisdiction, Authority? Authority)> InstrumentRefs(
        string level, string jurisdiction, string? authority, CancellationToken ct)
    {
        Authority? found = null;
        if (!string.IsNullOrEmpty(authority)) found = await AuthorityOf(authority, ct);
        var levelRow = await db.InstrumentLevels.FirstOrDefaultAsync(l => l.Key == level && l.Active, ct)
                       ?? throw Problems.Of("unknown_key", $"'{level}' is not an instrument level the library holds.");
        var jurisdictionRow = await db.Jurisdictions.FirstOrDefaultAsync(j => j.Key == jurisdiction && j.Active, ct)
                              ?? throw Problems.Of("unknown_key", $"'{jurisdiction}' is not a jurisdiction the library holds.");
        return (levelRow, jurisdictionRow, found);
    }

    public async Task<DutyType> LiveDutyType(string key, CancellationToken ct) =>
        await db.DutyTypes.FirstOrDefaultAsync(d => d.Key == key && d.Active, ct)
        ?? throw Problems.Of("unknown_key", $"'{key}' is not a duty type the library holds.");

    public async Task<ProvisionKind> LiveProvisionKind(string key, CancellationToken ct) =>
        await db.ProvisionKinds.FirstOrDefaultAsync(k => k.Key == key && k.Active, ct)
        ?? throw Problems.Of("unknown_key", $"'{key}' is not a provision kind the library holds.");

    public async Task<HashSet<string>> UnknownProvisionKeys(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        if (keys.Count == 0) return [];
        var found = await db.Provisions.Where(p => keys.Contains(p.StableKey)).Select(p => p.StableKey).ToListAsync(ct);
        return [.. keys.Where(k => !found.Contains(k))];
    }

    public async Task<HashSet<string>> KnownLanguages(CancellationToken ct) =>
        [.. await db.Languages.Where(l => l.Active).Select(l => l.Key).ToListAsync(ct)];

    /// <summary>Labels keyed by a live content language (I18N-01), blanks dropped, each at most `maxChars`.</summary>
    public async Task<Dictionary<string, string>> ValidatedLabels(Dictionary<string, string> labels, int? maxChars, CancellationToken ct)
    {
        var cleaned = labels.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToDictionary(l => l.Key, l => l.Value.Trim());
        if (cleaned.Count == 0) throw Problems.Of("validation_error", "Give the value a label in at least one language.");
        var tooLong = cleaned.Where(l => maxChars is not null && l.Value.Length > maxChars).Select(l => l.Key).Order(StringComparer.Ordinal).ToList();
        if (tooLong.Count > 0)
            throw Problems.Of("validation_error", $"labels.{tooLong[0]}: a label is at most {maxChars} characters; shorten it.");
        var known = await KnownLanguages(ct);
        var unknown = cleaned.Keys.Where(k => !known.Contains(k)).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key",
                $"{string.Join(", ", unknown)} is not a content language. Valid languages: {string.Join(", ", known.Order(StringComparer.Ordinal))}.");
        return cleaned;
    }

    /// <summary>422 `jurisdiction_term_mirrored` when any of these dimensions holds a term mirroring a jurisdiction (FP-04, FP-S12).</summary>
    public async Task RefuseMirrored(IEnumerable<Guid> dimensionIds, CancellationToken ct)
    {
        var wanted = dimensionIds.Distinct().ToList();
        if (wanted.Count > 0 && await db.TaxonomyTerms.AnyAsync(t => wanted.Contains(t.DimensionId) && t.JurisdictionId != null, ct))
            throw Problems.Of("jurisdiction_term_mirrored", MirroredRefusal);
    }

    public async Task<TermDimension> DimensionByKey(string key, CancellationToken ct)
    {
        var dimension = await db.TermDimensions.Where(d => d.Key == key && d.Active).OrderBy(d => d.SortOrder).ThenBy(d => d.Key).FirstOrDefaultAsync(ct);
        if (dimension is not null) return dimension;
        var valid = await db.TermDimensions.Where(d => d.Active).OrderBy(d => d.SortOrder).ThenBy(d => d.Key).Select(d => d.Key).ToListAsync(ct);
        throw Problems.Of("unknown_key", $"'{key}' is not a taxonomy dimension. Valid dimensions: {string.Join(", ", valid)}.");
    }

    /// <summary>One active shared instrument or obligation with its texts, or null: a retired record, the
    /// organisation's own and one nobody holds are not translated.</summary>
    public async Task<RecordTexts?> FindRecordTexts(string target, string? key, Guid? id, CancellationToken ct) =>
        (await TranslatableRecords(target, key, id, ct)).FirstOrDefault();

    /// <summary>Every active shared instrument and obligation with its texts, instruments first, in a few
    /// queries per kind; or the one `target` named by `key` or `id`. The organisation's own record is never
    /// one: it is never a model input (INV-07, D-57).</summary>
    public async Task<List<RecordTexts>> TranslatableRecords(string? target, string? key, Guid? id, CancellationToken ct)
    {
        static (Dictionary<string, string> Texts, string Original) Read<T>(IEnumerable<T> rows, Func<T, string> language, Func<T, string> text, Func<T, bool> original)
        {
            var list = rows.ToList();
            return (list.ToDictionary(language, text), list.Where(original).Select(language).FirstOrDefault() ?? "");
        }
        var found = new List<RecordTexts>();
        if (target is null or "instrument")
        {
            var instruments = db.Instruments.Where(i => !i.Private && i.Status == "active")
                .Where(i => key == null || i.StableKey == key).Where(i => id == null || i.Id == id);
            var titles = (await db.InstrumentTitles.Where(t => instruments.Any(i => i.Id == t.InstrumentId)).ToListAsync(ct)).ToLookup(t => t.InstrumentId);
            var summaries = (await db.InstrumentSummaries.Where(t => instruments.Any(i => i.Id == t.InstrumentId)).ToListAsync(ct)).ToLookup(t => t.InstrumentId);
            foreach (var i in await instruments.OrderBy(i => i.StableKey).Select(i => new { i.Id, i.StableKey, i.ShortName, i.SourceUrl }).ToListAsync(ct))
            {
                var (titled, titleOriginal) = Read(titles[i.Id], t => t.LanguageId, t => t.Text, t => t.IsOriginal);
                var (summarised, summaryOriginal) = Read(summaries[i.Id], t => t.LanguageId, t => t.Text, t => t.IsOriginal);
                found.Add(new RecordTexts("instrument", i.Id, i.StableKey, i.ShortName, i.SourceUrl, null, titled, titleOriginal, summarised, summaryOriginal));
            }
        }
        if (target is null or "obligation")
        {
            var obligations = db.Obligations.Where(o => !o.Private && !o.Instrument.Private && o.Status == "active")
                .Where(o => key == null || o.StableKey == key).Where(o => id == null || o.Id == id);
            var titles = (await db.ObligationTitles.Where(t => obligations.Any(o => o.Id == t.ObligationId)).ToListAsync(ct)).ToLookup(t => t.ObligationId);
            var today = await Today(ct);
            var current = (await db.ObligationVersions.Where(v => obligations.Any(o => o.Id == v.ObligationId)).ToListAsync(ct))
                .GroupBy(v => v.ObligationId).ToDictionary(g => g.Key, g => InForce(g, today));
            var versionIds = current.Values.Where(v => v is not null).Select(v => v!.Id).ToList();
            var summaries = (await db.ObligationSummaries.Where(s => versionIds.Contains(s.VersionId)).ToListAsync(ct)).ToLookup(s => s.VersionId);
            foreach (var o in await obligations.OrderBy(o => o.StableKey).Select(o => new { o.Id, o.StableKey, o.Instrument.ShortName, o.SourceUrl }).ToListAsync(ct))
            {
                var version = current.GetValueOrDefault(o.Id);
                var (titled, titleOriginal) = Read(titles[o.Id], t => t.LanguageId, t => t.Text, t => t.IsOriginal);
                var (summarised, summaryOriginal) = Read(version is null ? [] : summaries[version.Id], s => s.LanguageId, s => s.Text, s => s.IsOriginal);
                found.Add(new RecordTexts("obligation", o.Id, o.StableKey, o.ShortName, o.SourceUrl, version?.VersionNumber, titled, titleOriginal, summarised, summaryOriginal));
            }
        }
        return found;
    }

    /// <summary>The version in force on a date: the latest `effective_from` on or before it, a null meaning since always, the later number winning a tie.</summary>
    public static ObligationVersion? InForce(IEnumerable<ObligationVersion> versions, DateOnly on) =>
        versions.Where(v => v.EffectiveFrom is null || v.EffectiveFrom <= on)
            .OrderByDescending(v => v.EffectiveFrom ?? DateOnly.MinValue).ThenByDescending(v => v.VersionNumber).FirstOrDefault();

    /// <summary>Each obligation's own scope as `dimension:key` to the term's id.</summary>
    public async Task<Dictionary<Guid, Dictionary<string, Guid>>> ObligationScopeTerms(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var links = await db.ObligationTerms.Where(l => ids.Contains(l.ObligationId))
            .Select(l => new { l.ObligationId, l.TermId, Dimension = l.Term.Dimension.Key, l.Term.Key }).ToListAsync(ct);
        return links.GroupBy(l => l.ObligationId)
            .ToDictionary(g => g.Key, g => g.ToDictionary(l => $"{l.Dimension}:{l.Key}", l => l.TermId));
    }

    /// <summary>One obligation's own scope terms as `dimension:key`, in the order a reader sees them.</summary>
    public async Task<List<string>> ScopeRefs(Guid obligationId, CancellationToken ct) =>
        await db.ObligationTerms.Where(l => l.ObligationId == obligationId)
            .OrderBy(l => l.Term.SortOrder).ThenBy(l => l.Term.Key).ThenBy(l => l.Id)
            .Select(l => l.Term.Dimension.Key + ":" + l.Term.Key).ToListAsync(ct);

    public async Task<HashSet<Guid>> OptInTerms(IReadOnlyCollection<Guid> termIds, CancellationToken ct)
    {
        if (termIds.Count == 0) return [];
        return [.. await db.TaxonomyTerms.Where(t => termIds.Contains(t.Id) && t.Dimension.Kind == "opt_in").Select(t => t.Id).ToListAsync(ct)];
    }

    // --- Validation of a kind's payload (PRO-01) ---

    public static string ValidatedKind(string kind)
    {
        var valid = Kinds.Order.Where(Kinds.All.ContainsKey).ToList();
        if (!valid.Contains(kind))
            throw Problems.Of("unknown_key", $"'{kind}' is not a proposal kind. Valid kinds: {string.Join(", ", valid)}.");
        return kind;
    }

    public Payload Parse(string kind, string json) => PayloadJson.Parse(Kinds.All[kind].Payload, json, settings);

    /// <summary>The payload as its kind's named schema, checked as the vocabulary routes check it and
    /// against the library as it is now. `isPrivate` is the zone the proposal files into (INV-07).</summary>
    public async Task<Payload> ValidatedPayload(string kind, string json, bool isPrivate, CancellationToken ct)
    {
        var payload = Parse(kind, json);
        await ValidateTarget(kind, payload, isPrivate, ct);
        return payload;
    }

    private async Task ValidateTarget(string kind, Payload payload, bool isPrivate, CancellationToken ct)
    {
        if (Kinds.All[kind].Family == "vocabulary")
        {
            var name = payload switch
            {
                VocabularyCreatePayload p => p.List,
                VocabularyRelabelPayload p => p.List,
                VocabularyRetirePayload p => p.List,
                VocabularyMergePayload p => p.List,
                _ => "",
            };
            var list = VocabularyLists.Find(name)
                       ?? throw Problems.Of("unknown_key",
                           $"'{name}' is not a library list a proposal can change. Valid lists: {string.Join(", ", VocabularyLists.All.Select(l => l.Name).Order(StringComparer.Ordinal))}.");
            var keys = payload switch
            {
                VocabularyMergePayload m => new[] { m.Key, m.Into },
                VocabularyCreatePayload c => [c.Key, ""],
                VocabularyRelabelPayload r => [r.Key, ""],
                VocabularyRetirePayload r => [r.Key, ""],
                _ => [],
            };
            await RefuseVocabularyChange(list, kind, keys, ct);
            if (payload is VocabularyCreatePayload create) list.CheckKind(create.Kind);
            if (payload is VocabularyMergePayload merge) await VocabularyLists.MergePair(db, list, merge.Key, merge.Into, false, ct);
            if (payload is VocabularyCreatePayload { Extra.Count: > 0 } withExtra) withExtra.Extra = await ExtraPayload(list, name, withExtra.Extra, ct);
            if (payload is VocabularyRelabelPayload { Extra.Count: > 0 } relabelExtra) relabelExtra.Extra = await ExtraPayload(list, name, relabelExtra.Extra, ct);
        }
        else if (payload is ObligationVersionPayload version) await ValidateObligationVersion(version, ct);
        else if (payload is InstrumentPayload instrument) await ValidatedInstrument(instrument, ct);
        else if (payload is ObligationPayload obligation) await ValidatedObligation(obligation, isPrivate, ct);
        else if (payload is ProvisionPayload provision) await ValidatedProvision(provision, ct);
        else if (payload is InstrumentSummaryPayload summary) await ValidatedInstrumentSummary(summary, ct);
        else if (payload is TranslationsPayload translations) await ValidatedTranslations(translations, ct);
        else if (payload is ProvisionVersionPayload text) await ValidateTextPayload(text, ct);
        else if (payload is RecurringDutyPayload duty) await ValidatedRecurringDuty(duty, ct);
        else if (payload is ControlPayload control) await ValidatedControl(control, isPrivate, ct);
        else
        {
            var dimension = payload switch { TermCreatePayload t => t.Dimension, TermUpdatePayload t => t.Dimension, _ => "" };
            await RefuseMirrored([(await DimensionByKey(dimension, ct)).Id], ct);
        }
        if (payload is VocabularyCreatePayload or TermCreatePayload)
        {
            var named = (INamedPayload)payload;
            named.Labels = await ValidatedLabels(named.Labels, 200, ct);
        }
        else if (payload is INamedPayload { Labels.Count: > 0 } relabel)
            relabel.Labels = await ValidatedLabels(relabel.Labels, 200, ct);
        if (Kinds.All[kind].Named && payload is INamedPayload keyed && !TextRules.IsOwnKey(keyed.Key))
            throw Problems.Of("validation_error", $"'{keyed.Key}' is not a key: use lowercase letters, digits and underscores.");
    }

    /// <summary>A list of fixed keys (the jurisdictions, D-94) takes no new value and no merge; the
    /// dimension whose terms mirror the jurisdictions is never changed (FP-04, H28).</summary>
    public async Task RefuseVocabularyChange(VocabularyList list, string kind, IEnumerable<string> keys, CancellationToken ct)
    {
        if (list.FixedKeys && kind is Kinds.VocabularyCreate or Kinds.VocabularyMerge)
            throw Problems.Of("validation_error",
                $"The keys of '{list.Name}' are fixed: a proposal relabels, retires or restores a value, and never adds one or merges one away.");
        if (list.Name == "term_dimension")
        {
            var wanted = keys.Where(k => k.Length > 0).ToList();
            await RefuseMirrored(await db.TermDimensions.Where(d => wanted.Contains(d.Key)).Select(d => d.Id).ToListAsync(ct), ct);
        }
    }

    private async Task<Dictionary<string, JsonNode?>> ExtraPayload(VocabularyList list, string name, Dictionary<string, JsonNode?> extra, CancellationToken ct)
    {
        var unknown = extra.Keys.Where(k => list.Extra.All(e => e.Camel != k && e.Column != k)).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            var named = list.Extra.Count == 0 ? "none" : string.Join(", ", list.Extra.Select(e => e.Camel));
            throw Problems.Of("validation_error", $"{string.Join(", ", unknown)} is not a column of '{name}'. Valid columns: {named}.");
        }
        var cleaned = await VocabularyLists.ExtraColumns(db, list, extra, ct);
        return cleaned.ToDictionary(c => c.Key.Camel, c => c.Value.Shown);
    }

    private async Task<List<TaxonomyTerm>> ValidateObligationPayload(
        Dictionary<string, string> summaries, string originalLanguage, string precision, List<string>? terms, Action<Dictionary<string, string>> setSummaries,
        Action<List<string>> setTerms, CancellationToken ct)
    {
        var cleaned = Capped(await ValidatedLabels(summaries, null, ct), "summary");
        setSummaries(cleaned);
        WrittenIn(originalLanguage, cleaned, "summary");
        ValidatedPrecision(precision);
        if (terms is null || terms.Count == 0) return [];
        var distinct = terms.Distinct().ToList();
        setTerms(distinct);
        var resolved = await TermsOf(distinct, ct);
        await RefuseMirrored(resolved.Select(t => t.DimensionId), ct);
        return resolved;
    }

    private async Task ValidateObligationVersion(ObligationVersionPayload payload, CancellationToken ct)
    {
        await ValidateObligationPayload(payload.Summaries, payload.OriginalLanguage, payload.EffectiveFromPrecision, payload.Terms,
            s => payload.Summaries = s, t => payload.Terms = t, ct);
        if (payload.Titles is not null)
        {
            payload.Titles = await ValidatedLabels(payload.Titles, null, ct);
            WrittenIn(payload.OriginalLanguage, payload.Titles, "title");
        }
        if (payload.RefLabel is not null)
        {
            payload.RefLabel = payload.RefLabel.Trim();
            if (payload.RefLabel.Length == 0)
                throw Problems.Of("validation_error", "refLabel is the citation as the source numbers it, never blank.");
        }
        if (payload.Provisions is not null) payload.Provisions = payload.Provisions.Distinct().ToList();
    }

    /// <summary>The provisions a version cites, each in force under the obligation's own instrument (INV-02, D-144).</summary>
    public async Task<List<Provision>> ValidatedCitedProvisions(ObligationVersionPayload payload, Guid obligationId, CancellationToken ct)
    {
        if (payload.Provisions is not { Count: > 0 } keys) return [];
        var instrument = (await ActiveObligation(obligationId, ct)).Instrument;
        var found = await db.Provisions.Where(p => p.InstrumentId == instrument.Id && keys.Contains(p.StableKey) && p.Status == "active").ToListAsync(ct);
        var unknown = keys.Where(k => found.All(p => p.StableKey != k)).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key",
                $"Not a provision of '{instrument.StableKey}' in force: {string.Join(", ", unknown)}. An obligation cites provisions of its own instrument.");
        return [.. keys.Select(k => found.First(p => p.StableKey == k))];
    }

    private Dictionary<string, string> Capped(Dictionary<string, string> texts, string what)
    {
        var cap = settings.TextMaxChars;
        var tooLong = texts.Where(t => t.Value.Length > cap).Select(t => t.Key).Order(StringComparer.Ordinal).ToList();
        if (tooLong.Count > 0)
            throw Problems.Of("validation_error", $"A {what} is at most {cap} characters. Too long: {string.Join(", ", tooLong)}.");
        return texts;
    }

    private static void WrittenIn(string language, Dictionary<string, string> texts, string what)
    {
        if (!texts.ContainsKey(language))
            throw Problems.Of("validation_error",
                $"'{language}' is not one of the languages the {what} is written in: {string.Join(", ", texts.Keys.Order(StringComparer.Ordinal))}.");
    }

    private static void ValidatedPrecision(string precision)
    {
        if (!Precisions.Contains(precision))
            throw Problems.Of("unknown_key", $"'{precision}' is not a date precision. Valid values: {string.Join(", ", Precisions)}.");
    }

    /// <summary>The term an instrument's regime names: a term of the regime dimension (D-39), else 422 `not_a_regime`.</summary>
    public async Task<TaxonomyTerm> RegimeTerm(string reference, CancellationToken ct)
    {
        var term = (await TermsOf([reference], ct))[0];
        if (term.Dimension.Key != "regime")
            throw Problems.Of("not_a_regime",
                $"'{reference}' is not a regime: an instrument's regime is a term of the 'regime' dimension, written regime:<key>. GET /taxonomy/terms lists them.");
        return term;
    }

    public async Task<(InstrumentLevel Level, Jurisdiction Jurisdiction, Authority? Authority, TaxonomyTerm Regime)> ValidatedInstrument(
        InstrumentPayload payload, CancellationToken ct)
    {
        payload.Titles = await ValidatedLabels(payload.Titles, null, ct);
        WrittenIn(payload.OriginalLanguage, payload.Titles, "title");
        ValidatedPrecision(payload.InForceFromPrecision);
        ValidatedPrecision(payload.InForceToPrecision);
        if (payload.InForceFrom is { } from && payload.InForceTo is { } to && to <= from)
            throw Problems.Of("validation_error", "An instrument stops being in force after it starts: fix inForceTo.");
        if (payload.EliUri.Length > 0 && !TextRules.IsLink(payload.EliUri))
            throw Problems.Of("validation_error", "eliUri is the instrument's ELI as an https link.");
        if (await StableKeyTaken("instrument", payload.Key, ct))
            throw Problems.Of("duplicate_key", $"'{payload.Key}' is already an instrument's key.");
        var refs = await InstrumentRefs(payload.Level, payload.Jurisdiction, payload.Authority, ct);
        return (refs.Level, refs.Jurisdiction, refs.Authority, await RegimeTerm(payload.Regime, ct));
    }

    /// <summary>The instrument in force a new obligation sits under, in the obligation's own zone (INV-07).</summary>
    public async Task<Instrument> InstrumentInZone(string key, bool isPrivate, CancellationToken ct)
    {
        var instrument = await ActiveInstrument(key, ct);
        if (instrument.Private && !isPrivate)
            throw Problems.Of("validation_error", $"'{key}' is your organisation's own instrument, and the shared library holds nothing under it.");
        if (instrument.Private != isPrivate)
            throw Problems.Of("validation_error", $"'{key}' is the shared library's: a record of your organisation's own sits under an instrument of its own.");
        return instrument;
    }

    public async Task<(Instrument Instrument, List<TaxonomyTerm> Terms)> ValidatedObligation(ObligationPayload payload, bool isPrivate, CancellationToken ct)
    {
        payload.Titles = await ValidatedLabels(payload.Titles, null, ct);
        WrittenIn(payload.OriginalLanguage, payload.Titles, "title");
        var terms = await ValidateObligationPayload(payload.Summaries, payload.OriginalLanguage, payload.EffectiveFromPrecision, payload.Terms,
            s => payload.Summaries = s, t => payload.Terms = t, ct);
        if (await StableKeyTaken("obligation", payload.Key, ct))
            throw Problems.Of("duplicate_key", $"'{payload.Key}' is already an obligation's key.");
        var instrument = await InstrumentInZone(payload.Instrument, isPrivate, ct);
        await LiveDutyType(payload.DutyType, ct);
        return (instrument, terms);
    }

    private async Task ValidateTextPayload(ILawText payload, CancellationToken ct)
    {
        payload.Texts = Capped(await ValidatedLabels(payload.Texts, null, ct), "text");
        WrittenIn(payload.OriginalLanguage, payload.Texts, "text");
        ValidatedPrecision(payload.EffectiveFromPrecision);
        var official = (payload.OfficialLanguages ?? []).Distinct().ToList();
        var published = TextRules.OfficialBeside.GetValueOrDefault(payload.OriginalLanguage, []);
        var stray = official.Where(l => !published.Contains(l) || !payload.Texts.ContainsKey(l)).Order(StringComparer.Ordinal).ToList();
        if (stray.Count > 0)
        {
            var beside = published.Length == 0 ? "none" : string.Join(", ", published.Order(StringComparer.Ordinal));
            throw Problems.Of("validation_error",
                "officialLanguages names the languages of texts, other than the original, that the authority itself " +
                $"published, which beside '{payload.OriginalLanguage}' is {beside}. Not one of them: {string.Join(", ", stray)}.");
        }
        payload.OfficialLanguages = official.Count > 0 ? official : null;
    }

    /// <summary>What a provision's text owes its instrument: the original is its jurisdiction's legal language, and the citing obligations are shared, in force and that instrument's.</summary>
    private async Task<List<Obligation>> LawOf(Instrument instrument, ILawText payload, CancellationToken ct)
    {
        var legal = instrument.Jurisdiction.DefaultLanguage.Key;
        if (payload.OriginalLanguage != legal)
            throw Problems.Of("validation_error",
                $"The original of a provision is the text its authority published, and '{instrument.StableKey}' is written in '{legal}'. " +
                $"Send the '{legal}' text as the original: '{payload.OriginalLanguage}' is a translation of it, never the original.");
        var keys = (payload.Obligations ?? []).Distinct().ToList();
        payload.Obligations = keys.Count > 0 ? keys : null;
        if (keys.Count == 0) return [];
        var found = await db.Obligations.Where(o => o.InstrumentId == instrument.Id && keys.Contains(o.StableKey) && !o.Private && o.Status == "active").ToListAsync(ct);
        var unknown = keys.Where(k => found.All(o => o.StableKey != k)).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key",
                $"Not an obligation of '{instrument.StableKey}' in force: {string.Join(", ", unknown)}. A provision is cited by shared obligations of its own instrument.");
        return [.. keys.Select(k => found.First(o => o.StableKey == k))];
    }

    public async Task<(Instrument Instrument, Provision? Parent, ProvisionKind Kind, List<Obligation> Obligations)> ValidatedProvision(
        ProvisionPayload payload, CancellationToken ct)
    {
        await ValidateTextPayload(payload, ct);
        if (await StableKeyTaken("provision", payload.Key, ct))
            throw Problems.Of("duplicate_key", $"'{payload.Key}' is already a provision's key.");
        var instrument = await ActiveInstrument(payload.Instrument, ct);
        if (instrument.Private) throw Problems.Of("private_provisions_not_supported", PrivateProvisions);
        var own = instrument.StableKey.ToLowerInvariant();
        if (payload.Key.Contains('/', StringComparison.Ordinal) && payload.Key.Split('/', 2)[0] != own)
            throw Problems.Of("validation_error", $"A provision's key before the slash is its instrument's own key: '{own}'.");
        Provision? parent = null;
        if (!string.IsNullOrEmpty(payload.Parent))
        {
            parent = await db.Provisions.FirstOrDefaultAsync(p => p.StableKey == payload.Parent && p.InstrumentId == instrument.Id && p.Status == "active", ct)
                     ?? throw Problems.Of("unknown_key", $"'{payload.Parent}' is not a provision of '{instrument.StableKey}' in force.");
        }
        var kind = await LiveProvisionKind(payload.ProvisionKind, ct);
        return (instrument, parent, kind, await LawOf(instrument, payload, ct));
    }

    public async Task<(Provision Provision, List<Obligation> Obligations)> ValidatedProvisionVersion(
        ProvisionVersionPayload payload, Guid provisionId, CancellationToken ct)
    {
        var provision = await ActiveProvision(provisionId, ct);
        return (provision, await LawOf(provision.Instrument, payload, ct));
    }

    public async Task<Instrument> ValidatedInstrumentSummary(InstrumentSummaryPayload payload, CancellationToken ct)
    {
        payload.Summaries = Capped(await ValidatedLabels(payload.Summaries, null, ct), "summary");
        WrittenIn(payload.OriginalLanguage, payload.Summaries, "summary");
        var instrument = await ActiveInstrument(payload.Instrument, ct);
        if (instrument.Private)
            throw Problems.Of("validation_error", $"'{payload.Instrument}' is your organisation's own instrument: its summary is not filed here.");
        if (await db.InstrumentSummaries.AnyAsync(s => s.InstrumentId == instrument.Id, ct))
            throw Problems.Of("duplicate_key", $"'{payload.Instrument}' already has a summary.");
        return instrument;
    }

    public async Task<RecordTexts> ValidatedTranslations(TranslationsPayload payload, CancellationToken ct)
    {
        if (payload.Target is not ("instrument" or "obligation"))
            throw Problems.Of("unknown_key", $"'{payload.Target}' is not a record a translation is for. Valid targets: instrument, obligation.");
        var record = await FindRecordTexts(payload.Target, payload.Key, null, ct)
                     ?? throw Problems.Of("unknown_key", $"{payload.Key} is not a shared {payload.Target} in force the library holds.");
        if (payload.Titles.Count == 0 && payload.Summaries.Count == 0)
            throw Problems.Of("validation_error", "Give at least one translated title or summary.");
        payload.Titles = await Translations(payload.Titles, payload.TitlesFrom, record.Titles, record.TitleOriginal, "title", ct);
        payload.Summaries = await Translations(payload.Summaries, payload.SummariesFrom, record.Summaries, record.SummaryOriginal, "summary", ct);
        int? wanted = payload.Summaries.Count > 0 && record.Target == "obligation" ? record.Version : null;
        if (payload.Version != wanted)
            throw Problems.Of("validation_error", wanted is not null
                ? $"version is {wanted} here: the summaries translate the obligation's version in force today, and an instrument's name none."
                : "version names the obligation version the summaries translate: leave it out when there are none, and for an instrument.");
        return record;
    }

    private async Task<Dictionary<string, string>> Translations(
        Dictionary<string, string> texts, string source, Dictionary<string, string> held, string original, string what, CancellationToken ct)
    {
        if (texts.Count == 0)
        {
            if (source.Length > 0)
                throw Problems.Of("validation_error", $"{what}sFrom names the original of translated {what}s: leave it out when there are none.");
            return [];
        }
        if (original.Length == 0) throw Problems.Of("validation_error", $"This record has no original {what} to translate from.");
        if (source != original)
            throw Problems.Of("validation_error", $"{what}sFrom is '{original}': a {what} is translated from the original, never from another translation.");
        var live = await KnownLanguages(ct);
        var unknown = texts.Keys.Where(k => !live.Contains(k)).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key",
                $"{string.Join(", ", unknown)} is not a content language. Valid languages: {string.Join(", ", live.Order(StringComparer.Ordinal))}.");
        var present = texts.Keys.Where(held.ContainsKey).Order(StringComparer.Ordinal).ToList();
        if (present.Count > 0) throw Problems.Of("duplicate_key", $"The {what} is already held in {string.Join(", ", present)}.");
        var cleaned = texts.ToDictionary(t => t.Key, t => (t.Value ?? "").Trim());
        var empty = cleaned.Where(t => t.Value.Length == 0).Select(t => t.Key).Order(StringComparer.Ordinal).ToList();
        if (empty.Count > 0) throw Problems.Of("validation_error", $"A translated {what} is never blank. Blank: {string.Join(", ", empty)}.");
        var cap = settings.TranslationTextMaxChars;
        var tooLong = cleaned.Where(t => t.Value.Length > cap).Select(t => t.Key).Order(StringComparer.Ordinal).ToList();
        if (tooLong.Count > 0)
            throw Problems.Of("validation_error", $"A translated {what} is at most {cap} characters. Too long: {string.Join(", ", tooLong)}.");
        return cleaned;
    }

    public async Task<Authority?> ValidatedRecurringDuty(RecurringDutyPayload payload, CancellationToken ct)
    {
        payload.Title = payload.Title.Trim();
        if (payload.Title.Length == 0) throw Problems.Of("validation_error", "Give the duty a title.");
        payload.RecurrenceRule = Recurrence.Validated(payload.RecurrenceRule, await Today(ct), settings.RecurrenceMaxOccurrences);
        return string.IsNullOrEmpty(payload.RecipientAuthority) ? null : await AuthorityOf(payload.RecipientAuthority, ct);
    }

    /// <summary>The organisation's own obligation in force, by key (OWN-05); anything else reads alike.</summary>
    public async Task<Obligation> OwnObligation(string key, CancellationToken ct) =>
        await db.Obligations.FirstOrDefaultAsync(o => o.Private && o.StableKey == key && o.Status == "active", ct)
        ?? throw Problems.Of("unknown_key", $"'{key}' is not an obligation of your organisation's own in force.");

    public async Task ValidatedControl(ControlPayload payload, bool isPrivate, CancellationToken ct)
    {
        payload.Name = payload.Name.Trim();
        payload.Reference = payload.Reference.Trim();
        if (payload.Name.Length == 0) throw Problems.Of("validation_error", "Give the control a name.");
        if (!isPrivate) throw Problems.Of("validation_error", "A control is only ever a record of your organisation's own.");
        await OwnObligation(payload.Obligation, ct);
    }

    /// <summary>A version names an obligation or provision that is here, in force and shared; a new record names none.</summary>
    public async Task ValidateRecordTarget(string kind, string targetType, Guid? targetId, CancellationToken ct)
    {
        if (Kinds.IsUntargeted(kind) && (targetType.Length > 0 || targetId is not null))
            throw Problems.Of("validation_error", "A new record names no target: leave targetType and targetId out.");
        var expected = Kinds.All[kind].Target;
        if (expected is null) return;
        if (targetType != expected || targetId is null)
            throw Problems.Of("validation_error", $"Say which {expected} this proposal is for: targetType '{expected}' and its id.");
        if (expected == Kinds.ObligationTarget) await ActiveObligation(targetId.Value, ct);
        else await ActiveProvision(targetId.Value, ct);
    }

    public async Task ValidateAgainstTarget(Payload payload, Guid? targetId, CancellationToken ct)
    {
        if (targetId is not { } id) return;
        if (payload is ProvisionVersionPayload text) await ValidatedProvisionVersion(text, id, ct);
        if (payload is ObligationVersionPayload version) await ValidatedCitedProvisions(version, id, ct);
    }

    /// <summary>Whether this kind may be filed as the organisation's own record (INV-07, OWN-05). Decided by the server alone.</summary>
    public static void CheckOwner(string kind, bool isPrivate)
    {
        var rule = Kinds.All[kind];
        if (!isPrivate)
        {
            if (rule.PrivateOnly)
                throw Problems.Of("validation_error", "A control is only ever a record of an organisation's own, filed by its own agent.");
            return;
        }
        if (kind == Kinds.NewProvision) throw Problems.Of("private_provisions_not_supported", PrivateProvisions);
        if (!rule.Private)
            throw Problems.Of("validation_error", "Only a new instrument, a new obligation or a control filed inside an organisation can be its own record.");
    }

    // --- Sources (PRO-01, AC-PRO1) ---

    /// <summary>Every changed field carries its source and nothing else does: 422 `source_missing` or `validation_error`.</summary>
    public async Task CheckFieldSources(Payload payload, IReadOnlyDictionary<string, string> sources, CancellationToken ct)
    {
        var missing = payload.SourcedFields().Where(f => string.IsNullOrWhiteSpace(sources.GetValueOrDefault(f))).ToList();
        if (missing.Count > 0)
            throw Problems.Of("source_missing", $"Give the source of every changed field. Missing: {string.Join(", ", missing)}.");
        var allowed = payload.SourceableFields();
        var stray = sources.Keys.Where(f => !allowed.Contains(f)).Order(StringComparer.Ordinal).ToList();
        if (stray.Count > 0)
            throw Problems.Of("validation_error",
                $"{string.Join(", ", stray)}: this proposal changes no such field. Fields a source belongs to: {(allowed.Count == 0 ? "none" : string.Join(", ", allowed))}.");
        var tooLong = sources.Where(s => s.Value.Length > settings.SourceMaxChars).Select(s => s.Key).ToList();
        if (tooLong.Count > 0)
            throw Problems.Of("validation_error", $"A source is at most {settings.SourceMaxChars} characters. Too long: {string.Join(", ", tooLong)}.");
        if (Kinds.IsLinkSourced(payload))
        {
            var unlinked = sources.Where(s => !TextRules.IsLink(s.Value)).Select(s => s.Key).Order(StringComparer.Ordinal).ToList();
            if (unlinked.Count > 0)
                throw Problems.Of("validation_error",
                    $"A new record's sources are https links to the authority's page. Not a link: {string.Join(", ", unlinked)}.");
            return;
        }
        var refs = sources.Where(s => !TextRules.IsLink(s.Value)).ToList();
        var unknown = await UnknownProvisionKeys(refs.Select(r => r.Value).ToHashSet(), ct);
        var unfollowable = refs.Where(r => unknown.Contains(r.Value)).Select(r => r.Key).Order(StringComparer.Ordinal).ToList();
        if (unfollowable.Count > 0)
            throw Problems.Of("validation_error",
                $"A source is an https link or the stable key of a provision in the library. Not a source: {string.Join(", ", unfollowable)}.");
    }

    // --- The standards check (INV-08, D-35, D-36, D-37) ---

    public async Task CheckStandards(
        string kind, Instrument instrument, IReadOnlyCollection<Guid>? termIds, IReadOnlyDictionary<string, string> sources,
        string? refLabel, string sourceLabel, CancellationToken ct, IReadOnlySet<Guid>? optIn = null)
    {
        var optInCount = 0;
        if (termIds is { Count: > 0 })
            optInCount = termIds.Distinct().Count((optIn ?? await OptInTerms(termIds, ct)).Contains);
        var level = instrument.Level ?? await db.InstrumentLevels.FirstAsync(l => l.Id == instrument.LevelId, ct);
        if (level.Kind != "standard")
        {
            if (optInCount > 0)
                throw Problems.Of("standard_term_only_on_standards",
                    "A standard's term sits only on a standard's own obligation: on a law's obligation it would hide " +
                    "the law from every bank that follows no standard. Leave the term out.");
            return;
        }
        if (kind is Kinds.NewProvision or Kinds.NewProvisionVersion)
            throw Problems.Of("licensed_text",
                "A standard's text is licensed, so the library holds no provision of it. Propose its public facts " +
                "and its one conformance obligation instead.");
        var unlinked = sources.Where(s => !TextRules.IsLink(s.Value)).Select(s => s.Key).Order(StringComparer.Ordinal).ToList();
        if (unlinked.Count > 0)
            throw Problems.Of("licensed_text",
                "A standard's records are sourced by https links to public pages only, never by quoted text or a " +
                $"provision. Not a link: {string.Join(", ", unlinked)}.");
        if (refLabel is not null && refLabel.Trim() != instrument.OfficialRef)
            throw Problems.Of("licensed_text",
                $"A standard's obligation is labelled by the standard's official reference, {instrument.OfficialRef}, and never by a clause or a control.");
        if (kind == Kinds.NewObligation && await db.Obligations.AnyAsync(o => o.InstrumentId == instrument.Id && o.Status == "active", ct))
            throw Problems.Of("one_conformance_obligation",
                "A standard holds exactly one conformance obligation, and this one already has it. Propose a new version of that obligation instead.");
        if (kind is Kinds.NewObligation or Kinds.NewObligationVersion or Kinds.ObligationScope && termIds is not null && optInCount != 1)
            throw Problems.Of("standard_term_required",
                $"A standard's obligation carries exactly one standard term, the standard it is for. It carries {optInCount}.");
        if (sourceLabel.Trim().Length > 0 && sourceLabel.Trim() != instrument.OfficialRef)
            throw Problems.Of("licensed_text",
                $"A standard's source is named by its official reference, {instrument.OfficialRef}, and never by a clause, a control or " +
                "quoted text. Give that reference as sourceLabel, or leave it out.");
    }

    /// <summary>The standards check over a parsed payload, for creation and correction.</summary>
    public async Task CheckStandardsOfPayload(string kind, Guid? targetId, Payload payload, IReadOnlyDictionary<string, string> sources, string sourceLabel, CancellationToken ct)
    {
        Instrument instrument;
        List<string>? terms;
        string? refLabel = null;
        switch (payload)
        {
            case ObligationVersionPayload version when targetId is { } obligationId:
                instrument = (await ActiveObligation(obligationId, ct)).Instrument;
                (terms, refLabel) = (version.Terms, version.RefLabel);
                break;
            case ObligationPayload obligation:
                instrument = await ActiveInstrument(obligation.Instrument, ct);
                (terms, refLabel) = (obligation.Terms ?? [], obligation.RefLabel);
                break;
            case ProvisionPayload provision:
                (instrument, terms) = (await ActiveInstrument(provision.Instrument, ct), null);
                break;
            case ProvisionVersionPayload when targetId is { } provisionId:
                (instrument, terms) = ((await ActiveProvision(provisionId, ct)).Instrument, null);
                break;
            default:
                return;
        }
        List<Guid>? termIds = terms is null ? null : terms.Count == 0 ? [] : (await TermsOf(terms, ct)).Select(t => t.Id).ToList();
        await CheckStandards(kind, instrument, termIds, sources, refLabel, sourceLabel, ct);
    }
}
