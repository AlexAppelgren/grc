using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Cases;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Watch;

/// <summary>The feed's filters, as the query string states them.</summary>
public sealed record WatchChangeQuery(
    string Tab, string? Status, string? Urgency, IReadOnlyList<Guid> TermId, string? ChangeType, Guid? OwnerId,
    string Footprint, DateOnly? Week, bool? UnconfirmedSoWhat, string? Q);

internal sealed class FeedHit
{
    public Guid Id { get; set; }
    public bool Inside { get; set; }
    public Guid? Market { get; set; }
}

/// <summary>
/// The watch reads (WAT-02 to WAT-04, CAS-01, FP-03, FP-04): the feed, one change, an
/// obligation's related changes and the library team's queue. Nothing is a settled fact until
/// confirmed; inFootprint says only that a change deserves attention, never that it applies
/// or that anyone complies (REG-01, REG-02). A change's scope is its own terms plus the
/// jurisdiction terms its authority reaches, derived at match time by the database's
/// footprint function (FP-04, D-28, D-29).
/// </summary>
public sealed class ReadingLogic(AppDb db, Caller caller, WatchSettings settings, Platform.Settings platform)
{
    private static readonly string[] Tabs = ["all", "new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed"];
    private static readonly string[] Statuses = ["active", "superseded", "withdrawn"];
    private IReadOnlyList<string>? order;

    internal async Task<IReadOnlyList<string>> Order(CancellationToken ct) => order ??= await WatchRead.LanguageOrder(db, caller, ct);

    // ------------------------------------------------------------------ the feed

    // One row per change with the organisation's case, its own terms, the terms its authority's
    // jurisdiction reaches, and the first reached term that mirrors a watched market.
    private const string FeedBase = """
        WITH f AS (
          SELECT c.id, c.key_date, c.first_seen_at, c.title, c.summary, c.status, c.change_type_id, c.suggested_urgency_id,
                 cc.id AS case_id, cc.status AS case_status, cc.urgency_id AS case_urgency_id, cc.owner_id, cc.so_what_confirmed,
                 ARRAY(SELECT ct.term_id FROM change_term ct WHERE ct.change_id = c.id AND ct.term_id IS NOT NULL) AS own,
                 ARRAY(SELECT t.id FROM taxonomy_term t LEFT JOIN jurisdiction j ON j.id = t.jurisdiction_id
                       WHERE t.jurisdiction_id = a.jurisdiction_id OR j.parent_id = a.jurisdiction_id) AS reached,
                 (SELECT t.id FROM taxonomy_term t LEFT JOIN jurisdiction j ON j.id = t.jurisdiction_id
                   WHERE (t.jurisdiction_id = a.jurisdiction_id OR j.parent_id = a.jurisdiction_id)
                     AND t.jurisdiction_id IN (SELECT w.jurisdiction_id FROM watched_market w)
                   ORDER BY t.sort_order, t.key LIMIT 1) AS watched
                 {0}
          FROM regulatory_change c
          LEFT JOIN change_case cc ON cc.change_id = c.id
          LEFT JOIN authority a ON a.id = c.authority_id
          {1}
        ), s AS (
          SELECT f.*, taxonomy_in_footprint(f.own || f.reached) AS inside, taxonomy_in_footprint(f.own) AS own_inside FROM f
        )
        """;

