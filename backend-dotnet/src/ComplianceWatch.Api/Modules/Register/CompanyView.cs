using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// "What applies" per legal entity (REG-01, D-42): the obligations of the working inventory
/// each entity is offered, with the bank's answers counted per entity and per regulation. An
/// obligation spanning two or more entities is answered on the entity's own row; one spanning
/// a single entity on the entry itself.
/// </summary>
public sealed class CompanyView(AppDb db, RegisterReading reading)
{
    public const string ToDecide = "to_decide";
    public const string Decided = "decided";

    public sealed record Given(string Kind, bool Decided);

    private static readonly Given Nobody = new(RegisterReading.NotAssessed, false);

    /// <summary>The stored answers other than nobody's not-assessed, by obligation, then by entity (Guid.Empty for the entry itself).</summary>
    private async Task<Dictionary<Guid, Dictionary<Guid, Given>>> Stored(CancellationToken ct, IReadOnlyCollection<Guid>? obligationIds = null, Guid? company = null)
    {
        var entries = db.TenantObligations.Where(e => !(e.Applicability == RegisterReading.NotAssessed && e.ApplicabilityDecidedById == null));
        var rows = db.TenantObligationScopes.Where(s => s.ProductId == null && !(s.Applicability == RegisterReading.NotAssessed && s.ApplicabilityDecidedById == null));
        if (obligationIds is not null)
        {
            entries = entries.Where(e => obligationIds.Contains(e.ObligationId));
            rows = rows.Where(s => obligationIds.Contains(s.TenantObligation.ObligationId));
        }
        if (company is { } id) rows = rows.Where(s => s.OrgUnitId == id);
        var answers = new Dictionary<Guid, Dictionary<Guid, Given>>();
        Dictionary<Guid, Given> Of(Guid obligationId) => answers.TryGetValue(obligationId, out var given) ? given : answers[obligationId] = [];
        foreach (var e in await entries.Select(e => new { e.ObligationId, e.Applicability, e.ApplicabilityDecidedById }).ToListAsync(ct))
            Of(e.ObligationId)[Guid.Empty] = new Given(e.Applicability, e.ApplicabilityDecidedById is not null);
        foreach (var s in await rows.Select(s => new { s.TenantObligation.ObligationId, s.OrgUnitId, s.Applicability, s.ApplicabilityDecidedById }).ToListAsync(ct))
            Of(s.ObligationId)[s.OrgUnitId] = new Given(s.Applicability, s.ApplicabilityDecidedById is not null);
        return answers;
    }

    private static Given GivenFor(Dictionary<Guid, Dictionary<Guid, Given>> answers, Guid obligationId, Guid? target) =>
        answers.GetValueOrDefault(obligationId)?.GetValueOrDefault(target ?? Guid.Empty) ?? Nobody;

    private sealed class Tally
    {
        public int Applies, NotApplicable, UnderAssessment, ToDecide;
        public int Offered => Applies + NotApplicable + UnderAssessment;

        public void Count(Given given)
        {
            if (given.Kind == RegisterReading.Applies) Applies++;
            else if (given.Kind == RegisterReading.DoesNotApply) NotApplicable++;
            else UnderAssessment++;
            if (!given.Decided) ToDecide++;
        }

        public bool Holds(string? state) => state is null || (state == CompanyView.ToDecide ? ToDecide : Offered - ToDecide) > 0;
    }

    private static List<RegisterApplicabilityCompany> Companies(IReadOnlyList<OrgUnit> entities, IEnumerable<Offer> offers, Dictionary<Guid, Dictionary<Guid, Given>> answers)
    {
        var counted = entities.ToDictionary(e => e.Id, _ => new Tally());
        foreach (var offer in offers)
            foreach (var entityId in offer.Spanned)
                counted[entityId].Count(GivenFor(answers, offer.ObligationId, offer.Target(entityId)));
        return [.. entities.Select(e => { var t = counted[e.Id]; return new RegisterApplicabilityCompany(new NamedRef(e.Id, e.Name), t.Offered, t.Applies, t.NotApplicable, t.UnderAssessment, t.ToDecide); })];
    }

