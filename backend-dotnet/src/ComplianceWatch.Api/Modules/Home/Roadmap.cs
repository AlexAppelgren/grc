using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Home;

public sealed record HomeSettings(
    int HomeComingUpItems, int BriefingMaxItems, int MyWorkDueSoonDays, int MyWorkAwareDays, int SourceStaleAfterChecks, int SourceStaleGraceHours)
{
    public static HomeSettings Load(IConfiguration c) => new(
        CollabEnv.Int(c, "HOME_COMING_UP_ITEMS", 5, 1, 50),
        CollabEnv.Int(c, "BRIEFING_MAX_ITEMS", 10, 1, 100),
        CollabEnv.Int(c, "MY_WORK_DUE_SOON_DAYS", 30, 1, 365),
        CollabEnv.Int(c, "MY_WORK_AWARE_DAYS", 14, 1, 365),
        CollabEnv.Int(c, "SOURCE_STALE_AFTER_CHECKS", 1, 1, 100),
        CollabEnv.Int(c, "SOURCE_STALE_GRACE_HOURS", 24, 0, 720));
}

/// <summary>
/// Today's "Coming up" (home/roadmap.py; HOM-01, HOM-03, FP-03), read from the roadmap's
/// branches; GET /roadmap itself is the Watch module's. The regulatory branch lists a change
/// while there is an open case on it inside the regulatory scope (the case's stored
/// footprint_match, never recomputed) and its date is ahead; a month, quarter or year date
/// stays while its period runs (H22). The organisation's own deadlines need register.read
/// (register branches, in-scope entries only) or cases.read (case branches); none reaches a
/// calendar (D-43, D-52).
/// </summary>
public sealed class RoadmapLogic(AppDb db, TimeProvider clock)
{
    public static readonly string[] Finished = ["closed", "dismissed"];
    public static readonly string[] OpenGaps = ["open", "remediating"];
    private static readonly string[] OpenDuties = ["upcoming", "in_progress", "missed"];

    public static string QuarterOf(DateOnly day) => $"{day.Year}-Q{(day.Month - 1) / 3 + 1}";

    public sealed record Window(DateOnly? From = null, DateOnly? To = null, string Kind = "all");

    private sealed record Deadline(string ItemType, Guid RecordId, DateOnly Date, Guid? PersonId, Guid? TeamId, Guid? EntityId = null,
        Guid? ObligationId = null, Guid? GapId = null, Guid? LicenceId = null, Guid? LicenceTypeId = null, string? Title = null, Guid? ChangeId = null);

    /// <summary>The register entries whose obligation is inside the regulatory scope: asked once for every register branch and the standing panel (H115).</summary>
    public async Task<List<Guid>> InScopeEntries(CancellationToken ct) =>
        await db.Query<Guid>($"""SELECT e.id AS "Value" FROM tenant_obligation e JOIN obligation o ON o.id = e.obligation_id WHERE {Scope.Filter("in", "o")}""").ToListAsync(ct);

    public Task<(List<HomeRoadmapItem> Items, int Total)> ComingUp(string[] order, int limit, List<Guid>? inScope, bool casesReader, CancellationToken ct) =>
        Read(order, new Window(), inScope, casesReader, limit, ct);

    private static DateOnly Start(Window w, DateOnly today) => w.From is { } f && f > today ? f : today;

    private IQueryable<ComplianceWatch.Data.Entities.ChangeCase> OpenCases() => db.ChangeCases.Where(c => c.FootprintMatch && !Finished.Contains(c.Status));

    private IQueryable<ComplianceWatch.Data.Entities.ChangeCase> Cases(Window w, DateOnly today)
    {
        var since = Start(w, today);
        var month = new DateOnly(since.Year, since.Month, 1);
        var quarter = new DateOnly(since.Year, (since.Month - 1) / 3 * 3 + 1, 1);
        var year = new DateOnly(since.Year, 1, 1);
        var q = OpenCases().Where(c => c.Change.KeyDate != null && (c.Change.KeyDate >= since
            || (c.Change.KeyDatePrecision == "month" && c.Change.KeyDate >= month)
            || (c.Change.KeyDatePrecision == "quarter" && c.Change.KeyDate >= quarter)
            || (c.Change.KeyDatePrecision == "year" && c.Change.KeyDate >= year)));
        if (w.To is { } to) q = q.Where(c => c.Change.KeyDate <= to);
        return q.OrderBy(c => c.Change.KeyDate).ThenBy(c => c.Id).Include(c => c.Change);
    }