    public async Task<WatchChangePage> List(WatchChangeQuery query, (int Limit, int Offset) page, CancellationToken ct)
    {
        Check.OneOf("tab", query.Tab, Tabs);
        if (query.Status is not null) Check.OneOf("status", query.Status, Statuses);
        Check.OneOf("footprint", query.Footprint, ["in", "all", "watched"]);
        Check.Optional("urgency", query.Urgency, 80);
        Check.Optional("changeType", query.ChangeType, 80);
        Check.Optional("q", query.Q, 200);
        Check.Items("termId", query.TermId, 50);
        var where = new List<string>();
        var args = new List<NpgsqlParameter>();
        void Add(string condition, string name, object value)
        {
            where.Add(condition);
            args.Add(new NpgsqlParameter(name, value));
        }
        if (query.Tab != "all") Add("s.case_status = @tab", "tab", query.Tab);
        if (query.Status is not null) Add("s.status = @status", "status", query.Status);
        if (query.Urgency is not null)
            Add("((s.case_id IS NOT NULL AND EXISTS (SELECT 1 FROM urgency u WHERE u.id = s.case_urgency_id AND u.key = @urgency))"
                + " OR (s.case_id IS NULL AND EXISTS (SELECT 1 FROM urgency u WHERE u.id = s.suggested_urgency_id AND u.key = @urgency)))", "urgency", query.Urgency);
        if (query.ChangeType is not null) Add("EXISTS (SELECT 1 FROM change_type t WHERE t.id = s.change_type_id AND t.key = @changeType)", "changeType", query.ChangeType);
        if (query.OwnerId is not null) Add("s.owner_id = @owner", "owner", query.OwnerId.Value);
        if (query.TermId.Count > 0) Add("EXISTS (SELECT 1 FROM change_term ct WHERE ct.change_id = s.id AND ct.term_id = ANY(@terms))", "terms", query.TermId.ToArray());
        if (query.Week is { } week)
        {
            var (from, until) = await WeekWindow(week, ct);
            Add("s.first_seen_at >= @seenFrom", "seenFrom", from);
            Add("s.first_seen_at < @seenUntil", "seenUntil", until);
        }
        if (query.UnconfirmedSoWhat is { } unconfirmed) Add("s.so_what_confirmed = @soWhat", "soWhat", !unconfirmed);
        if (query.Q is { Length: > 0 } q) Add("(s.title ILIKE @q OR s.summary ILIKE @q)", "q", Like(q));
        if (query.Footprint == "in") where.Add("s.inside");
        else if (query.Footprint == "watched") where.Add("s.watched IS NOT NULL AND s.own_inside AND NOT s.inside");
        var (hits, total) = await Feed("", "", where, "s.key_date DESC NULLS LAST, s.first_seen_at DESC, s.id", args, page, ct);
        return new WatchChangePage(await Rows(hits, ct), total);
    }

    /// <summary>The ISO week a date falls in, Monday to Sunday, in the organisation's time zone, as UTC instants.</summary>
    internal async Task<(DateTime From, DateTime Until)> WeekWindow(DateOnly day, CancellationToken ct)
    {
        var zone = await Zone(db, ct);
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var start = TimeZoneInfo.ConvertTimeToUtc(monday.ToDateTime(TimeOnly.MinValue), zone);
        return (start, TimeZoneInfo.ConvertTimeToUtc(monday.AddDays(7).ToDateTime(TimeOnly.MinValue), zone));
    }

    internal static async Task<TimeZoneInfo> Zone(AppDb db, CancellationToken ct) =>
        TimeZoneInfo.FindSystemTimeZoneById(await db.Organisations.Select(o => o.Timezone).SingleAsync(ct));

    private static string Like(string q) =>
        "%" + q.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    /// <summary>One page of feed hits and the total. The SQL text is built from fixed fragments only; every value is a parameter.</summary>
    private async Task<(List<FeedHit> Hits, int Total)> Feed(string extraColumns, string extraJoin, List<string> where, string orderBy,
        List<NpgsqlParameter> args, (int Limit, int Offset) page, CancellationToken ct)
    {
        var cte = FeedBase.Replace("{0}", extraColumns, StringComparison.Ordinal).Replace("{1}", extraJoin, StringComparison.Ordinal);
        var filter = where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "";
        var countSql = cte + " SELECT count(*)::int AS \"Value\" FROM s" + filter;
        var total = await db.Database.SqlQueryRaw<int>(countSql, Clone(args)).SingleAsync(ct);
        var pageSql = cte + " SELECT s.id AS \"Id\", s.inside AS \"Inside\", CASE WHEN NOT s.inside AND s.own_inside THEN s.watched END AS \"Market\" FROM s"
            + filter + $" ORDER BY {orderBy} LIMIT @limit OFFSET @offset";
        var pageArgs = Clone(args).Append(new NpgsqlParameter("limit", page.Limit)).Append(new NpgsqlParameter("offset", page.Offset)).ToArray();
        var hits = await db.Database.SqlQueryRaw<FeedHit>(pageSql, pageArgs).ToListAsync(ct);
        return (hits, total);
    }

    private static object[] Clone(List<NpgsqlParameter> args) => args.Select(a => (object)a.Clone()).ToArray();

