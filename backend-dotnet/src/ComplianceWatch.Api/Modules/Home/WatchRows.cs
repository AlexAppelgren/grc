using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Home;

/// <summary>
/// The watch feed's row for a set of changes (watch/reading.py change_rows): Today and the
/// briefing choose their changes and ask here, so a reform renders one way everywhere. Keyed
/// by change id so the caller keeps its order; a fixed number of queries (NFR-02).
/// </summary>
public static class WatchRows
{
    private sealed record Verdict(Guid Id, bool Inside, bool OwnInside, Guid? WatchedTerm);

    private static string? Origin(DateTime? confirmedAt, Guid? confirmedByAgent) =>
        confirmedAt is null ? null : confirmedByAgent is null ? "user" : "agent";

    public static async Task<Dictionary<Guid, WatchChangeRow>> Of(AppDb db, string[] order, IReadOnlyCollection<Guid> changeIds, CancellationToken ct)
    {
        if (changeIds.Count == 0) return [];
        var ids = changeIds.Distinct().ToArray();
        var changes = await db.RegulatoryChanges.Where(c => ids.Contains(c.Id)).Select(c => new
        {
            c.Id, c.StableKey, c.Title, c.ChangeTypeId, c.ChangeTypeConfidence, c.ChangeTypeSuggested, c.ChangeTypeConfirmedAt,
            c.ChangeTypeConfirmedByAgentId,
            SuggestedAgent = c.ChangeTypeSuggestedByAgent == null ? null : new AgentRef(c.ChangeTypeSuggestedByAgent.Id, c.ChangeTypeSuggestedByAgent.Key),
            ConfirmedAgent = c.ChangeTypeConfirmedByAgent == null ? null : new AgentRef(c.ChangeTypeConfirmedByAgent.Id, c.ChangeTypeConfirmedByAgent.Key),
            c.AuthorityLabel, c.AuthorityId, c.PublishedOn, c.PublishedPrecision, c.KeyDate, c.KeyDatePrecision, c.KeyDateLabel, c.Status,
            c.SuggestedUrgencyId, c.FirstSeenAt,
            Case = c.ChangeCase == null ? null : new
            {
                c.ChangeCase.Id, c.ChangeCase.Status, c.ChangeCase.UrgencyId, c.ChangeCase.UrgencyConfirmed, c.ChangeCase.OwnerId, c.ChangeCase.FootprintMatch,
                c.ChangeCase.SoWhatText, c.ChangeCase.SoWhatConfirmed, c.ChangeCase.SoWhatConfirmedAt,
                SoWhatConfirmedByName = c.ChangeCase.SoWhatConfirmedBy == null ? null : c.ChangeCase.SoWhatConfirmedBy.Name, c.ChangeCase.SubStatusId,
            },
        }).ToListAsync(ct);
        var links = await db.ChangeTerms.Where(t => ids.Contains(t.ChangeId))
            .OrderBy(t => t.Flag == null ? (int?)null : t.Flag.SortOrder).ThenBy(t => t.Term == null ? (int?)null : t.Term.SortOrder).ThenBy(t => t.Id)
            .Select(t => new
            {
                t.ChangeId, t.FlagId, t.TermId, t.Confidence, t.Suggested, t.ConfirmedAt, t.ConfirmedByAgentId,
                SuggestedAgent = t.SuggestedByAgent == null ? null : new AgentRef(t.SuggestedByAgent.Id, t.SuggestedByAgent.Key),
                ConfirmedAgent = t.ConfirmedByAgent == null ? null : new AgentRef(t.ConfirmedByAgent.Id, t.ConfirmedByAgent.Key),
            }).ToListAsync(ct);
        var verdicts = (await db.Query<Verdict>(
            $"""
            SELECT c.id AS "Id", taxonomy_in_footprint({Scope.OfChange("c")}) AS "Inside", taxonomy_in_footprint({Scope.OfChange("c", false)}) AS "OwnInside",
              (SELECT t.id FROM taxonomy_term t, authority a WHERE a.id = c.authority_id
                 AND (t.jurisdiction_id = a.jurisdiction_id OR t.jurisdiction_id IN (SELECT j.id FROM jurisdiction j WHERE j.parent_id = a.jurisdiction_id))
                 AND t.jurisdiction_id IN (SELECT w.jurisdiction_id FROM watched_market w) ORDER BY t.sort_order, t.key LIMIT 1) AS "WatchedTerm"
            FROM regulatory_change c WHERE c.id = ANY(@ids)
            """, ("ids", ids)).ToListAsync(ct)).ToDictionary(v => v.Id);
        Guid? Market(Guid id) => verdicts[id] is { Inside: false, OwnInside: true, WatchedTerm: { } t } ? t : null;

        var flags = await Vocab.Refs(db, "flag", links.Where(l => l.FlagId is not null).Select(l => l.FlagId!.Value), order, ct);
        var terms = await Vocab.Refs(db, "taxonomy_term",
            links.Where(l => l.FlagId is null && l.TermId is not null).Select(l => l.TermId!.Value).Concat(ids.Select(Market).OfType<Guid>()), order, ct);
        var urgencies = await Vocab.Refs(db, "urgency", changes.Select(c => c.SuggestedUrgencyId).Concat(changes.Select(c => c.Case?.UrgencyId)).OfType<Guid>(), order, ct, withKind: false);
        var types = await Vocab.Refs(db, "change_type", changes.Select(c => c.ChangeTypeId), order, ct);
        var subStatuses = await Vocab.Refs(db, "case_sub_status", changes.Select(c => c.Case?.SubStatusId).OfType<Guid>(), order, ct);
        var caseIds = changes.Where(c => c.Case is not null).Select(c => c.Case!.Id).ToList();
        var decisions = (await db.CaseObligationLinks.Where(l => caseIds.Contains(l.CaseId)).OrderBy(l => l.Id)
                .Select(l => new { l.CaseId, l.ObligationId, l.Decision, l.DecidedAt, Name = l.DecidedBy == null ? null : l.DecidedBy.Name }).ToListAsync(ct))
            .ToLookup(l => l.CaseId, l => new WatchCaseObligationDecision(l.ObligationId, l.Decision, l.DecidedAt, l.Name));

        WatchFact Fact(VocabRef r, decimal? confidence, bool suggested, DateTime? at, Guid? agent, AgentRef? by, AgentRef? confirmedBy) =>
            new(r, confidence is null ? null : (double)confidence, suggested, Origin(at, agent), by, confirmedBy);

        return changes.ToDictionary(c => c.Id, c => new WatchChangeRow(
            c.Id, c.StableKey, c.Title,
            Fact(types[c.ChangeTypeId], c.ChangeTypeConfidence, c.ChangeTypeSuggested, c.ChangeTypeConfirmedAt, c.ChangeTypeConfirmedByAgentId, c.SuggestedAgent, c.ConfirmedAgent),
            c.AuthorityLabel, c.AuthorityId, c.PublishedOn, c.PublishedPrecision, c.KeyDate, c.KeyDatePrecision,
            string.IsNullOrEmpty(c.KeyDateLabel) ? null : c.KeyDateLabel, c.Status,
            links.Where(l => l.ChangeId == c.Id && l.FlagId is { } f).Select(l => Fact(flags[l.FlagId!.Value], l.Confidence, l.Suggested, l.ConfirmedAt, l.ConfirmedByAgentId, l.SuggestedAgent, l.ConfirmedAgent)).ToList(),
            links.Where(l => l.ChangeId == c.Id && l.FlagId is null && l.TermId is not null).Select(l => Fact(terms[l.TermId!.Value], l.Confidence, l.Suggested, l.ConfirmedAt, l.ConfirmedByAgentId, l.SuggestedAgent, l.ConfirmedAgent)).ToList(),
            c.SuggestedUrgencyId is { } su ? urgencies[su] : null,
            verdicts[c.Id].Inside,
            Market(c.Id) is { } m ? terms[m] : null,
            c.FirstSeenAt,
            c.Case is not { } k ? null : new WatchChangeCase(k.Id, k.Status, urgencies[k.UrgencyId], k.UrgencyConfirmed, k.OwnerId, k.FootprintMatch,
                string.IsNullOrEmpty(k.SoWhatText) ? null : k.SoWhatText, k.SoWhatConfirmed, k.SoWhatConfirmedAt, k.SoWhatConfirmedByName,
                decisions[k.Id].ToList(), k.SubStatusId is { } s ? subStatuses[s] : null)));
    }

