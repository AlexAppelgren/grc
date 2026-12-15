using System.Text.Json;
using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Modules.Library;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// Reading the review queue (PRO-01, PRO-03): the rows a reviewer scans, the page they decide on, the
/// organisation's own lists and what reached the library since the reader last looked. Nothing here
/// writes. An approved proposal is read against what it replaced, any other against today.
/// </summary>
internal sealed class ProposalReading(AppDb db, ProposalChecks checks, ProposalsSettings settings, TimeProvider clock)
{
    private const string VersionApplied = "obligation.version_applied";

    /// <summary>The reader's content language order: their locale, the organisation's default language, then `en`.</summary>
    public async Task<List<string>> Order(Caller caller, CancellationToken ct)
    {
        var order = new List<string>();
        if (caller.UserId is { } userId && await db.AppUsers.Where(u => u.Id == userId).Select(u => u.Locale!.Key).FirstOrDefaultAsync(ct) is { } locale)
            order.Add(locale);
        if (await db.Organisations.Select(o => o.DefaultLanguage!.Key).SingleOrDefaultAsync(ct) is { } language && !order.Contains(language))
            order.Add(language);
        if (!order.Contains("en")) order.Add("en");
        return order;
    }

    /// <summary>The label in the first language of `order` that has one, then the original, then any, then the key.</summary>
    public static string LabelOf(IReadOnlyCollection<(string Language, string Text, bool IsOriginal)> labels, IReadOnlyList<string> order, string key)
    {
        foreach (var code in order)
            if (labels.FirstOrDefault(l => l.Language == code && l.Text.Length > 0) is { Text: { } text } && text.Length > 0) return text;
        return labels.FirstOrDefault(l => l.IsOriginal && l.Text.Length > 0).Text
               ?? labels.FirstOrDefault(l => l.Text.Length > 0).Text ?? key;
    }

    /// <summary>How each of these duties is named: its title in the reader's language, its reference and its instrument's short name.</summary>
    public async Task<Dictionary<Guid, ProposalTarget>> Headings(IReadOnlyCollection<Guid> ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var rows = await db.Obligations.Where(o => ids.Contains(o.Id))
            .Select(o => new { o.Id, o.RefLabel, o.Instrument.ShortName, o.Instrument.OfficialRef }).ToListAsync(ct);
        var titles = (await db.ObligationTitles.Where(t => ids.Contains(t.ObligationId)).ToListAsync(ct)).ToLookup(t => t.ObligationId);
        return rows.ToDictionary(r => r.Id, r => new ProposalTarget(r.Id, Localized(titles[r.Id], order)?.Text ?? "", r.RefLabel,
            TextRules.ShownShortName(r.ShortName, r.OfficialRef, settings.ShortNameMaxWords)));
    }

    private static LocalizedText? Localized(IEnumerable<ObligationTitle> rows, IReadOnlyList<string> order)
    {
        var all = rows.ToList();
        var chosen = order.Select(code => all.FirstOrDefault(t => t.LanguageId == code)).FirstOrDefault(t => t is not null)
                     ?? all.FirstOrDefault(t => t.IsOriginal) ?? all.FirstOrDefault();
        return chosen is null ? null : new LocalizedText(chosen.Text, chosen.LanguageId, chosen.IsOriginal, chosen.IsMachine);
    }

    public async Task<List<ProposalQueueRow>> QueueRows(IReadOnlyList<Proposal> proposals, IReadOnlyList<string> order, Reviewer reviewer, CancellationToken ct)
    {
        var targets = await Headings(
            [.. proposals.Where(p => p.TargetId is not null && p.TargetType == Kinds.ObligationTarget).Select(p => p.TargetId!.Value).Distinct()], order, ct);
        return [.. proposals.Select(p => new ProposalQueueRow(ProposalLogic.Row(p),
            p.TargetId is { } id ? targets.GetValueOrDefault(id) : null, ProposalLogic.IsMine(p, reviewer)))];
    }