    /// <summary>The feed's own rows for these changes, in the order given (WAT-02, HOM-01, HOM-02). Today and the briefing ask here too.</summary>
    internal async Task<List<WatchChangeRow>> Rows(IReadOnlyList<FeedHit> hits, CancellationToken ct)
    {
        var o = await Order(ct);
        var ids = hits.Select(h => h.Id).ToList();
        var changes = await db.RegulatoryChanges.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var cases = await Cases(ids, ct);
        var facts = await Classification(ids, ct);
        var agents = await WatchRead.Agents(db, changes.Values.SelectMany(c => new[] { c.ChangeTypeSuggestedByAgentId, c.ChangeTypeConfirmedByAgentId }), ct);
        var types = await WatchRead.Refs(db, WatchRead.ChangeType, changes.Values.Select(c => c.ChangeTypeId), o, ct);
        var urgencies = await WatchRead.Refs(db, WatchRead.Urgency,
            changes.Values.Select(c => c.SuggestedUrgencyId).Concat(cases.Values.Select(c => (Guid?)c.UrgencyId)).OfType<Guid>(), o, ct);
        var markets = await WatchRead.Refs(db, WatchRead.Term, hits.Select(h => h.Market).OfType<Guid>(), o, ct);
        var subStatuses = await WatchRead.Refs(db, "case_sub_status", cases.Values.Select(c => c.SubStatusId).OfType<Guid>(), o, ct);
        var decisions = await Decisions(cases.Values.Select(c => c.Id).ToList(), ct);
        return hits.Select(h =>
        {
            var c = changes[h.Id];
            var f = facts.GetValueOrDefault(c.Id);
            return new WatchChangeRow(c.Id, c.StableKey, c.Title, TypeFact(c, types, agents), c.AuthorityLabel, c.AuthorityId,
                c.PublishedOn, c.PublishedPrecision, c.KeyDate, c.KeyDatePrecision, WatchRead.Blank(c.KeyDateLabel), c.Status,
                f?.Flags ?? [], f?.Terms ?? [], c.SuggestedUrgencyId is { } su ? urgencies[su] : null, h.Inside,
                h.Market is { } m ? markets[m] : null, c.FirstSeenAt,
                cases.TryGetValue(c.Id, out var cc) ? CaseOf(cc, urgencies, decisions, subStatuses) : null);
        }).ToList();
    }

    internal sealed record CaseColumns(Guid Id, Guid ChangeId, string Status, Guid UrgencyId, bool UrgencyConfirmed, Guid? OwnerId, bool FootprintMatch,
        string SoWhatText, bool SoWhatConfirmed, DateTime? SoWhatConfirmedAt, string? SoWhatConfirmedByName, Guid? SubStatusId);

    private Task<Dictionary<Guid, CaseColumns>> Cases(List<Guid> changeIds, CancellationToken ct) =>
        db.ChangeCases.Where(cc => changeIds.Contains(cc.ChangeId))
            .Select(cc => new CaseColumns(cc.Id, cc.ChangeId, cc.Status, cc.UrgencyId, cc.UrgencyConfirmed, cc.OwnerId, cc.FootprintMatch,
                cc.SoWhatText, cc.SoWhatConfirmed, cc.SoWhatConfirmedAt, cc.SoWhatConfirmedBy == null ? null : cc.SoWhatConfirmedBy.Name, cc.SubStatusId))
            .ToDictionaryAsync(cc => cc.ChangeId, ct);

    private async Task<Dictionary<Guid, List<WatchCaseObligationDecision>>> Decisions(List<Guid> caseIds, CancellationToken ct) =>
        (await db.CaseObligationLinks.Where(l => caseIds.Contains(l.CaseId))
            .Select(l => new { l.CaseId, d = new WatchCaseObligationDecision(l.ObligationId, l.Decision, l.DecidedAt, l.DecidedBy == null ? null : l.DecidedBy.Name) })
            .ToListAsync(ct)).GroupBy(x => x.CaseId).ToDictionary(g => g.Key, g => g.Select(x => x.d).ToList());

    private static WatchChangeCase CaseOf(CaseColumns c, Dictionary<Guid, VocabRef> urgencies,
        Dictionary<Guid, List<WatchCaseObligationDecision>> decisions, Dictionary<Guid, VocabRef> subStatuses) =>
        new(c.Id, c.Status, urgencies.GetValueOrDefault(c.UrgencyId), c.UrgencyConfirmed, c.OwnerId, c.FootprintMatch, WatchRead.Blank(c.SoWhatText),
            c.SoWhatConfirmed, c.SoWhatConfirmedAt, c.SoWhatConfirmedByName, decisions.GetValueOrDefault(c.Id) ?? [],
            c.SubStatusId is { } s ? subStatuses[s] : null);

