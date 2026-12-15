using ComplianceWatch.Data;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace ComplianceWatch.Modules.Watch;

internal sealed class DeadlineRow
{
    public string ItemType { get; set; } = "";
    public Guid RecordId { get; set; }
    public DateOnly Date { get; set; }
    public Guid? PersonId { get; set; }
    public Guid? TeamId { get; set; }
    public Guid? EntityId { get; set; }
    public Guid? ObligationId { get; set; }
    public Guid? GapId { get; set; }
    public Guid? LicenceId { get; set; }
    public Guid? LicenceTypeId { get; set; }
    public string? Title { get; set; }
    public Guid? ChangeId { get; set; }
}

/// <summary>
/// The briefing, the roadmap and the upcoming list (HOM-02 to HOM-04, FP-03). Reads only. The
/// regulatory branch lists a change while the organisation has an open case on it whose stored
/// footprint_match says it is in scope (never recomputed) and whose date is ahead; a date stated
/// as a month, quarter or year stays while its period runs (H22). The organisation's own
/// deadlines follow register.read and cases.read; a certificate's dates every reader sees.
/// </summary>
public sealed class HomeLogic(AppDb db, Caller caller, WatchSettings settings, TimeProvider clock, ReadingLogic reading)
{
    internal static readonly string[] Finished = ["closed", "dismissed"];
    private static readonly string[] Kinds = ["all", "regulatory", "internal"];

