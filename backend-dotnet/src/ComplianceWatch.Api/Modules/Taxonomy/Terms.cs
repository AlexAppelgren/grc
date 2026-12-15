using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>A term with what the footprint rules read of it.</summary>
internal sealed record TermInfo(Guid Id, string Key, string Dimension, int DimensionOrder, int SortOrder, bool Active, bool DimensionActive, Guid? JurisdictionId);

/// <summary>Taxonomy dimensions and terms (FP-01, VOC-07): reading them, and turning a `dimension:key` reference into a term.</summary>
internal static class Terms
{
    private const int MaxKeysInMessage = 12;

    public static IQueryable<TermInfo> Infos(IQueryable<TaxonomyTerm> terms) => terms.Select(t =>
        new TermInfo(t.Id, t.Key, t.Dimension.Key, t.Dimension.SortOrder, t.SortOrder, t.Active, t.Dimension.Active, t.JurisdictionId));

    public static async Task<TermDimension> DimensionByKey(AppDb db, string key, CancellationToken ct)
    {
        var found = await db.TermDimensions.Where(d => d.Key == key && d.Active).OrderBy(d => d.SortOrder).ThenBy(d => d.Key).FirstOrDefaultAsync(ct);
        if (found is not null) return found;
        var valid = await db.TermDimensions.Where(d => d.Active).OrderBy(d => d.SortOrder).ThenBy(d => d.Key).Select(d => d.Key).ToListAsync(ct);
        throw Problems.Of("unknown_key", $"'{key}' is not a taxonomy dimension. Valid dimensions: {string.Join(", ", valid)}.");
    }

    /// <summary>An active term by its dimension's key and its own; 422 `unknown_key` naming the keys that work.</summary>
    public static async Task<TermInfo> TermByRef(AppDb db, string dimensionKey, string key, CancellationToken ct)
    {
        var dimension = await DimensionByKey(db, dimensionKey, ct);
        var terms = db.TaxonomyTerms.Where(t => t.DimensionId == dimension.Id && t.Active).OrderBy(t => t.SortOrder).ThenBy(t => t.Key);
        var found = await Infos(db.TaxonomyTerms.Where(t => t.DimensionId == dimension.Id && t.Key == key && t.Active)).FirstOrDefaultAsync(ct);
        if (found is not null) return found;
        var valid = await terms.Select(t => t.Key).Take(MaxKeysInMessage).ToListAsync(ct);
        throw Problems.Of("unknown_key", $"'{key}' is not a term of '{dimensionKey}'. Valid keys: {string.Join(", ", valid)}.");
    }

    /// <summary>Terms as the regulatory scope screens show them, in the order given.</summary>
    public static async Task<List<FootprintTermRef>> Refs(AppDb db, IReadOnlyList<TermInfo> terms, IReadOnlyList<string> order, CancellationToken ct)
    {
        var labels = await Labels.For(db, "taxonomy_term", terms.Select(t => t.Id), ct, owner: "term_id");
        return terms.Select(t => new FootprintTermRef(t.Key, null, Reading.LabelOf(labels.Texts(t.Id), order, labels.Original(t.Id), t.Key), t.Dimension)).ToList();
    }

    public static IOrderedEnumerable<TermInfo> InPickerOrder(this IEnumerable<TermInfo> terms) =>
        terms.OrderBy(t => t.DimensionOrder).ThenBy(t => t.SortOrder).ThenBy(t => t.Key, StringComparer.Ordinal);
}

/// <summary>`GET /taxonomy/terms` and `GET /reference/jurisdictions` (FP-01, I18N-01).</summary>
internal sealed class TermsLogic(AppDb db, Caller caller, VocabularyLogic lists)
{
    public async Task<TaxonomyTermPage> TermsOf(string? dimension, bool includeRetired, CancellationToken ct)
    {
        await lists.RequireReader(library: true, ct);
        var query = db.TaxonomyTerms.AsQueryable();
        if (!string.IsNullOrEmpty(dimension))
        {
            var found = await Terms.DimensionByKey(db, dimension, ct);
            query = query.Where(t => t.DimensionId == found.Id);
        }
        if (!includeRetired) query = query.Where(t => t.Active);
        var terms = await query.OrderBy(t => t.Dimension.SortOrder).ThenBy(t => t.SortOrder).ThenBy(t => t.Key).Select(t => new
        {
            t.Id, t.Key, t.UsageNote, t.SortOrder, t.Active, t.IsSystem, t.Version, t.VerifiedOrigin, t.DimensionId,
            Dimension = new { t.Dimension.Id, t.Dimension.Key, t.Dimension.Kind },
            ParentKey = t.Parent == null ? null : t.Parent.Key,
            Confirmed = t.VerifiedByAgent == null ? null : new AgentRef(t.VerifiedByAgent.Id, t.VerifiedByAgent.Key),
            Proposed = t.AppliedByProposal == null || t.AppliedByProposal.ProposedByAgent == null
                ? null : new AgentRef(t.AppliedByProposal.ProposedByAgent.Id, t.AppliedByProposal.ProposedByAgent.Key),
        }).ToListAsync(ct);
        var dimensionIds = terms.Select(t => t.DimensionId).Distinct().ToList();
        var mirrored = await db.TaxonomyTerms.Where(t => dimensionIds.Contains(t.DimensionId) && t.JurisdictionId != null)
            .Select(t => t.DimensionId).Distinct().ToListAsync(ct);
        var order = await Reading.LanguageOrder(db, caller, ct);
        var labels = await Labels.For(db, "taxonomy_term", terms.Select(t => t.Id), ct, owner: "term_id");
        var dimensionLabels = await Labels.For(db, "term_dimension", dimensionIds, ct);
        var items = terms.Select(t =>
        {
            var texts = labels.Texts(t.Id);
            return new TaxonomyTermRow(t.Id, t.Key, null, Reading.LabelOf(texts, order, labels.Original(t.Id), t.Key), texts,
                new VocabRef(t.Dimension.Key, t.Dimension.Kind, Reading.LabelOf(dimensionLabels.Texts(t.Dimension.Id), order, null, t.Dimension.Key)),
                t.ParentKey, t.UsageNote, t.SortOrder, t.Active, t.IsSystem, t.Version, mirrored.Contains(t.DimensionId), t.VerifiedOrigin, t.Confirmed, t.Proposed);
        }).ToList();
        return new TaxonomyTermPage(items, items.Count);
    }

    public async Task<List<JurisdictionRow>> Jurisdictions(CancellationToken ct)
    {
        var rows = await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).Select(j => new
        {
            j.Id, j.Key, j.Kind, ParentKey = j.Parent == null ? null : j.Parent.Key, LanguageKey = j.DefaultLanguage.Key, LanguageName = j.DefaultLanguage.Name,
        }).ToListAsync(ct);
        var order = await Reading.LanguageOrder(db, caller, ct);
        var labels = await Labels.For(db, "jurisdiction", rows.Select(r => r.Id), ct);
        return rows.Select(r => new JurisdictionRow(r.Key, r.Kind, Reading.LabelOf(labels.Texts(r.Id), order, labels.Original(r.Id), r.Key), r.ParentKey,
            new VocabRef(r.LanguageKey, null, r.LanguageName))).ToList();
    }
}