    // ------------------------------------------------------------------ facts and links

    internal sealed record Facts(List<WatchFact> Flags, List<WatchFact> Terms, List<VocabRef> FlagRefs, List<VocabRef> TermRefs, int Unconfirmed);

    /// <summary>The flags and scope terms of these changes with their provenance, labelled, grouped by change.</summary>
    internal async Task<Dictionary<Guid, Facts>> Classification(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var o = await Order(ct);
        var links = await db.ChangeTerms.Where(t => ids.Contains(t.ChangeId))
            .OrderBy(t => t.Flag == null ? (int?)null : t.Flag.SortOrder).ThenBy(t => t.Term == null ? (int?)null : t.Term.SortOrder).ThenBy(t => t.Id)
            .ToListAsync(ct);
        var flagRefs = await WatchRead.Refs(db, WatchRead.Flag, links.Select(l => l.FlagId).OfType<Guid>(), o, ct);
        var termRefs = await WatchRead.Refs(db, WatchRead.Term, links.Select(l => l.TermId).OfType<Guid>(), o, ct);
        var agents = await WatchRead.Agents(db, links.SelectMany(l => new[] { l.SuggestedByAgentId, l.ConfirmedByAgentId }), ct);
        return links.GroupBy(l => l.ChangeId).ToDictionary(g => g.Key, g =>
        {
            WatchFact Fact(ChangeTerm l, VocabRef r) => new(r, (double?)l.Confidence, l.Suggested, WatchRead.ConfirmedOrigin(l.ConfirmedAt, l.ConfirmedByAgentId),
                WatchRead.Agent(agents, l.SuggestedByAgentId), WatchRead.Agent(agents, l.ConfirmedByAgentId));
            var flags = g.Where(l => l.FlagId is not null).ToList();
            var terms = g.Where(l => l.TermId is not null).ToList();
            return new Facts(flags.Select(l => Fact(l, flagRefs[l.FlagId!.Value])).ToList(), terms.Select(l => Fact(l, termRefs[l.TermId!.Value])).ToList(),
                flags.Select(l => flagRefs[l.FlagId!.Value]).ToList(), terms.Select(l => termRefs[l.TermId!.Value]).ToList(), g.Count(l => l.Suggested));
        });
    }

    /// <summary>The obligation links of these changes, most confident first, with title, instrument and reference, grouped by change.</summary>
    internal async Task<Dictionary<Guid, List<WatchObligationLink>>> Links(IReadOnlyCollection<Guid> ids, bool confirmedOnly, CancellationToken ct)
    {
        var o = await Order(ct);
        var links = await db.ChangeObligations.Where(l => ids.Contains(l.ChangeId) && (!confirmedOnly || l.ConfirmedAt != null))
            .OrderByDescending(l => l.Confidence.HasValue).ThenByDescending(l => l.Confidence).ThenBy(l => l.Obligation.StableKey)
            .Select(l => new { l, l.Obligation.StableKey, l.Obligation.RefLabel, l.Obligation.Instrument.ShortName, l.Obligation.Instrument.OfficialRef })
            .ToListAsync(ct);
        var obligationIds = links.Select(x => x.l.ObligationId).Distinct().ToArray();
        var titles = await WatchRead.Labels(db, "obligation_title", "obligation_id", "language_id", obligationIds, ct);
        var agents = await WatchRead.Agents(db, links.SelectMany(x => new[] { x.l.SuggestedByAgentId, x.l.ConfirmedByAgentId }), ct);
        return links.GroupBy(x => x.l.ChangeId).ToDictionary(g => g.Key, g => g.Select(x => new WatchObligationLink(
            x.l.ObligationId, WatchRead.TextOf(titles[x.l.ObligationId], o) ?? x.StableKey,
            WatchRead.ShownShortName(x.ShortName, x.OfficialRef, settings.InstrumentShortNameMaxWords), x.RefLabel, x.l.Origin,
            (double?)x.l.Confidence, x.l.ConfirmedAt is not null, WatchRead.ConfirmedOrigin(x.l.ConfirmedAt, x.l.ConfirmedByAgentId),
            WatchRead.Agent(agents, x.l.SuggestedByAgentId), WatchRead.Agent(agents, x.l.ConfirmedByAgentId))).ToList());
    }

