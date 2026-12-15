using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Home;

/// <summary>
/// Today and the weekly briefing (home/logic.py, home/briefing.py; HOM-01, HOM-02, FP-03).
/// Each panel is filtered by the reader's permissions rather than the page refused. The week
/// is the ISO week in the organisation's time zone, and WeekCases is the one selector of a
/// week's lead, so Today and the briefing can never disagree.
/// </summary>
public sealed class TodayLogic(AppDb db, RoadmapLogic roadmap, HomeSettings settings, TimeProvider clock)
{
    public static DateOnly WeekStartOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The week's open, in-scope cases (stored footprint_match), most urgent first, then by key date with undated last.</summary>
    public async Task<List<(Guid CaseId, Guid ChangeId)>> WeekCases(DateOnly weekStart, int limit, CancellationToken ct)
    {
        var zone = await Org.Zone(db, ct);
        var from = Org.At(weekStart, 0, zone);
        var until = Org.At(weekStart.AddDays(7), 0, zone);
        var rows = await db.ChangeCases.Where(c => c.FootprintMatch && c.Change.FirstSeenAt >= from && c.Change.FirstSeenAt < until && !RoadmapLogic.Finished.Contains(c.Status))
            .OrderBy(c => c.Urgency.Ordinal).ThenBy(c => c.Change.KeyDate == null).ThenBy(c => c.Change.KeyDate).ThenBy(c => c.Id)
            .Take(limit).Select(c => new { c.Id, c.ChangeId }).ToListAsync(ct);
        return rows.Select(r => (r.Id, r.ChangeId)).ToList();
    }

    private async Task<List<WatchChangeRow>> Rows(string[] order, IEnumerable<Guid> changeIds, CancellationToken ct)
    {
        var ids = changeIds.ToList();
        var rows = await WatchRows.Of(db, order, ids, ct);
        return ids.Select(id => rows[id]).ToList();
    }

    public async Task<Home> Today(Caller caller, CancellationToken ct)
    {
        var order = await Org.LanguageOrder(db, caller.UserId, ct);
        var today = await Org.Today(db, clock, ct);
        var watchReader = caller.Has("watch.read");
        var inScope = caller.Has("register.read") ? await roadmap.InScopeEntries(ct) : null;
        var (comingUp, count) = await roadmap.ComingUp(order, settings.HomeComingUpItems, inScope, caller.Has("cases.read"), ct);
        var week = watchReader ? await WeekCases(WeekStartOf(today), settings.BriefingMaxItems, ct) : null;
        return new Home(today, comingUp, count,
            week is { Count: > 0 } ? (await Rows(order, [week[0].ChangeId], ct))[0] : null,
            week?.Count,
            watchReader ? await SourceHealth(order, ct) : null,
            inScope is null ? null : await Standing(inScope, ct));
    }

    private sealed record CoverageRow(Guid Id, string Name, string? Url, Guid KindId, Guid? AuthorityId, string CheckFrequency, bool Active,
        DateTime? LastCheckedAt, string? LastStatus, string? LastError, DateTime? LastOkAt, DateTime? NthSweepAt);

    /// <summary>
    /// The source panel (WAT-01): active sources only, so checked below total always means a
    /// real gap; failed or overdue counts against. Only sweeps count, never a re-check.
    /// </summary>
    public async Task<HomeSourceHealth> SourceHealth(string[] order, CancellationToken ct)
    {
        var rows = await db.Query<CoverageRow>(
            """
            SELECT s.id AS "Id", s.name AS "Name", NULLIF(s.url, '') AS "Url", s.kind_id AS "KindId", s.authority_id AS "AuthorityId",
                   s.check_frequency AS "CheckFrequency", s.active AS "Active", l.checked_at AS "LastCheckedAt", l.status AS "LastStatus", l.error AS "LastError",
                   (SELECT c.checked_at FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' AND c.status = 'ok' ORDER BY c.checked_at DESC, c.id DESC LIMIT 1) AS "LastOkAt",
                   (SELECT c.checked_at FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' ORDER BY c.checked_at DESC, c.id DESC OFFSET @nth LIMIT 1) AS "NthSweepAt"
            FROM source s LEFT JOIN LATERAL (SELECT c.checked_at, c.status, c.error FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep'
                                             ORDER BY c.checked_at DESC, c.id DESC LIMIT 1) l ON TRUE
            WHERE s.active ORDER BY s.name
            """, ("nth", settings.SourceStaleAfterChecks - 1)).ToListAsync(ct);
        var kinds = await Vocab.Refs(db, "source_kind", rows.Select(r => r.KindId), order, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var grace = TimeSpan.FromHours(settings.SourceStaleGraceHours);
        bool Overdue(CoverageRow r)
        {
            if (r.NthSweepAt is { } nth && (r.LastOkAt is null || nth > r.LastOkAt)) return true;
            if (r.LastOkAt is not { } ok) return false;
            var cadence = TimeSpan.FromDays(r.CheckFrequency switch { "daily" => 1, "weekly" => 7, _ => 30 });
            return now - ok > cadence + grace;
        }
        var coverage = rows.Select(r => new WatchSourceCoverage(new WatchSourceOut(r.Id, r.Name, r.Url, kinds[r.KindId], r.AuthorityId, r.CheckFrequency, r.Active),
            r.LastCheckedAt, r.LastStatus ?? "never", string.IsNullOrEmpty(r.LastError) ? null : r.LastError, Overdue(r))).ToList();
        var failed = coverage.Where(c => c.Overdue || c.LastStatus != "ok").ToList();
        return new HomeSourceHealth(coverage.Count - failed.Count, coverage.Count, failed);
    }

    private static readonly string[] WorstFirst = ["gap", "partly", "not_assessed", "compliant"];

    /// <summary>
    /// The standing panel (REG-02, REG-03): one count per in-scope entry that applies (the entry
    /// or any applying entity row; product rows left out), in the worst category of its applying
    /// entity rows, else its own; open or remediating gaps whatever the answer.
    /// </summary>
    public async Task<HomeStanding> Standing(List<Guid> inScope, CancellationToken ct)
    {
        var scopes = (await db.TenantObligationScopes.Where(s => inScope.Contains(s.TenantObligationId) && s.ProductId == null && s.Applicability == "applies")
            .Select(s => new { s.TenantObligationId, s.ComplianceStatus.Kind }).ToListAsync(ct)).ToLookup(s => s.TenantObligationId, s => s.Kind ?? "");
        var entries = await db.TenantObligations.Where(e => inScope.Contains(e.Id)).Select(e => new { e.Id, e.Applicability, e.ComplianceStatus.Kind }).ToListAsync(ct);
        var counts = WorstFirst.ToDictionary(k => k, _ => 0);
        foreach (var e in entries)
        {
            var applying = scopes[e.Id].ToList();
            if (applying.Count == 0 && e.Applicability != "applies") continue;
            var shown = applying.Count > 0 ? applying.OrderBy(k => Array.IndexOf(WorstFirst, k) is var i && i < 0 ? int.MaxValue : i).First() : e.Kind ?? "";
            if (counts.TryGetValue(shown, out var n)) counts[shown] = n + 1;
        }
        var openGaps = await db.Gaps.CountAsync(g => inScope.Contains(g.TenantObligationId) && RoadmapLogic.OpenGaps.Contains(g.Status.Kind!), ct);
        return new HomeStanding(counts.Values.Sum(), counts["compliant"], counts["partly"], counts["gap"], counts["not_assessed"], openGaps);
    }
}