    /// <summary>Today in the organisation's time zone.</summary>
    internal static async Task<DateOnly> Today(AppDb db, TimeProvider clock, CancellationToken ct) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), await ReadingLogic.Zone(db, ct)).DateTime);

    internal static DateOnly WeekStartOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    internal static string QuarterOf(DateOnly day) => $"{day.Year}-Q{(day.Month - 1) / 3 + 1}";

    // ------------------------------------------------------------------ the briefing (HOM-02)

    /// <summary>The running week, computed live and stored nowhere; emailSentAt stays null.</summary>
    public async Task<HomeBriefing> CurrentBriefing(CancellationToken ct)
    {
        var weekStart = WeekStartOf(await Today(db, clock, ct));
        var cases = await WeekCases(db, reading, weekStart, settings.BriefingMaxItems, ct);
        return await Briefing(weekStart, cases.Select(c => c.ChangeId).ToList(), null, ct);
    }

    /// <summary>A stored week, by its Monday. Any other weekday and a week never stored answer the same 404.</summary>
    public async Task<HomeBriefing> Briefing(DateOnly weekStart, CancellationToken ct)
    {
        if (weekStart.DayOfWeek != DayOfWeek.Monday) throw Problems.NotFound();
        var row = await db.Briefings.FirstOrDefaultAsync(b => b.WeekStart == weekStart, ct) ?? throw Problems.NotFound();
        var changeIds = await db.BriefingItems.Where(i => i.BriefingId == row.Id).OrderBy(i => i.Rank).Select(i => i.Case.ChangeId).ToListAsync(ct);
        return await Briefing(weekStart, changeIds, row.EmailSentAt, ct);
    }

    private async Task<HomeBriefing> Briefing(DateOnly weekStart, List<Guid> changeIds, DateTime? emailSentAt, CancellationToken ct)
    {
        var items = await reading.Rows(await reading.Hits(changeIds, ct), ct);
        var comingUp = await Read("all", null, null, register: false, cases: false, settings.HomeComingUpItems, ct);
        return new HomeBriefing(weekStart, weekStart.AddDays(6), items.FirstOrDefault(), items, comingUp, emailSentAt);
    }

    /// <summary>
    /// The week's open, in-scope cases, most urgent first and then by key date, undated last
    /// (HOM-01, HOM-02): first seen in the ISO week, not closed or dismissed, footprint_match
    /// as stored. The one selector behind the briefing page and its mail.
    /// </summary>
    internal static async Task<List<(Guid CaseId, Guid ChangeId)>> WeekCases(AppDb db, ReadingLogic reading, DateOnly weekStart, int limit, CancellationToken ct)
    {
        var (from, until) = await reading.WeekWindow(weekStart, ct);
        var rows = await db.ChangeCases
            .Where(c => c.FootprintMatch && c.Change.FirstSeenAt >= from && c.Change.FirstSeenAt < until && !Finished.Contains(c.Status))
            .OrderBy(c => c.Urgency.Ordinal).ThenBy(c => c.Change.KeyDate == null).ThenBy(c => c.Change.KeyDate).ThenBy(c => c.Id)
            .Take(limit).Select(c => new { c.Id, c.ChangeId }).ToListAsync(ct);
        return rows.Select(r => (r.Id, r.ChangeId)).ToList();
    }

    // ------------------------------------------------------------------ the roadmap (HOM-03)

    public async Task<HomeRoadmap> Roadmap(string kind, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        Check.OneOf("kind", kind, Kinds);
        var items = await Read(kind, from, to, caller.Has(Permissions.RegisterRead), caller.Has(Permissions.CasesRead), null, ct);
        return new HomeRoadmap(items, items.Select(i => i.Quarter).Distinct().ToList());
    }

    /// <summary>
    /// Every branch the kind names, merged in date order. An earlier from never reopens the
    /// past. With limit, each branch reads at most that many rows and the merge keeps the first.
    /// </summary>
    private async Task<List<HomeRoadmapItem>> Read(string kind, DateOnly? from, DateOnly? to, bool register, bool cases, int? limit, CancellationToken ct)
    {
        var today = await Today(db, clock, ct);
        var since = from is { } f && f > today ? f : today;
        var items = new List<HomeRoadmapItem>();
        if (kind != "internal") items.AddRange(await Regulatory(since, to, limit, ct));
        if (kind != "regulatory") items.AddRange(await Internal(since, to, register, cases, limit, ct));
        items.Sort((a, b) => a.Date != b.Date ? a.Date.CompareTo(b.Date) : string.CompareOrdinal(a.Id, b.Id));
        return limit is { } n ? items.Take(n).ToList() : items;
    }

    private async Task<List<HomeRoadmapItem>> Regulatory(DateOnly since, DateOnly? to, int? limit, CancellationToken ct)
    {
        var month = new DateOnly(since.Year, since.Month, 1);
        var quarter = new DateOnly(since.Year, (since.Month - 1) / 3 * 3 + 1, 1);
        var year = new DateOnly(since.Year, 1, 1);
        var query = db.ChangeCases.Where(c => c.FootprintMatch && !Finished.Contains(c.Status) && c.Change.KeyDate != null
            && (c.Change.KeyDate >= since
                || (c.Change.KeyDatePrecision == "month" && c.Change.KeyDate >= month)
                || (c.Change.KeyDatePrecision == "quarter" && c.Change.KeyDate >= quarter)
                || (c.Change.KeyDatePrecision == "year" && c.Change.KeyDate >= year)));
        if (to is { } end) query = query.Where(c => c.Change.KeyDate <= end);
        query = query.OrderBy(c => c.Change.KeyDate).ThenBy(c => c.Id);
        if (limit is { } n) query = query.Take(n);
        var rows = await query.Select(c => new
        {
            c.Id, c.ChangeId, c.Status, c.UrgencyId, KeyDate = c.Change.KeyDate!.Value, c.Change.KeyDatePrecision, c.Change.KeyDateLabel,
            c.Change.Title, c.Change.SourceLabel,
        }).ToListAsync(ct);
        var urgencies = await WatchRead.Refs(db, WatchRead.Urgency, rows.Select(r => r.UrgencyId), await reading.Order(ct), ct);
        var links = await reading.Links(rows.Select(r => r.ChangeId).ToList(), confirmedOnly: true, ct);
        return rows.Select(r => new HomeRoadmapItem($"change_date:{r.Id}", "regulatory", "change_date", r.KeyDate,
            r.KeyDatePrecision.Length == 0 ? "day" : r.KeyDatePrecision, QuarterOf(r.KeyDate), r.Title, r.KeyDateLabel, r.SourceLabel,
            r.ChangeId, r.Status, urgencies[r.UrgencyId], null, null, links.GetValueOrDefault(r.ChangeId) ?? [])).ToList();
    }

    // The obligations inside the regulatory scope: the obligation's own terms plus its
    // instrument's regime and the jurisdiction terms its rules reach (FP-03, D-28, D-29).
    private const string InScope = """
        WITH in_scope AS (
          SELECT t.id FROM tenant_obligation t
          JOIN obligation o ON o.id = t.obligation_id
          JOIN instrument i ON i.id = o.instrument_id
          WHERE taxonomy_in_footprint(
            ARRAY(SELECT ot.term_id FROM obligation_term ot WHERE ot.obligation_id = o.id)
            || ARRAY(SELECT tt.id FROM taxonomy_term tt LEFT JOIN jurisdiction j ON j.id = tt.jurisdiction_id
                     WHERE tt.id = i.regime_id OR tt.jurisdiction_id = i.jurisdiction_id OR j.parent_id = i.jurisdiction_id))
        )
        """;

    private const string OpenCase = "cc.footprint_match AND cc.status NOT IN ('closed', 'dismissed')";

    // One branch: its columns in DeadlineRow's order, the window on its date, earliest first, at most @limit rows.
    private static string Branch(string type, string id, string date, string person, string team, string entity, string obligation,
        string gap, string licence, string licenceType, string title, string change, string from) =>
        $"""
        (SELECT '{type}' AS "ItemType", {id} AS "RecordId", {date} AS "Date", {person} AS "PersonId", {team} AS "TeamId",
                {entity} AS "EntityId", {obligation} AS "ObligationId", {gap} AS "GapId", {licence} AS "LicenceId",
                {licenceType} AS "LicenceTypeId", {title} AS "Title", {change} AS "ChangeId"
         FROM {from} AND {date} >= @since AND (@to IS NULL OR {date} <= @to)
         ORDER BY 3, 2 LIMIT @limit)
        """;

    private const string NoId = "NULL::uuid";
    private const string NoText = "NULL::text";

    private async Task<List<HomeRoadmapItem>> Internal(DateOnly since, DateOnly? to, bool register, bool cases, int? limit, CancellationToken ct)
    {
        var branches = new List<string>
        {
            Branch("certificate_expiry", "l.id", "l.valid_until", "l.owner_user_id", "l.owner_team_id", "l.org_unit_id", NoId, NoId, "l.id",
                "l.licence_type_id", NoText, NoId, "licence l WHERE l.withdrawn_on IS NULL"),
            Branch("certificate_audit", "l.id", "l.next_audit_on", "l.owner_user_id", "l.owner_team_id", "l.org_unit_id", NoId, NoId, "l.id",
                "l.licence_type_id", NoText, NoId, "licence l WHERE l.withdrawn_on IS NULL"),
        };
        if (cases)
        {
            branches.Add(Branch("internal_deadline", "ia.id", "ia.internal_deadline", "cc.owner_id", NoId, NoId, NoId, NoId, NoId, NoId,
                "c.title::text", "cc.change_id",
                $"impact_assessment ia JOIN change_case cc ON cc.id = ia.case_id JOIN regulatory_change c ON c.id = cc.change_id WHERE {OpenCase}"));
            branches.Add(Branch("action_due", "a.id", "a.due_date", "a.owner_id", NoId, NoId, NoId, NoId, NoId, NoId, "a.title::text", "cc.change_id",
                $"action a JOIN change_case cc ON cc.id = a.case_id WHERE {OpenCase} AND a.done_at IS NULL AND a.removed_at IS NULL"));
        }
        if (register)
        {
            branches.Add(Branch("review_due", "t.id", "t.next_review_date", "t.first_line_owner_id", "t.owner_team_id", NoId, "t.obligation_id",
                NoId, NoId, NoId, NoText, NoId,
                "tenant_obligation t WHERE t.id IN (SELECT id FROM in_scope) AND t.applicability <> 'does_not_apply'"));
            branches.Add(Branch("review_due", "s.id", "s.next_review_date", "s.owner_id", "s.owner_team_id", "s.org_unit_id", "t.obligation_id",
                NoId, NoId, NoId, NoText, NoId,
                "tenant_obligation_scope s JOIN tenant_obligation t ON t.id = s.tenant_obligation_id WHERE t.id IN (SELECT id FROM in_scope)"
                + " AND s.applicability <> 'does_not_apply' AND t.applicability <> 'does_not_apply'"));
            branches.Add(Branch("gap_target", "g.id", "g.target_date", "g.owner_id", "g.owner_team_id", "g.org_unit_id", "t.obligation_id",
                "g.id", NoId, NoId, "g.title::text", NoId,
                "gap g JOIN tenant_obligation t ON t.id = g.tenant_obligation_id JOIN gap_status gs ON gs.id = g.status_id"
                + " WHERE t.id IN (SELECT id FROM in_scope) AND gs.kind IN ('open', 'remediating')"));
            branches.Add(Branch("duty_due", "d.id", "d.due_date", "d.owner_id", "d.owner_team_id", "d.org_unit_id", "t.obligation_id",
                NoId, NoId, NoId, "r.title::text", NoId,
                "duty_occurrence d JOIN tenant_obligation t ON t.id = d.tenant_obligation_id JOIN recurring_duty r ON r.id = d.recurring_duty_id"
                + " WHERE t.id IN (SELECT id FROM in_scope) AND d.status IN ('upcoming', 'in_progress', 'missed')"
                + " AND t.applicability <> 'does_not_apply' AND NOT EXISTS (SELECT 1 FROM tenant_obligation_scope x"
                + " WHERE x.tenant_obligation_id = d.tenant_obligation_id AND x.org_unit_id = d.org_unit_id AND x.applicability = 'does_not_apply')"));
        }
        var sql = (register ? InScope : "") + string.Join("\nUNION ALL\n", branches);
        var rows = await db.Database.SqlQueryRaw<DeadlineRow>(sql,
            new NpgsqlParameter("since", NpgsqlDbType.Date) { Value = since },
            new NpgsqlParameter("to", NpgsqlDbType.Date) { Value = to is { } t ? t : DBNull.Value },
            new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = limit is { } n ? n : DBNull.Value }).ToListAsync(ct);
        return await DeadlineItems(rows, ct);
    }

    /// <summary>The organisation's own dates as roadmap items, names resolved for every branch at once.</summary>
    private async Task<List<HomeRoadmapItem>> DeadlineItems(List<DeadlineRow> rows, CancellationToken ct)
    {
        if (rows.Count == 0) return [];
        var order = await reading.Order(ct);
        var personIds = rows.Select(r => r.PersonId).OfType<Guid>().Distinct().ToList();
        var people = await db.AppUsers.Where(u => personIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => new NamedRef(u.Id, u.Name), ct);
        var entityIds = rows.Select(r => r.EntityId).OfType<Guid>().Distinct().ToList();
        var entities = await db.OrgUnits.Where(u => entityIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => new NamedRef(u.Id, u.Name), ct);
        var teams = await WatchRead.Refs(db, "team", rows.Select(r => r.TeamId).OfType<Guid>(), order, ct);
        var types = await WatchRead.Refs(db, WatchRead.Term, rows.Select(r => r.LicenceTypeId).OfType<Guid>(), order, ct);
        var reviewed = rows.Where(r => r.ItemType == "review_due").Select(r => r.ObligationId).OfType<Guid>().Distinct().ToArray();
        var headings = await WatchRead.Labels(db, "obligation_title", "obligation_id", "language_id", reviewed, ct);
        return rows.Select(r =>
        {
            var title = r.Title
                ?? (r.LicenceTypeId is { } lt ? types[lt].Label : WatchRead.TextOf(headings[r.ObligationId ?? Guid.Empty], order) ?? "");
            var person = r.PersonId is { } p ? people.GetValueOrDefault(p) : null;
            var team = r.TeamId is { } tm ? teams.GetValueOrDefault(tm) : null;
            return new HomeRoadmapItem($"{r.ItemType}:{r.RecordId}", "internal", r.ItemType, r.Date, "day", QuarterOf(r.Date), title, null, null,
                r.ChangeId, null, null, person is null && team is null ? null : new HomeWorkWho(person, team),
                r.ChangeId is not null ? null
                    : new HomeRoadmapSubject(r.EntityId is { } e ? entities.GetValueOrDefault(e) : null, r.ObligationId, r.LicenceId, r.GapId),
                []);
        }).ToList();
    }

    // ------------------------------------------------------------------ upcoming (HOM-04, AGT-02)

    /// <summary>
    /// A person with roadmap.read, or an agent's credential with upcoming:read so a newsletter
    /// run can read the dates it writes about. The 403 names the scope to a credential and the
    /// permission to a person.
    /// </summary>
    private void RequireUpcomingReader()
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.Kind == CallerKind.Machine)
        {
            if (!caller.HasScope(Permissions.Scopes.UpcomingRead))
                throw new ProblemException(403, "scope_missing", $"This credential does not hold the scope {Permissions.Scopes.UpcomingRead}.") { RequiredPermission = Permissions.Scopes.UpcomingRead };
            return;
        }
        if (!caller.Has(Permissions.RoadmapRead))
            throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = Permissions.RoadmapRead };
    }

    /// <summary>
    /// Every active library change still ahead of its date, earliest first; withdrawn,
    /// superseded and undated changes are absent. Library facts only, nothing of the
    /// organisation's. An agent access credential reads only its footprint and entry scope
    /// (ACC-02, ACC-07). The window opens at the server's calendar day.
    /// </summary>
    public async Task<List<HomeUpcomingItem>> Upcoming((int Limit, int Offset) page, CancellationToken ct)
    {
        RequireUpcomingReader();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var confined = caller.AgentAccessId is not null
            ? """
              AND taxonomy_entry_admits(@entry,
                ARRAY(SELECT ct.term_id FROM change_term ct WHERE ct.change_id = c.id AND ct.term_id IS NOT NULL)
                || ARRAY(SELECT t.id FROM taxonomy_term t LEFT JOIN jurisdiction j ON j.id = t.jurisdiction_id
                         WHERE t.jurisdiction_id = a.jurisdiction_id OR j.parent_id = a.jurisdiction_id))
              """
            : "";
        var sql = "SELECT c.id AS \"Value\" FROM regulatory_change c LEFT JOIN authority a ON a.id = c.authority_id"
            + " WHERE c.status = 'active' AND c.key_date >= @today " + confined
            + " ORDER BY c.key_date, c.id LIMIT @limit OFFSET @offset";
        var ids = await db.Database.SqlQueryRaw<Guid>(sql,
            new NpgsqlParameter("today", NpgsqlDbType.Date) { Value = today },
            new NpgsqlParameter("entry", NpgsqlDbType.Uuid) { Value = caller.AgentAccessId is { } e ? e : DBNull.Value },
            new NpgsqlParameter("limit", page.Limit), new NpgsqlParameter("offset", page.Offset)).ToListAsync(ct);
        var rows = await db.RegulatoryChanges.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var order = await reading.Order(ct);
        var types = await WatchRead.Refs(db, WatchRead.ChangeType, rows.Values.Select(c => c.ChangeTypeId), order, ct);
        var urgencies = await WatchRead.Refs(db, WatchRead.Urgency, rows.Values.Select(c => c.SuggestedUrgencyId).OfType<Guid>(), order, ct);
        return ids.Select(id => rows[id]).Select(c => new HomeUpcomingItem(c.Id, c.Title, types[c.ChangeTypeId], c.AuthorityLabel, c.KeyDate!.Value,
            WatchRead.Blank(c.KeyDatePrecision), WatchRead.Blank(c.KeyDateLabel), c.SuggestedUrgencyId is { } u ? urgencies[u] : null, c.SourceUrl)).ToList();
    }
}