    private static WatchFact TypeFact(RegulatoryChange c, Dictionary<Guid, VocabRef> types, Dictionary<Guid, AgentRef> agents) =>
        new(types[c.ChangeTypeId], (double?)c.ChangeTypeConfidence, c.ChangeTypeSuggested,
            WatchRead.ConfirmedOrigin(c.ChangeTypeConfirmedAt, c.ChangeTypeConfirmedByAgentId),
            WatchRead.Agent(agents, c.ChangeTypeSuggestedByAgentId), WatchRead.Agent(agents, c.ChangeTypeConfirmedByAgentId));

    private static WatchChangeDocument DocumentOut(ChangeDocument d) =>
        new(d.Id, d.Url, WatchRead.Blank(d.Title), WatchRead.Blank(d.Publisher), d.FetchedAt, d.IsPrimary, d.IsDuplicate, d.RiskFlags);

    internal static WatchChangeEvent EventOut(ChangeEvent e) =>
        new(e.Id, e.Label, e.EventDate, e.DatePrecision, e.Occurred, e.SortOrder, WatchRead.Blank(e.SourceUrl));

    internal static WatchChangeDocument Document(ChangeDocument d) => DocumentOut(d);

    /// <summary>One change's library half as every reader reads it: facts, timeline, pages and affected obligations. Nothing of a case.</summary>
    internal async Task<WatchChange> ChangeOut(Guid id, CancellationToken ct)
    {
        var o = await Order(ct);
        var c = await db.RegulatoryChanges.FirstAsync(x => x.Id == id, ct);
        var facts = (await Classification([id], ct)).GetValueOrDefault(id);
        var types = await WatchRead.Refs(db, WatchRead.ChangeType, [c.ChangeTypeId], o, ct);
        var urgency = c.SuggestedUrgencyId is { } u ? (await WatchRead.Refs(db, WatchRead.Urgency, [u], o, ct))[u] : null;
        var events = await db.ChangeEvents.Where(e => e.ChangeId == id).OrderBy(e => e.SortOrder).ThenBy(e => e.Id).ToListAsync(ct);
        var documents = await db.ChangeDocuments.Where(d => d.ChangeId == id).OrderByDescending(d => d.IsPrimary).ThenBy(d => d.Url).ToListAsync(ct);
        var links = (await Links([id], false, ct)).GetValueOrDefault(id) ?? [];
        return new WatchChange(c.Id, c.StableKey, c.Title, types[c.ChangeTypeId], c.AuthorityLabel, c.AuthorityId, c.PublishedOn, c.PublishedPrecision,
            c.Summary, WatchRead.Blank(c.SoWhatDraft), urgency, c.KeyDate, c.KeyDatePrecision, WatchRead.Blank(c.KeyDateLabel), WatchRead.Blank(c.RecurrenceRule),
            facts?.FlagRefs ?? [], c.SourceLabel, c.SourceUrl, c.Status, facts?.TermRefs ?? [], events.Select(EventOut).ToList(),
            documents.Select(DocumentOut).ToList(), documents.Count(d => d.IsDuplicate), links, c.Origin, WatchRead.Blank(c.Model), c.AgentRunId, c.FirstSeenAt);
    }

    // ------------------------------------------------------------------ one change