    private static List<ProposalSource> Sources(Proposal proposal) =>
    [
        .. (JsonSerializer.Deserialize<Dictionary<string, string>>(proposal.FieldSources) ?? []).OrderBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => s.Value.StartsWith("https://", StringComparison.Ordinal)
                ? new ProposalSource(s.Key, proposal.SourceLabel, s.Value)
                : new ProposalSource(s.Key, s.Value, "")),
    ];

    /// <summary>The reason a proposal was refused, by key and label; null when none, or when the list no longer holds the code.</summary>
    public async Task<VocabRef?> RejectionReason(string code, IReadOnlyList<string> order, CancellationToken ct)
    {
        if (code.Length == 0) return null;
        var row = await db.RejectionReasons.FirstOrDefaultAsync(r => r.Key == code, ct);
        if (row is null) return null;
        var labels = await db.RejectionReasonLabels.Where(l => l.VocabularyId == row.Id).Select(l => new { l.Language, l.Text, l.IsOriginal }).ToListAsync(ct);
        return new VocabRef(row.Key, null, LabelOf([.. labels.Select(l => (l.Language, l.Text, l.IsOriginal))], order, row.Key));
    }

    /// <summary>One proposal as a reviewer decides it: the row, the record it changes, the wording it replaces against
    /// the wording it proposes, the source behind every changed field, and the scope, title, citation and cited
    /// provisions before and after (D-144).</summary>
    public async Task<ProposalDetail> Detail(Proposal proposal, IReadOnlyList<string> order, Reviewer reviewer, CancellationToken ct)
    {
        var row = (await QueueRows([proposal], order, reviewer, ct))[0];
        var reason = await RejectionReason(proposal.RejectionCode, order, ct);
        var basic = new ProposalDetail(row) { Sources = Sources(proposal), RejectionReason = reason };
        if (proposal.IsBatch) return basic;
        var payload = checks.Parse(proposal.Kind, proposal.CorrectedPayload ?? proposal.Payload);
        if (payload is TranslationsPayload translations) return await TranslationsDetail(basic, translations, ct);
        if (payload is not ObligationVersionPayload version || proposal.TargetId is not { } targetId)
        {
            var named = payload switch
            {
                ObligationPayload p => p.Instrument,
                InstrumentSummaryPayload p => p.Instrument,
                ProvisionPayload p => p.Instrument,
                _ => null,
            };
            var shortName = named is null ? null
                : await db.Instruments.Where(i => i.StableKey == named && !i.Private).Select(i => i.ShortName).FirstOrDefaultAsync(ct);
            return basic with { InstrumentShortName = shortName ?? "" };
        }
        var language = version.OriginalLanguage;
        var applied = proposal.Status == "approved" ? await db.ObligationVersions.FirstOrDefaultAsync(v => v.AppliedByProposalId == proposal.Id, ct) : null;
        ObligationVersion? replaced;
        if (applied is null)
        {
            var versions = await db.ObligationVersions.Where(v => v.ObligationId == targetId).OrderBy(v => v.VersionNumber).ToListAsync(ct);
            replaced = ProposalChecks.InForce(versions, await checks.Today(ct)) ?? versions.LastOrDefault();
        }
        else
        {
            replaced = await db.ObligationVersions.FirstOrDefaultAsync(v => v.ObligationId == applied.ObligationId && v.VersionNumber == applied.VersionNumber - 1, ct);
        }
        var summary = replaced is null ? null
            : await db.ObligationSummaries.Where(s => s.VersionId == replaced.Id && s.LanguageId == language)
                .Select(s => new LocalizedText(s.Text, s.LanguageId, s.IsOriginal, s.IsMachine)).FirstOrDefaultAsync(ct);
        var proposed = version.Summaries.GetValueOrDefault(language, "");
        var found = applied is null ? null : await Found(proposal.Id, targetId, ct);
        var heading = (await Headings([targetId], [language], ct)).GetValueOrDefault(targetId);
        var titlesFound = found?["titles"] as JsonObject;
        var titleBefore = titlesFound is { Count: > 0 }
            ? (titlesFound[language]?.GetValue<string>() is { Length: > 0 } own ? own : titlesFound.First().Value?.GetValue<string>() ?? "")
            : heading?.Title ?? "";
        var citedBefore = found?["provisions"] is JsonArray cited
            ? cited.Select(k => k!.GetValue<string>()).ToList()
            : await db.ObligationProvisions.Where(l => l.ObligationId == targetId).Select(l => l.Provision.StableKey).ToListAsync(ct);
        var (added, removed) = await CitedChanges(version.Provisions, citedBefore, ct);
        return basic with
        {
            Language = language,
            CurrentSummary = summary,
            ProposedText = proposed,
            Diff = [.. TextRules.SentenceDiff(summary?.Text ?? "", proposed, settings).Select(d => new DiffSegment(d.Op, d.Text))],
            ScopeBefore = found?["terms"] is JsonArray terms ? [.. terms.Select(t => t!.GetValue<string>())] : await checks.ScopeRefs(targetId, ct),
            ScopeAfter = version.Terms,
            TitleBefore = titleBefore,
            TitleAfter = version.Titles is null ? null : version.Titles.GetValueOrDefault(language, ""),
            RefLabelBefore = found?["refLabel"]?.GetValue<string>() ?? heading?.ReferenceLabel ?? "",
            RefLabelAfter = version.RefLabel,
            ProvisionsAdded = added,
            ProvisionsRemoved = removed,
            AppliedVersion = applied is null ? null : new ProposalAppliedVersion(applied.Id, applied.VersionNumber, applied.EffectiveFrom),
        };
    }

    /// <summary>What an approval found on the obligation, from the `obligation.version_applied` audit row it wrote.</summary>
    private async Task<JsonObject?> Found(Guid proposalId, Guid targetId, CancellationToken ct)
    {
        var before = (await db.Database.SqlQuery<string>(
            $"SELECT before::text AS \"Value\" FROM audit_event WHERE action = {VersionApplied} AND subject_type = 'obligation' AND subject_id = {targetId} AND after ->> 'proposal' = {proposalId.ToString()} LIMIT 1")
            .ToListAsync(ct)).FirstOrDefault();
        return before is null ? null : JsonNode.Parse(before) as JsonObject;
    }

    private async Task<(List<ProposalCitedProvision>, List<ProposalCitedProvision>)> CitedChanges(IReadOnlyList<string>? provisions, List<string> before, CancellationToken ct)
    {
        if (provisions is null) return ([], []);
        var added = provisions.Where(k => !before.Contains(k)).ToList();
        var removed = before.Where(k => !provisions.Contains(k)).ToList();
        var keys = added.Concat(removed).ToList();
        var labels = await db.Provisions.Where(p => keys.Contains(p.StableKey)).ToDictionaryAsync(p => p.StableKey, p => p.RefLabel, ct);
        return ([.. added.Select(k => new ProposalCitedProvision(k, labels.GetValueOrDefault(k, "")))],
            [.. removed.Select(k => new ProposalCitedProvision(k, labels.GetValueOrDefault(k, "")))]);
    }

    /// <summary>A record's translations beside the originals they were made from (D-129), as the library holds them now.</summary>
    private async Task<ProposalDetail> TranslationsDetail(ProposalDetail basic, TranslationsPayload payload, CancellationToken ct)
    {
        var record = await checks.FindRecordTexts(payload.Target, payload.Key, null, ct);
        static LocalizedText? Original(Dictionary<string, string> texts, string language, bool asked) =>
            asked && texts.TryGetValue(language, out var text) ? new LocalizedText(text, language, true, false) : null;
        return record is null ? basic : basic with
        {
            InstrumentShortName = record.ShortName,
            OriginalTitle = Original(record.Titles, record.TitleOriginal, payload.Titles is { Count: > 0 }),
            OriginalSummary = Original(record.Summaries, record.SummaryOriginal, payload.Summaries is { Count: > 0 }),
        };
    }

    public static TenantProposalRow TenantRow(Proposal p) => new(p.Id, p.Kind, p.Status, p.Title, p.CreatedAt);

    public static PrivateProposalRow PrivateRow(Proposal p, Guid? readerId) => new(p.Id, p.Kind, p.Status, p.Title, p.Origin,
        p.ProposedByUserId is not null && p.ProposedByUserId == readerId, JsonElement.Parse(p.Payload),
        JsonSerializer.Deserialize<Dictionary<string, string>>(p.FieldSources) ?? [], p.SourceUrl, p.CreatedAt);

    // --- What reached the library (PRO-03, INV-04, FP-03) ---

    private sealed record Guard(Guid[] Terms, Guid[] Dimensions, Guid[] Allowed);

    private sealed record ScopeTerm(Guid ObligationId, Guid TermId);

    /// <summary>What changed in the library since the reader's bookmark, grouped by the organisation's own day, newest
    /// first. A change to a shared list, a new instrument and a provision are never cut by the footprint; a duty is,
    /// unless `outsideFootprint`. Every row is named by the library's own wording, never the proposal's.</summary>
    public async Task<LibraryUpdatesPage> Updates(Caller caller, IReadOnlyList<string> order, string? kind, bool outsideFootprint, int limit, int offset, CancellationToken ct)
    {
        var bookmark = caller.UserId is { } userId
            ? await db.Memberships.Where(m => m.UserId == userId).Select(m => m.LastVisitAt).FirstOrDefaultAsync(ct)
            : null;
        var since = bookmark ?? clock.GetUtcNow().UtcDateTime.AddDays(-settings.UpdatesDefaultDays);
        string[] hidden = [Kinds.NewInstrumentSummary, Kinds.NewTranslations];
        var all = await db.Proposals.Include(p => p.ProposedByAgent).Include(p => p.ReviewedByAgent)
            .Where(p => p.Status == "approved" && p.AppliedAt >= since && !hidden.Contains(p.Kind))
            .Where(p => kind == null || kind == "" || p.Kind == kind)
            .OrderByDescending(p => p.AppliedAt).ThenByDescending(p => p.Id).ToListAsync(ct);
        var ids = all.Select(p => p.Id).ToList();
        var versions = (await db.ObligationVersions.Where(v => v.AppliedByProposalId != null && ids.Contains(v.AppliedByProposalId.Value)).ToListAsync(ct))
            .GroupBy(v => v.AppliedByProposalId!.Value).ToDictionary(g => g.Key, g => g.First());
        var duties = new Dictionary<Guid, Guid>();
        foreach (var p in all)
        {
            if (p.TargetId is { } target && p.TargetType == Kinds.ObligationTarget) duties[p.Id] = target;
            else if (p.Kind == Kinds.NewObligation && versions.TryGetValue(p.Id, out var created)) duties[p.Id] = created.ObligationId;
        }
        var verdicts = await Verdicts([.. duties.Values.Distinct()], order, ct);
        var kept = outsideFootprint ? all : all.Where(p =>
            duties.TryGetValue(p.Id, out var duty) ? verdicts.GetValueOrDefault(duty).Inside
                : p.TargetType != Kinds.ObligationTarget && p.Kind != Kinds.NewObligation).ToList();
        var page = kept.Skip(offset).Take(limit).ToList();
        var headings = await Headings([.. page.Where(p => duties.ContainsKey(p.Id)).Select(p => duties[p.Id]).Distinct()], order, ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await db.Organisations.Select(o => o.Timezone).SingleOrDefaultAsync(ct) ?? "Europe/Stockholm");
        var days = new List<(DateOnly Date, List<LibraryUpdateRow> Items)>();
        foreach (var p in page)
        {
            var applied = JsonNode.Parse(p.CorrectedPayload ?? p.Payload);
            var duty = duties.TryGetValue(p.Id, out var d) ? d : (Guid?)null;
            var version = versions.GetValueOrDefault(p.Id);
            var listName = applied?["list"]?.GetValue<string>() ?? applied?["dimension"]?.GetValue<string>();
            var key = applied?["key"]?.GetValue<string>();
            var target = duty is { } dutyId && headings.TryGetValue(dutyId, out var heading) ? heading : null;
            var verdict = duty is { } inForce && verdicts.TryGetValue(inForce, out var found) ? found : (true, []);
            var row = new LibraryUpdateRow(
                p.Id, p.Kind, p.AppliedAt!.Value,
                version?.EffectiveFrom is { } from ? new PartialDate(from, version.EffectiveFromPrecision) : null,
                version?.VersionNumber, target,
                p.Kind == Kinds.NewInstrument && key is not null ? await NewInstrument(key, ct) : null,
                duty is null ? listName : null,
                p.TargetId is null && listName is not null && key is not null ? await VocabularyRef(listName, key, order, ct) : null,
                verdict.Inside, verdict.Outside,
                p.ReviewedByAgentId is not null ? "agent" : "user",
                p.ReviewedByAgent is null ? null : new AgentRef(p.ReviewedByAgent.Id, p.ReviewedByAgent.Key),
                p.ProposedByAgent is null ? null : new AgentRef(p.ProposedByAgent.Id, p.ProposedByAgent.Key));
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(p.AppliedAt.Value, DateTimeKind.Utc), zone));
            if (days.Count == 0 || days[^1].Date != day) days.Add((day, []));
            days[^1].Items.Add(row);
        }
        return new LibraryUpdatesPage(since, [.. days.Select(d => new LibraryUpdateDay(d.Date, d.Items))], kept.Count);
    }

    private async Task<LibraryUpdateInstrument?> NewInstrument(string key, CancellationToken ct) =>
        await db.Instruments.Where(i => i.StableKey == key)
            .Select(i => new LibraryUpdateInstrument(i.Id, i.ShortName, i.OfficialRef)).FirstOrDefaultAsync(ct);

    /// <summary>The row a vocabulary change touched, labelled as the list labels it today: a row of a shared list, or a term of a dimension.</summary>
    private async Task<VocabRef?> VocabularyRef(string listName, string key, IReadOnlyList<string> order, CancellationToken ct)
    {
        if (VocabularyLists.Find(listName) is { } list)
        {
            var rows = await db.Database.SqlQueryRaw<VocabularyKey>(ListSql.Of($"SELECT id AS \"Id\", kind AS \"Kind\" FROM {list.Name} WHERE key = {{0}}"), key).ToListAsync(ct);
            if (rows.Count == 0) return null;
            var labels = await VocabularyLists.Labels(db, list, rows[0].Id, ct);
            return new VocabRef(key, rows[0].Kind, LabelOf([.. labels.Select(l => (l.Language, l.Text, l.IsOriginal))], order, key));
        }
        var term = await db.TaxonomyTerms.Where(t => t.Dimension.Key == listName && t.Key == key).Select(t => t.Id).FirstOrDefaultAsync(ct);
        if (term == Guid.Empty) return null;
        return (await TermRefs([term], order, ct))[term];
    }

    private sealed record VocabularyKey(Guid Id, string? Kind);

    private async Task<Dictionary<Guid, VocabRef>> TermRefs(IReadOnlyCollection<Guid> ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        var terms = await db.TaxonomyTerms.Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Key }).ToListAsync(ct);
        var labels = (await db.TaxonomyTermLabels.Where(l => ids.Contains(l.TermId)).ToListAsync(ct)).ToLookup(l => l.TermId);
        return terms.ToDictionary(t => t.Id, t => new VocabRef(t.Key, null, LabelOf([.. labels[t.Id].Select(l => (l.Language, l.Text, l.IsOriginal))], order, t.Key)));
    }

    /// <summary>Whether each duty reaches the organisation, and the facets that would hide it: in a footprint-guarded
    /// dimension where the duty carries terms, one of them must be in the footprint (`taxonomy_footprint_guard()`).
    /// A duty's scope is its own terms, its instrument's regime and the jurisdictions the instrument reaches.</summary>
    private async Task<Dictionary<Guid, (bool Inside, IReadOnlyList<OutsideReason> Outside)>> Verdicts(IReadOnlyCollection<Guid> duties, IReadOnlyList<string> order, CancellationToken ct)
    {
        if (duties.Count == 0) return [];
        var ids = duties.ToArray();
        var scope = await db.Database.SqlQuery<ScopeTerm>($"""
            WITH o AS (SELECT o.id, i.regime_id, i.jurisdiction_id FROM obligation o JOIN instrument i ON i.id = o.instrument_id WHERE o.id = ANY({ids}))
            SELECT o.id AS "ObligationId", ot.term_id AS "TermId" FROM o JOIN obligation_term ot ON ot.obligation_id = o.id
            UNION SELECT o.id, o.regime_id FROM o
            UNION SELECT o.id, t.id FROM o JOIN jurisdiction j ON j.id = o.jurisdiction_id OR j.parent_id = o.jurisdiction_id
                JOIN taxonomy_term t ON t.jurisdiction_id = j.id
            """).ToListAsync(ct);
        var guard = (await db.Database.SqlQuery<Guard>($"SELECT terms AS \"Terms\", dimensions AS \"Dimensions\", allowed AS \"Allowed\" FROM taxonomy_footprint_guard()").ToListAsync(ct))[0];
        var dimensionOf = guard.Terms.Select((term, i) => (term, guard.Dimensions[i])).ToDictionary(p => p.term, p => p.Item2);
        var allowed = guard.Allowed.ToHashSet();
        var byDuty = scope.ToLookup(s => s.ObligationId, s => s.TermId);
        var outside = duties.ToDictionary(id => id, id => byDuty[id].Where(dimensionOf.ContainsKey).GroupBy(t => dimensionOf[t])
            .Where(g => !g.Any(allowed.Contains)).ToList());
        var dimensionIds = outside.Values.SelectMany(g => g.Select(x => x.Key)).Distinct().ToList();
        var dimensions = await db.TermDimensions.Where(d => dimensionIds.Contains(d.Id)).ToListAsync(ct);
        var dimensionLabels = (await db.TermDimensionLabels.Where(l => dimensionIds.Contains(l.VocabularyId)).ToListAsync(ct)).ToLookup(l => l.VocabularyId);
        var termRefs = await TermRefs([.. outside.Values.SelectMany(g => g.SelectMany(x => x)).Distinct()], order, ct);
        return outside.ToDictionary(o => o.Key, o => ((bool, IReadOnlyList<OutsideReason>))(o.Value.Count == 0, [.. o.Value
            .Select(g => dimensions.First(d => d.Id == g.Key))
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Key)
            .Select(d => new OutsideReason(
                new VocabRef(d.Key, d.Kind, LabelOf([.. dimensionLabels[d.Id].Select(l => (l.Language, l.Text, l.IsOriginal))], order, d.Key)),
                [.. o.Value.First(g => g.Key == d.Id).Select(t => termRefs[t])]))]));
    }
}