    private async Task<List<HomeRoadmapItem>> RegulatoryItems(List<ComplianceWatch.Data.Entities.ChangeCase> cases, string[] order, CancellationToken ct)
    {
        var urgencies = await Vocab.Refs(db, "urgency", cases.Select(c => c.UrgencyId), order, ct, withKind: false);
        var links = await WatchRows.ConfirmedLinks(db, order, cases.Select(c => c.ChangeId).ToList(), ct);
        return cases.Select(c => new HomeRoadmapItem($"change_date:{c.Id}", "regulatory", "change_date", c.Change.KeyDate!.Value,
            c.Change.KeyDatePrecision ?? "day", QuarterOf(c.Change.KeyDate.Value), Label: c.Change.KeyDateLabel, Title: c.Change.Title, Status: c.Status,
            Urgency: urgencies[c.UrgencyId], SourceLabel: c.Change.SourceLabel, ChangeId: c.ChangeId, Owner: null, Subject: null, Obligations: links[c.ChangeId].ToList())).ToList();
    }

    private static IQueryable<T> Dated<T>(IQueryable<T> rows, System.Linq.Expressions.Expression<Func<T, DateOnly?>> field, Window w, DateOnly today)
    {
        var since = Start(w, today);
        var ge = System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(
            System.Linq.Expressions.Expression.GreaterThanOrEqual(field.Body, System.Linq.Expressions.Expression.Constant((DateOnly?)since, typeof(DateOnly?))), field.Parameters);
        rows = rows.Where(ge);
        if (w.To is { } to)
            rows = rows.Where(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(
                System.Linq.Expressions.Expression.LessThanOrEqual(field.Body, System.Linq.Expressions.Expression.Constant((DateOnly?)to, typeof(DateOnly?))), field.Parameters));
        return rows;
    }

    /// <summary>Every branch the filter names, merged in date order, with the total across branches; with a limit each branch reads at most that many rows.</summary>
    private async Task<(List<HomeRoadmapItem>, int)> Read(string[] order, Window w, List<Guid>? inScope, bool casesReader, int? limit, CancellationToken ct)
    {
        var today = await Org.Today(db, clock, ct);
        var take = limit ?? int.MaxValue;
        var items = new List<HomeRoadmapItem>();
        var total = 0;
        if (w.Kind != "internal")
        {
            var cases = Cases(w, today);
            total += await cases.CountAsync(ct);
            items.AddRange(await RegulatoryItems(await cases.Take(take).ToListAsync(ct), order, ct));
        }
        if (w.Kind != "regulatory")
        {
            var deadlines = new List<Deadline>();
            async Task Branch<T>(IQueryable<T> rows, System.Linq.Expressions.Expression<Func<T, DateOnly?>> field, System.Linq.Expressions.Expression<Func<T, Deadline>> map)
            {
                var dated = Dated(rows, field, w, today);
                total += await dated.CountAsync(ct);
                deadlines.AddRange(await dated.OrderBy(field).Select(map).Take(take).ToListAsync(ct));
            }
            var licences = db.Licences.Where(l => l.WithdrawnOn == null).OrderBy(l => l.Id);
            await Branch(licences, l => l.ValidUntil, l => new Deadline("certificate_expiry", l.Id, l.ValidUntil!.Value, l.OwnerUserId, l.OwnerTeamId, l.OrgUnitId, null, null, l.Id, l.LicenceTypeId, null, null));
            await Branch(licences, l => l.NextAuditOn, l => new Deadline("certificate_audit", l.Id, l.NextAuditOn!.Value, l.OwnerUserId, l.OwnerTeamId, l.OrgUnitId, null, null, l.Id, l.LicenceTypeId, null, null));
            if (casesReader)
            {
                var open = OpenCases();
                await Branch(db.ImpactAssessments.Where(a => open.Contains(a.Case)).OrderBy(a => a.Id), a => a.InternalDeadline,
                    a => new Deadline("internal_deadline", a.Id, a.InternalDeadline!.Value, a.Case.OwnerId, null, null, null, null, null, null, a.Case.Change.Title, a.Case.ChangeId));
                await Branch(db.CaseActions.Where(a => open.Contains(a.Case) && a.DoneAt == null && a.RemovedAt == null).OrderBy(a => a.Id), a => (DateOnly?)a.DueDate,
                    a => new Deadline("action_due", a.Id, a.DueDate, a.OwnerId, null, null, null, null, null, null, a.Title, a.Case.ChangeId));
            }
            if (inScope is not null)
            {
                const string no = "does_not_apply";
                await Branch(db.TenantObligations.Where(e => inScope.Contains(e.Id) && e.Applicability != no).OrderBy(e => e.Id), e => e.NextReviewDate,
                    e => new Deadline("review_due", e.Id, e.NextReviewDate!.Value, e.FirstLineOwnerId, e.OwnerTeamId, null, e.ObligationId, null, null, null, null, null));
                await Branch(db.TenantObligationScopes.Where(s => inScope.Contains(s.TenantObligationId) && s.Applicability != no && s.TenantObligation.Applicability != no).OrderBy(s => s.Id),
                    s => s.NextReviewDate,
                    s => new Deadline("review_due", s.Id, s.NextReviewDate!.Value, s.OwnerId, s.OwnerTeamId, s.OrgUnitId, s.TenantObligation.ObligationId, null, null, null, null, null));
                await Branch(db.Gaps.Where(g => inScope.Contains(g.TenantObligationId) && OpenGaps.Contains(g.Status.Kind!)).OrderBy(g => g.Id), g => g.TargetDate,
                    g => new Deadline("gap_target", g.Id, g.TargetDate!.Value, g.OwnerId, g.OwnerTeamId, g.OrgUnitId, g.TenantObligation.ObligationId, g.Id, null, null, g.Title, null));
                // An occurrence on one entity is left out where that entity's answer is "does not apply", as its review is.
                await Branch(db.DutyOccurrences.Where(o => inScope.Contains(o.TenantObligationId) && OpenDuties.Contains(o.Status) && o.TenantObligation.Applicability != no
                        && !db.TenantObligationScopes.Any(s => s.TenantObligationId == o.TenantObligationId && s.OrgUnitId == o.OrgUnitId && s.Applicability == no)).OrderBy(o => o.Id),
                    o => (DateOnly?)o.DueDate,
                    o => new Deadline("duty_due", o.Id, o.DueDate, o.OwnerId, o.OwnerTeamId, o.OrgUnitId, o.TenantObligation.ObligationId, null, null, null, o.RecurringDuty.Title, null));
            }
            items.AddRange(await DeadlineItems(deadlines, order, ct));
        }
        items = items.OrderBy(i => i.Date).ThenBy(i => i.Id, StringComparer.Ordinal).ToList();
        return limit is { } l ? (items.Take(l).ToList(), total) : (items, items.Count);
    }