    public async Task<WatchChangeDetail> Get(Guid id, CancellationToken ct)
    {
        var o = await Order(ct);
        var (hits, _) = await Feed("", "", ["s.id = @id"], "s.id", [new NpgsqlParameter("id", id)], (1, 0), ct);
        if (hits.Count == 0) throw Problems.NotFound();
        var c = await db.RegulatoryChanges.FirstAsync(x => x.Id == id, ct);
        var facts = (await Classification([id], ct)).GetValueOrDefault(id);
        var types = await WatchRead.Refs(db, WatchRead.ChangeType, [c.ChangeTypeId], o, ct);
        var agents = await WatchRead.Agents(db, [c.ChangeTypeSuggestedByAgentId, c.ChangeTypeConfirmedByAgentId], ct);
        var cases = await Cases([id], ct);
        var cc = cases.GetValueOrDefault(id);
        var urgencies = await WatchRead.Refs(db, WatchRead.Urgency, new[] { c.SuggestedUrgencyId, cc?.UrgencyId }.OfType<Guid>(), o, ct);
        var events = await db.ChangeEvents.Where(e => e.ChangeId == id).OrderBy(e => e.SortOrder).ThenBy(e => e.Id).ToListAsync(ct);
        var documents = await db.ChangeDocuments.Where(d => d.ChangeId == id).OrderByDescending(d => d.IsPrimary).ThenBy(d => d.Url).ToListAsync(ct);
        WatchCaseWorkflow? workflow = null;
        if (cc is not null)
        {
            var subStatuses = await WatchRead.Refs(db, "case_sub_status", cc.SubStatusId is { } s ? [s] : [], o, ct);
            workflow = await Workflow(CaseOf(cc, urgencies, await Decisions([cc.Id], ct), subStatuses), o, ct);
        }
        return new WatchChangeDetail(c.Id, c.StableKey, c.Title, types[c.ChangeTypeId], TypeFact(c, types, agents), c.AuthorityLabel, c.AuthorityId,
            c.PublishedOn, c.PublishedPrecision, c.Summary, WatchRead.Blank(c.SoWhatDraft), c.SuggestedUrgencyId is { } u ? urgencies[u] : null,
            c.KeyDate, c.KeyDatePrecision, WatchRead.Blank(c.KeyDateLabel), WatchRead.Blank(c.RecurrenceRule), facts?.Flags ?? [], c.SourceLabel, c.SourceUrl,
            c.Status, facts?.Terms ?? [], events.Select(EventOut).ToList(), documents.Select(DocumentOut).ToList(), documents.Count(d => d.IsDuplicate),
            (await Links([id], false, ct)).GetValueOrDefault(id) ?? [], c.Origin, WatchRead.Blank(c.Model), c.AgentRunId, c.FirstSeenAt, hits[0].Inside, workflow);
    }

    /// <summary>The change page's workflow block (CAS-02 to CAS-08): people, reasons, assessment, and the moves the state machine allows the reader.</summary>
    private async Task<WatchCaseWorkflow> Workflow(WatchChangeCase b, IReadOnlyList<string> o, CancellationToken ct)
    {
        var c = await db.ChangeCases.Where(x => x.Id == b.Id).Select(x => new
        {
            x.Status, x.OwnerTeamId, x.TriagedAt, x.DismissedReasonId, x.DismissedAt, x.SignoffRequestedAt, x.SignoffRequestedById, x.CloseReasonId,
            x.ClosedNote, x.ClosedAt, x.Version,
            Owner = x.Owner == null ? null : new NamedRef(x.Owner.Id, x.Owner.Name),
            TriagedBy = x.TriagedBy == null ? null : new NamedRef(x.TriagedBy.Id, x.TriagedBy.Name),
            DismissedBy = x.DismissedBy == null ? null : new NamedRef(x.DismissedBy.Id, x.DismissedBy.Name),
            SignoffRequestedBy = x.SignoffRequestedBy == null ? null : new NamedRef(x.SignoffRequestedBy.Id, x.SignoffRequestedBy.Name),
            SignedOffBy = x.SignedOffBy == null ? null : new NamedRef(x.SignedOffBy.Id, x.SignedOffBy.Name),
            CloseReasonKind = x.CloseReason == null ? null : x.CloseReason.Kind,
            OpenActions = db.CaseActions.Count(a => a.CaseId == x.Id && a.DoneAt == null && a.RemovedAt == null),
            CleanEvidence = db.Evidences.Count(e => e.CaseId == x.Id && e.RemovedAt == null && e.ScanState == "clean"),
            WhySaved = db.ImpactAssessments.Any(i => i.CaseId == x.Id && i.Saved),
        }).FirstAsync(ct);
        var assessment = await db.ImpactAssessments.Where(i => i.CaseId == b.Id).Select(i => new
        {
            i.Applies, i.Why, i.WhatMustChange, i.InternalDeadline, i.EffortId, i.Saved, i.SavedAt, i.Version,
            SavedBy = i.SavedBy == null ? null : new NamedRef(i.SavedBy.Id, i.SavedBy.Name),
        }).FirstOrDefaultAsync(ct);
        var teams = await WatchRead.Refs(db, "team", c.OwnerTeamId is { } t ? [t] : [], o, ct);
        var dismissals = await WatchRead.Refs(db, "dismissal_reason", c.DismissedReasonId is { } d ? [d] : [], o, ct);
        var closes = await WatchRead.Refs(db, "close_reason", c.CloseReasonId is { } r ? [r] : [], o, ct);
        var efforts = await WatchRead.Refs(db, "effort_size", assessment?.EffortId is { } e ? [e] : [], o, ct);
        var allowed = CaseStates.Allowed(c.Status, new CaseStates.Facts(c.WhySaved, c.OpenActions, c.CleanEvidence, c.SignoffRequestedById, caller.UserId, c.CloseReasonKind));
        return new WatchCaseWorkflow(b.Id, b.Category, b.Urgency, b.UrgencyConfirmed, b.OwnerId, b.FootprintMatch, b.SoWhatText, b.SoWhatConfirmed,
            b.SoWhatConfirmedAt, b.SoWhatConfirmedByName, b.ObligationDecisions, b.SubStatus,
            c.Owner, c.OwnerTeamId is { } ot ? teams[ot] : null, c.TriagedBy, c.TriagedAt, c.DismissedReasonId is { } dr ? dismissals[dr] : null,
            c.DismissedBy, c.DismissedAt, c.SignoffRequestedBy, c.SignoffRequestedAt, c.SignedOffBy, c.CloseReasonId is { } cr ? closes[cr] : null,
            WatchRead.Blank(c.ClosedNote), c.ClosedAt,
            assessment is null ? null : new CasesAssessment(assessment.Applies, WatchRead.Blank(assessment.Why), WatchRead.Blank(assessment.WhatMustChange),
                assessment.InternalDeadline, assessment.EffortId is { } ef ? efforts[ef] : null, assessment.Saved, assessment.SavedBy, assessment.SavedAt, assessment.Version),
            c.OpenActions, allowed.Contains("signoff"), allowed, c.Version);
    }