    /// <summary>The confirmed obligation links of these changes, most confident first (WAT-04, D-74).</summary>
    public static async Task<ILookup<Guid, WatchObligationLink>> ConfirmedLinks(AppDb db, string[] order, IReadOnlyCollection<Guid> changeIds, CancellationToken ct)
    {
        var ids = changeIds.Distinct().ToList();
        var links = await db.ChangeObligations.Where(l => ids.Contains(l.ChangeId) && l.ConfirmedAt != null)
            .OrderByDescending(l => l.Confidence.HasValue).ThenByDescending(l => l.Confidence).ThenBy(l => l.Obligation.StableKey)
            .Select(l => new
            {
                l.ChangeId, l.ObligationId, l.Obligation.Instrument.ShortName, l.Obligation.Instrument.OfficialRef, l.Obligation.RefLabel, l.Origin, l.Confidence,
                l.ConfirmedAt, l.ConfirmedByAgentId,
                SuggestedAgent = l.SuggestedByAgent == null ? null : new AgentRef(l.SuggestedByAgent.Id, l.SuggestedByAgent.Key),
                ConfirmedAgent = l.ConfirmedByAgent == null ? null : new AgentRef(l.ConfirmedByAgent.Id, l.ConfirmedByAgent.Key),
            }).ToListAsync(ct);
        var titles = await Titles(db, order, links.Select(l => l.ObligationId), ct);
        return links.ToLookup(l => l.ChangeId, l => new WatchObligationLink(l.ObligationId, titles.GetValueOrDefault(l.ObligationId, ""),
            ShortNames.Shown(l.ShortName, l.OfficialRef), l.RefLabel, l.Origin, l.Confidence is null ? null : (double)l.Confidence, true,
            Origin(l.ConfirmedAt, l.ConfirmedByAgentId), l.SuggestedAgent, l.ConfirmedAgent));
    }

    private sealed record TitleRow(Guid Id, string Title);

    /// <summary>Obligation titles in the reader's order, then the original, else empty (library obligation_headings).</summary>
    public static async Task<Dictionary<Guid, string>> Titles(AppDb db, string[] order, IEnumerable<Guid> obligationIds, CancellationToken ct)
    {
        var ids = obligationIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        return (await db.Query<TitleRow>(
            """
            SELECT o.id AS "Id", COALESCE((SELECT t.text FROM obligation_title t WHERE t.obligation_id = o.id
              ORDER BY array_position(@order::text[], t.language_id::text) NULLS LAST, t.is_original DESC, t.id LIMIT 1), '') AS "Title"
            FROM obligation o WHERE o.id = ANY(@ids)
            """, ("ids", ids), ("order", order)).ToListAsync(ct)).ToDictionary(t => t.Id, t => t.Title);
    }
}