    private async Task<List<HomeRoadmapItem>> DeadlineItems(List<Deadline> deadlines, string[] order, CancellationToken ct)
    {
        var headings = await WatchRows.Titles(db, order, deadlines.Where(d => d.ItemType == "review_due").Select(d => d.ObligationId!.Value), ct);
        var teams = await Vocab.Refs(db, "team", deadlines.Where(d => d.TeamId is not null).Select(d => d.TeamId!.Value), order, ct);
        var types = await Vocab.Refs(db, "taxonomy_term", deadlines.Where(d => d.LicenceTypeId is not null).Select(d => d.LicenceTypeId!.Value), order, ct);
        var personIds = deadlines.Where(d => d.PersonId is not null).Select(d => d.PersonId!.Value).Distinct().ToList();
        var people = await db.AppUsers.Where(u => personIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var entityIds = deadlines.Where(d => d.EntityId is not null).Select(d => d.EntityId!.Value).Distinct().ToList();
        var entities = await db.OrgUnits.Where(o => entityIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name, ct);
        string Title(Deadline d) => d.Title ?? (d.LicenceTypeId is { } t ? types[t].Label : headings.GetValueOrDefault(d.ObligationId!.Value, ""));
        return deadlines.Select(d => new HomeRoadmapItem($"{d.ItemType}:{d.RecordId}", "internal", d.ItemType, d.Date, "day", QuarterOf(d.Date), Label: null, Title: Title(d),
            Status: null, Urgency: null, SourceLabel: null, ChangeId: d.ChangeId,
            Owner: d.PersonId is null && d.TeamId is null ? null : new HomeWorkWho(d.PersonId is { } p ? new NamedRef(p, people[p]) : null, d.TeamId is { } tm ? teams[tm] : null),
            Subject: d.ChangeId is not null ? null : new HomeRoadmapSubject(ObligationId: d.ObligationId, GapId: d.GapId, LicenceId: d.LicenceId,
                Entity: d.EntityId is { } e ? new NamedRef(e, entities[e]) : null),
            Obligations: [])).ToList();
    }
}