    // ------------------------------------------------------------------ an obligation's changes

    public async Task<WatchObligationChangePage> ObligationChanges(Guid obligationId, (int Limit, int Offset) page, CancellationToken ct)
    {
        if (!await db.Obligations.AnyAsync(x => x.Id == obligationId, ct)) throw Problems.NotFound();
        const string Removed = "EXISTS (SELECT 1 FROM case_obligation_link l WHERE l.case_id = {0} AND l.obligation_id = @ob AND l.decision = 'removed')";
        var (hits, total) = await Feed(", co.confirmed_at IS NOT NULL AS link_confirmed",
            "JOIN change_obligation co ON co.change_id = c.id AND co.obligation_id = @ob",
            ["NOT " + Removed.Replace("{0}", "s.case_id", StringComparison.Ordinal)],
            "s.link_confirmed DESC, s.key_date DESC NULLS LAST, s.first_seen_at DESC, s.id", [new NpgsqlParameter("ob", obligationId)], page, ct);
        var openSql = "SELECT count(*)::int AS \"Value\" FROM change_case cc WHERE cc.status NOT IN ('closed', 'dismissed')"
            + " AND EXISTS (SELECT 1 FROM change_obligation co WHERE co.change_id = cc.change_id AND co.obligation_id = @ob)"
            + " AND NOT " + Removed.Replace("{0}", "cc.id", StringComparison.Ordinal);
        var openCount = await db.Database.SqlQueryRaw<int>(openSql, new NpgsqlParameter("ob", obligationId)).SingleAsync(ct);
        return new WatchObligationChangePage(await Rows(hits, ct), total, openCount);
    }

    // ------------------------------------------------------------------ the library team's queue

    public async Task<WatchConsoleChangePage> Console(string confirmed, Guid? authorityId, string? q, (int Limit, int Offset) page, CancellationToken ct)
    {
        Check.OneOf("confirmed", confirmed, ["false", "all"]);
        Check.Optional("q", q, 200);
        var query = db.RegulatoryChanges.AsQueryable();
        if (confirmed == "false")
            query = query.Where(c => c.ChangeTypeSuggested || db.ChangeTerms.Any(t => t.ChangeId == c.Id && t.Suggested)
                                     || db.ChangeObligations.Any(l => l.ChangeId == c.Id && l.ConfirmedAt == null));
        if (authorityId is not null) query = query.Where(c => c.AuthorityId == authorityId);
        if (q is { Length: > 0 })
        {
            var like = Like(q);
            query = query.Where(c => EF.Functions.ILike(c.Title, like, "\\") || EF.Functions.ILike(c.Summary, like, "\\"));
        }
        var total = await query.CountAsync(ct);
        var ids = await query.OrderByDescending(c => c.FirstSeenAt).ThenBy(c => c.Id).Skip(page.Offset).Take(page.Limit).Select(c => c.Id).ToListAsync(ct);
        return new WatchConsoleChangePage(await ConsoleRows(ids, ct), total);
    }