    private async Task<List<(string Authority, RegisterTerms.Facts Facts)>> Facts(Guid company, CancellationToken ct) =>
        [.. (await db.RegisterEntries.Where(r => r.OrgUnitId == company).OrderBy(r => r.Authority.Key).ThenBy(r => r.Id)
                .Select(r => new { r.Authority.Key, r.Facts }).ToListAsync(ct))
            .Select(r => (r.Key, RegisterTerms.Read(r.Facts)))];

    private static void CheckState(string? state)
    {
        if (state is not (null or ToDecide or Decided)) throw Problems.Invalid("state", "invalid", "state is to_decide or decided.");
    }

    public async Task<List<RegisterApplicabilityCompany>> ListCompanies(CancellationToken ct)
    {
        var entities = await reading.LegalEntities(ct);
        if (entities.Count == 0) return [];
        return Companies(entities, await reading.Offers(entities, ct), await Stored(ct));
    }

    public async Task<RegisterApplicabilityRegulationPage> Regulations(Guid orgUnitId, string? state, string? q, (int Limit, int Offset) page, CancellationToken ct)
    {
        CheckState(state);
        if (q is not null && (q.Length > 200 || q.Contains('\0', StringComparison.Ordinal))) throw Problems.Invalid("q", "invalid", "Keep q to 200 characters.");
        var entities = await reading.LegalEntities(ct);
        var company = RegisterReading.Company(entities, orgUnitId);
        var answers = await Stored(ct, company: company.Id);
        var counted = new Dictionary<Guid, Tally>();
        foreach (var offer in (await reading.Offers(entities, ct)).Where(o => o.Spanned.Contains(company.Id)))
            (counted.TryGetValue(offer.InstrumentId, out var t) ? t : counted[offer.InstrumentId] = new Tally())
                .Count(GivenFor(answers, offer.ObligationId, offer.Target(company.Id)));
        var kept = counted.Where(p => p.Value.Holds(state)).Select(p => p.Key).ToHashSet();
        var instruments = db.Instruments.AsQueryable();
        if (!string.IsNullOrEmpty(q))
        {
            var pattern = $"%{q.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            instruments = instruments.Where(i => EF.Functions.ILike(i.OfficialRef, pattern) || EF.Functions.ILike(i.ShortName, pattern)
                || db.InstrumentTitles.Any(t => t.InstrumentId == i.Id && EF.Functions.ILike(t.Text, pattern)));
        }
        var listed = (await instruments.OrderBy(i => i.StableKey).Select(i => i.Id).ToListAsync(ct)).Where(kept.Contains).ToList();
        var pageIds = listed.Skip(page.Offset).Take(page.Limit).ToList();
        var rows = await db.Instruments.Where(i => pageIds.Contains(i.Id)).OrderBy(i => i.StableKey)
            .Select(i => new { i.Id, i.StableKey, i.ShortName, i.OfficialRef, i.JurisdictionId, i.RegimeId, Regime = i.Regime.Key, Dimension = i.Regime.Dimension.Key })
            .ToListAsync(ct);
        var jurisdictions = await reading.Vocab("jurisdiction", rows.Select(r => r.JurisdictionId), ct);
        var regimes = (await reading.Terms(rows.Select(r => r.RegimeId), ct)).ToDictionary(t => t.Id, t => t.Ref);
        var lines = new Dictionary<(string, string), List<string>>();
        foreach (var (authority, facts) in await Facts(company.Id, ct))
            foreach (var (term, sources) in RegisterTerms.Sources(authority, facts))
                (lines.TryGetValue(term, out var have) ? have : lines[term] = []).AddRange(sources);
        return new RegisterApplicabilityRegulationPage(
            [.. rows.Select(i =>
            {
                var t = counted[i.Id];
                return new RegisterApplicabilityRegulation(
                    new RegisterApplicabilityInstrument(i.Id, i.StableKey, reading.ShownShortName(i.ShortName, i.OfficialRef), jurisdictions[i.JurisdictionId]),
                    new RegisterApplicabilityThrough(regimes[i.RegimeId], lines.GetValueOrDefault((i.Dimension, i.Regime)) ?? []),
                    t.Offered, t.Applies, t.NotApplicable, t.UnderAssessment, t.ToDecide);
            })],
            listed.Count);
    }

    private sealed record Answered(string Applicability, string ApplicabilityReason, DateTime? DecidedAt, AppUser? DecidedBy, int Version);

    public async Task<RegisterApplicabilityAnswerPage> Rows(Guid orgUnitId, string? instrument, string? state, (int Limit, int Offset) page, CancellationToken ct)
    {
        CheckState(state);
        if (instrument is null || instrument.Length is < 1 or > 120 || !instrument.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw Problems.Invalid("instrument", "invalid", "instrument is a stable key: letters, digits, hyphens and underscores, at most 120 characters.");
        var entities = await reading.LegalEntities(ct);
        var company = RegisterReading.Company(entities, orgUnitId);
        var offers = (await reading.Offers(entities, ct, instrumentKey: instrument)).Where(o => o.Spanned.Contains(company.Id)).ToList();
        var ids = offers.Select(o => o.ObligationId).ToList();
        var entries = await db.TenantObligations.Where(e => ids.Contains(e.ObligationId))
            .Select(e => new { e.ObligationId, Row = new Answered(e.Applicability, e.ApplicabilityReason, e.ApplicabilityDecidedAt, e.ApplicabilityDecidedBy, e.Version) })
            .ToDictionaryAsync(e => e.ObligationId, e => e.Row, ct);
        var own = await db.TenantObligationScopes.Where(s => ids.Contains(s.TenantObligation.ObligationId) && s.OrgUnitId == company.Id && s.ProductId == null)
            .Select(s => new { s.TenantObligation.ObligationId, Row = new Answered(s.Applicability, s.ApplicabilityReason, s.ApplicabilityDecidedAt, s.ApplicabilityDecidedBy, s.Version) })
            .ToDictionaryAsync(s => s.ObligationId, s => s.Row, ct);
        var listed = offers
            .Select(o => (Offer: o, Row: o.Target(company.Id) is not null ? own.GetValueOrDefault(o.ObligationId) : entries.GetValueOrDefault(o.ObligationId)))
            .Where(x => state is null || (x.Row?.DecidedBy is not null) != (state == ToDecide)).ToList();
        var shown = listed.Skip(page.Offset).Take(page.Limit).ToList();
        var pageIds = shown.Select(x => x.Offer.ObligationId).ToList();
        var headings = await reading.Headings(pageIds, ct);
        var derived = new HashSet<(string, string)>();
        foreach (var (authority, facts) in await Facts(company.Id, ct)) derived.UnionWith(RegisterTerms.Sources(authority, facts).Keys);
        var links = await db.ObligationTerms.Where(l => pageIds.Contains(l.ObligationId))
            .Select(l => new { l.ObligationId, l.TermId, l.Term.Key, Dimension = l.Term.Dimension.Key }).ToListAsync(ct);
        var matched = links.Where(l => l.TermId == company.EntityTermId || derived.Contains((l.Dimension, l.Key))).ToList();
        var refs = await reading.Terms(matched.Select(l => l.TermId), ct);
        var matchedOf = matched.ToLookup(l => l.ObligationId, l => l.TermId);
        return new RegisterApplicabilityAnswerPage(
            [.. shown.Select(x => new RegisterApplicabilityAnswer(
                x.Offer.ObligationId, headings[x.Offer.ObligationId].RefLabel, headings[x.Offer.ObligationId].Title, x.Offer.Target(company.Id),
                RegisterReading.WordOf[x.Row?.Applicability ?? RegisterReading.NotAssessed], EntryLogic.NullIfEmpty(x.Row?.ApplicabilityReason),
                x.Row?.DecidedAt, RegisterReading.Person(x.Row?.DecidedBy), x.Row?.Version ?? 0,
                [.. refs.Where(r => matchedOf[x.Offer.ObligationId].Contains(r.Id)).Select(r => r.Ref)]))],
            listed.Count);
    }

    /// <summary>For each offered obligation of the entity (all, or of one instrument by key), whether nobody has decided it yet.</summary>
    public async Task<(OrgUnit Company, Dictionary<Guid, Guid?> Targets, Dictionary<Guid, bool> Undecided)> OfferedFor(Guid orgUnitId, string? instrument, CancellationToken ct)
    {
        var entities = await reading.LegalEntities(ct);
        var company = RegisterReading.Company(entities, orgUnitId);
        var targets = (await reading.Offers(entities, ct, instrumentKey: instrument)).Where(o => o.Spanned.Contains(company.Id))
            .ToDictionary(o => o.ObligationId, o => o.Target(company.Id));
        var answers = await Stored(ct, company: company.Id);
        return (company, targets, targets.ToDictionary(p => p.Key, p => !GivenFor(answers, p.Key, p.Value).Decided));
    }

    /// <summary>A regulation's roll-up: its in-scope obligations by the bank's answer, the statuses of those that apply, and each entity's counts.</summary>
    public async Task<RegisterInstrumentApplicability> Instrument(Guid instrumentId, CancellationToken ct)
    {
        if (!await db.Instruments.AnyAsync(i => i.Id == instrumentId, ct)) throw Problems.NotFound("That record is not here.");
        var inScope = (await reading.Offers([], ct, instrumentId: instrumentId)).Select(o => o.ObligationId).ToList();
        var entries = await db.TenantObligations.Where(e => inScope.Contains(e.ObligationId))
            .Select(e => new { e.ObligationId, e.Applicability, e.ComplianceStatusId, e.ComplianceStatus.Kind }).ToDictionaryAsync(e => e.ObligationId, ct);
        var applying = (await db.TenantObligationScopes
                .Where(s => inScope.Contains(s.TenantObligation.ObligationId) && s.ProductId == null && s.Applicability == RegisterReading.Applies)
                .Select(s => new { s.TenantObligation.ObligationId, s.ComplianceStatusId, s.ComplianceStatus.Kind, s.OrgUnit.Name, s.Id }).ToListAsync(ct))
            .OrderBy(s => RegisterReading.Rank(s.Kind)).ThenBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Id)
            .ToLookup(s => s.ObligationId);
        var judged = inScope.Select(id =>
        {
            if (!entries.TryGetValue(id, out var entry)) return (Answer: "under_assessment", Status: (Guid?)null);
            var answer = entry.Applicability == RegisterReading.Applies || applying[id].Any() ? "applies"
                : entry.Applicability == RegisterReading.DoesNotApply ? "not_applicable" : "under_assessment";
            return (Answer: answer, Status: (Guid?)(applying[id].FirstOrDefault()?.ComplianceStatusId ?? entry.ComplianceStatusId));
        }).ToList();
        var shown = judged.Where(j => j.Answer == "applies" && j.Status is not null).GroupBy(j => j.Status!.Value).ToDictionary(g => g.Key, g => g.Count());
        var statusIds = shown.Keys.ToList();
        var statuses = await db.ComplianceStatuses.Where(s => statusIds.Contains(s.Id)).OrderBy(s => s.Ordinal).ThenBy(s => s.SortOrder).ThenBy(s => s.Key)
            .Select(s => s.Id).ToListAsync(ct);
        var refs = await reading.Vocab("compliance_status", statuses, ct);
        var companies = new List<RegisterApplicabilityCompany>();
        var entities = await reading.LegalEntities(ct);
        if (entities.Count > 0)
        {
            var offers = await reading.Offers(entities, ct, instrumentId: instrumentId);
            companies = Companies(entities, offers, await Stored(ct, offers.Select(o => o.ObligationId).ToList()));
        }
        return new RegisterInstrumentApplicability(judged.Count, judged.Count(j => j.Answer == "applies"), judged.Count(j => j.Answer == "not_applicable"),
            judged.Count(j => j.Answer == "under_assessment"), [.. statuses.Select(id => new RegisterApplicabilityStatusCount(refs[id], shown[id]))],
            [.. companies.Where(c => c.Offered > 0)]);
    }
}