    internal async Task<WatchConsoleChangeRow> ConsoleRow(Guid id, CancellationToken ct) => (await ConsoleRows([id], ct))[0];

    private async Task<List<WatchConsoleChangeRow>> ConsoleRows(List<Guid> ids, CancellationToken ct)
    {
        var o = await Order(ct);
        var changes = await db.RegulatoryChanges.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var facts = await Classification(ids, ct);
        var links = await Links(ids, false, ct);
        var types = await WatchRead.Refs(db, WatchRead.ChangeType, changes.Values.Select(c => c.ChangeTypeId), o, ct);
        var agents = await WatchRead.Agents(db, changes.Values.SelectMany(c => new[] { c.ChangeTypeSuggestedByAgentId, c.ChangeTypeConfirmedByAgentId }), ct);
        var idArray = ids.ToArray();
        var flagged = (await db.Database.SqlQuery<Guid>($"SELECT DISTINCT change_id AS \"Value\" FROM change_document WHERE change_id = ANY({idArray}) AND cardinality(risk_flags) > 0").ToListAsync(ct)).ToHashSet();
        return ids.Select(id =>
        {
            var c = changes[id];
            var f = facts.GetValueOrDefault(id);
            var l = links.GetValueOrDefault(id) ?? [];
            return new WatchConsoleChangeRow(c.Id, c.StableKey, c.Title, TypeFact(c, types, agents), c.AuthorityLabel, c.AuthorityId, c.PublishedOn,
                c.PublishedPrecision, c.Status, f?.Flags ?? [], f?.Terms ?? [], l,
                (c.ChangeTypeSuggested ? 1 : 0) + (f?.Unconfirmed ?? 0) + l.Count(x => !x.Confirmed), c.FirstSeenAt, flagged.Contains(id));
        }).ToList();
    }

    // ------------------------------------------------------------------ for the home reads

    /// <summary>The feed hit (footprint verdict and market) of each of these changes, in the order given.</summary>
    internal async Task<List<FeedHit>> Hits(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var (hits, _) = await Feed("", "", ["s.id = ANY(@ids)"], "s.id", [new NpgsqlParameter("ids", ids.ToArray())], (ids.Count, 0), ct);
        var byId = hits.ToDictionary(h => h.Id);
        return ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }

    internal int PageSizeMax => platform.PageSizeMax;
}

/// <summary>
/// The case state machine's edges and the guards a read can test (CAS-02 to CAS-08). Copied
/// from the cases rules for the change page's allowed moves; guards on what a move supplies
/// (owner, reason) are left to the move itself.
/// </summary>
internal static class CaseStates
{
    public sealed record Facts(bool WhySaved, int OpenActionCount, int CleanEvidenceCount, Guid? SignoffRequester, Guid? Actor, string? CloseReasonKind);

    private static readonly Dictionary<string, string[]> Transitions = new()
    {
        ["new"] = ["assigned", "dismissed"],
        ["dismissed"] = ["new"],
        ["assigned"] = ["assessing", "closed"],
        ["assessing"] = ["implementing", "closed"],
        ["implementing"] = ["signoff"],
        ["signoff"] = ["implementing", "closed"],
        ["closed"] = ["new"],
    };

    public static List<string> Allowed(string from, Facts f) =>
        Transitions.GetValueOrDefault(from, []).Where(to => (from, to) switch
        {
            ("assessing", "implementing") => f.WhySaved,
            ("implementing", "signoff") => f.OpenActionCount == 0 && f.CleanEvidenceCount >= 1,
            ("signoff", "closed") => f.SignoffRequester is not null && f.Actor is not null && f.Actor != f.SignoffRequester,
            ("closed", "new") => f.CloseReasonKind is "no_action" or "not_applicable",
            _ => true,
        }).ToList();
}
