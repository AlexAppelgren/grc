using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

using ComplianceWatch.Modules.Watch;

namespace ComplianceWatch.Modules.Home;

/// <summary>Whose list is read and what they may read: the caller, or a member the digest writes to.</summary>
public sealed record WorkReader(Guid UserId, IReadOnlySet<string> Permissions)
{
    public bool Has(string permission) => Permissions.Contains(permission);

    public static WorkReader Of(Caller caller) => new(caller.RequireUserId(), caller.Permissions);

    /// <summary>A member's permissions from their active roles, as the caller loader reads them.</summary>
    public static async Task<WorkReader> Of(AppDb db, Guid userId, CancellationToken ct)
    {
        var permissions = await db.Query<string>(
            """
            SELECT DISTINCT p AS "Value" FROM membership m JOIN membership_role mr ON mr.membership_id = m.id
            JOIN tenant_role r ON r.id = mr.role_id CROSS JOIN LATERAL unnest(r.permissions) p
            WHERE m.user_id = @user AND m.deactivated_at IS NULL AND r.active
            """, ("user", userId)).ToListAsync(ct);
        return new WorkReader(userId, permissions.ToHashSet());
    }
}

/// <summary>
/// My work (home/my_work.py; HOM-05, TEN-03, CAS-04, REG-07, D-23, D-24, D-97): what a person
/// or a department answers for or takes part in, bucketed overdue, due soon, changed lately and
/// the rest. The one definition the page and the weekly digest read. The footprint is never
/// applied (D-24); a view is a filter, never a grant.
/// </summary>
public sealed class MyWorkLogic(AppDb db, HomeSettings settings, TimeProvider clock)
{
    public const string Obligation = "tenant_obligation", InternalItem = "internal_item", Case = "change_case";
    private static readonly string[] Buckets = ["overdue", "due_soon", "aware", "open"];
    private static readonly string[] Finished = ["closed", "dismissed"];
    private static readonly string[] OpenDuties = ["upcoming", "in_progress", "missed"];

    private sealed record Reason(string Kind, Guid? PersonId = null, Guid? TeamId = null, Guid? Via = null);
    private sealed record WorkDate(DateOnly Value, string Kind, string Precision = "day", Guid? EntityId = null);

    private sealed class Row(string kind, Guid subjectId)
    {
        public string Kind { get; } = kind;
        public Guid SubjectId { get; } = subjectId;
        public HashSet<Reason> Reasons { get; } = [];
        public HashSet<WorkDate> Dates { get; } = [];
        public HashSet<WorkDate> Aware { get; } = [];
        public string Title { get; set; } = "";
        public Guid? StatusId { get; init; }
        public Guid? UrgencyId { get; init; }
        public int UrgencyOrdinal { get; init; }
        public int OpenChangeCount { get; set; }
        public Guid? CaseId { get; init; }
    }

    private sealed record Who(HashSet<Guid> People, HashSet<Guid> Teams)
    {
        public IEnumerable<Reason> Named(Guid? person, Guid? team, string reason = "owner")
        {
            if (person is { } p && People.Contains(p)) yield return new Reason(reason, PersonId: p);
            if (team is { } t && Teams.Contains(t)) yield return new Reason(reason, TeamId: t);
        }

        public bool Owns(Guid? person, Guid? team) => (person is { } p && People.Contains(p)) || (team is { } t && Teams.Contains(t));
    }

    public async Task<HomeWorkPage> Read(WorkReader reader, string scope, Guid? unit, string? bucket, (int Limit, int Offset) page, CancellationToken ct)
    {
        var order = await Org.LanguageOrder(db, reader.UserId, ct);
        var zone = await Org.Zone(db, ct);
        var today = Org.Today(zone, clock);
        var who = unit is { } u ? await Department(u, ct) : await Mine(reader.UserId, ct);
        var rows = await Rows(reader, who, zone, ct);
        var placed = rows.Select(r => { var b = Bucket(r, today); return (Bucket: b, Date: Shown(b, r, today), Row: r); })
            .OrderBy(e => Array.IndexOf(Buckets, e.Bucket)).ThenBy(e => e.Date is null).ThenBy(e => e.Date?.Value ?? DateOnly.MaxValue)
            .ThenBy(e => e.Row.UrgencyOrdinal).ThenBy(e => e.Row.SubjectId.ToString(), StringComparer.Ordinal).ToList();
        int Count(string b) => placed.Count(e => e.Bucket == b);
        var wanted = placed.Where(e => bucket is null || e.Bucket == bucket).ToList();
        var shown = wanted.Skip(page.Offset).Take(page.Limit).ToList();
        var limited = new List<string>();
        if (!reader.Has("register.read")) limited.AddRange([Obligation, InternalItem]);
        if (!reader.Has("cases.read")) limited.Add(Case);
        return new HomeWorkPage(scope, unit, new HomeWorkCounts(Count("overdue"), Count("due_soon"), Count("aware"), Count("open")),
            limited, await Items(shown, order, ct), wanted.Count);
    }

    private async Task<Who> Mine(Guid userId, CancellationToken ct) =>
        new([userId], (await db.TeamMembers.Where(m => m.UserId == userId).Select(m => m.TeamId).ToListAsync(ct)).ToHashSet());

    /// <summary>The teams of a unit and every unit below it, with their active members.</summary>
    private async Task<Who> Department(Guid unitId, CancellationToken ct)
    {
        var tree = await db.OrgUnits.Select(o => new { o.Id, o.ParentId }).ToListAsync(ct);
        if (tree.All(o => o.Id != unitId)) throw Problems.Of("not_found", "That unit is not here.");
        var units = new HashSet<Guid>();
        var stack = new Stack<Guid>([unitId]);
        while (stack.TryPop(out var current))
            if (units.Add(current))
                foreach (var child in tree.Where(o => o.ParentId == current)) stack.Push(child.Id);
        var teams = await db.Teams.Where(t => t.OrgUnitId != null && units.Contains(t.OrgUnitId.Value)).Select(t => t.Id).ToListAsync(ct);
        var people = await db.TeamMembers.Where(m => teams.Contains(m.TeamId) && db.Memberships.Any(x => x.UserId == m.UserId && x.DeactivatedAt == null))
            .Select(m => m.UserId).Distinct().ToListAsync(ct);
        return new Who(people.ToHashSet(), teams.ToHashSet());
    }

    private async Task<List<Row>> Rows(WorkReader reader, Who who, TimeZoneInfo zone, CancellationToken ct)
    {
        var register = new Dictionary<Guid, Row>();
        var rows = new List<Row>();
        if (reader.Has("register.read"))
        {
            register = await Register(who, ct);
            await Versions(reader, register, zone, ct);
            rows.AddRange(register.Values);
            rows.AddRange(await InternalItems(who, ct));
        }
        if (reader.Has("cases.read")) rows.AddRange(await Cases(reader, who, register, zone, ct));
        await Comments(reader, rows, zone, ct);
        return rows;
    }

    private async Task<Dictionary<Guid, Row>> Register(Who who, CancellationToken ct)
    {
        var rows = new Dictionary<Guid, Row>();
        Row RowOf(Guid obligationId, Guid statusId) =>
            rows.TryGetValue(obligationId, out var r) ? r : rows[obligationId] = new Row(Obligation, obligationId) { StatusId = statusId };
        var people = who.People.ToList();
        var teams = who.Teams.ToList();
        const string no = "does_not_apply";

        var whole = new Dictionary<Guid, Row>(); // entry id -> row, where someone is on the entry itself
        var entries = await db.TenantObligations.Where(e => e.Applicability != no && (
                (e.FirstLineOwnerId != null && people.Contains(e.FirstLineOwnerId.Value)) || (e.OwnerTeamId != null && teams.Contains(e.OwnerTeamId.Value))
                || (e.ComplianceContactId != null && people.Contains(e.ComplianceContactId.Value))))
            .Select(e => new { e.Id, e.ObligationId, e.ComplianceStatusId, e.FirstLineOwnerId, e.OwnerTeamId, e.ComplianceContactId, e.NextReviewDate }).ToListAsync(ct);
        foreach (var e in entries)
        {
            var row = RowOf(e.ObligationId, e.ComplianceStatusId);
            row.Reasons.UnionWith(who.Named(e.FirstLineOwnerId, e.OwnerTeamId));
            row.Reasons.UnionWith(who.Named(e.ComplianceContactId, null));
            whole[e.Id] = row;
            if (e.NextReviewDate is { } d) row.Dates.Add(new WorkDate(d, "review"));
        }
        // Taking part is being involved in the entry itself, so a participant is dated like its first-line owner (COL-04).
        var parts = await db.Participants.Where(p => p.RemovedAt == null && p.TenantObligationId != null && p.TenantObligation!.Applicability != no
                && ((p.UserId != null && people.Contains(p.UserId.Value)) || (p.TeamId != null && teams.Contains(p.TeamId.Value))))
            .Select(p => new { p.UserId, p.TeamId, EntryId = p.TenantObligation!.Id, p.TenantObligation.ObligationId, p.TenantObligation.ComplianceStatusId, p.TenantObligation.NextReviewDate })
            .ToListAsync(ct);
        foreach (var p in parts)
        {
            var row = RowOf(p.ObligationId, p.ComplianceStatusId);
            row.Reasons.UnionWith(who.Named(p.UserId, p.TeamId, "participant"));
            whole[p.EntryId] = row;
            if (p.NextReviewDate is { } d) row.Dates.Add(new WorkDate(d, "review"));
        }
        var wholeIds = whole.Keys.ToList();
        Row Of(Guid entryId, Guid obligationId, Guid statusId) => whole.GetValueOrDefault(entryId) ?? RowOf(obligationId, statusId);

        var scopes = await db.TenantObligationScopes.Where(s => s.Applicability != no && s.TenantObligation.Applicability != no
                && ((s.OwnerId != null && people.Contains(s.OwnerId.Value)) || (s.OwnerTeamId != null && teams.Contains(s.OwnerTeamId.Value)) || wholeIds.Contains(s.TenantObligationId)))
            .Select(s => new { s.TenantObligationId, s.TenantObligation.ObligationId, s.TenantObligation.ComplianceStatusId, s.OwnerId, s.OwnerTeamId, s.NextReviewDate, s.OrgUnitId })
            .ToListAsync(ct);
        foreach (var s in scopes)
        {
            var row = Of(s.TenantObligationId, s.ObligationId, s.ComplianceStatusId);
            var owners = who.Named(s.OwnerId, s.OwnerTeamId).ToList();
            row.Reasons.UnionWith(owners);
            if (s.NextReviewDate is { } d && (owners.Count > 0 || whole.ContainsKey(s.TenantObligationId)))
                row.Dates.Add(new WorkDate(d, "review", EntityId: s.OrgUnitId));
        }
        var gaps = await db.Gaps.Where(g => g.TenantObligation.Applicability != no && g.Status.Kind != "closed"
                && ((g.OwnerId != null && people.Contains(g.OwnerId.Value)) || (g.OwnerTeamId != null && teams.Contains(g.OwnerTeamId.Value)) || wholeIds.Contains(g.TenantObligationId)))
            .Select(g => new { g.TenantObligationId, g.TenantObligation.ObligationId, g.TenantObligation.ComplianceStatusId, g.OwnerId, g.OwnerTeamId, g.TargetDate, g.OrgUnitId })
            .ToListAsync(ct);
        foreach (var g in gaps)
        {
            var row = Of(g.TenantObligationId, g.ObligationId, g.ComplianceStatusId);
            var owners = who.Named(g.OwnerId, g.OwnerTeamId).ToList();
            row.Reasons.UnionWith(owners);
            if (g.TargetDate is { } d && (owners.Count > 0 || whole.ContainsKey(g.TenantObligationId)))
                row.Dates.Add(new WorkDate(d, "gap_target", EntityId: g.OrgUnitId));
        }
        var duties = await db.DutyOccurrences.Where(o => o.TenantObligation.Applicability != no && OpenDuties.Contains(o.Status)
                && ((o.OwnerId != null && people.Contains(o.OwnerId.Value)) || (o.OwnerTeamId != null && teams.Contains(o.OwnerTeamId.Value)) || wholeIds.Contains(o.TenantObligationId)))
            .Select(o => new { o.TenantObligationId, o.TenantObligation.ObligationId, o.TenantObligation.ComplianceStatusId, o.OwnerId, o.OwnerTeamId, o.DueDate, o.OrgUnitId })
            .ToListAsync(ct);
        foreach (var o in duties)
        {
            var row = Of(o.TenantObligationId, o.ObligationId, o.ComplianceStatusId);
            var owners = who.Named(o.OwnerId, o.OwnerTeamId).ToList();
            row.Reasons.UnionWith(owners);
            if (owners.Count > 0 || whole.ContainsKey(o.TenantObligationId)) row.Dates.Add(new WorkDate(o.DueDate, "duty_due", EntityId: o.OrgUnitId));
        }
        return rows;
    }

    private async Task<List<Row>> InternalItems(Who who, CancellationToken ct)
    {
        var people = who.People.ToList();
        var teams = who.Teams.ToList();
        var items = await db.InternalItems.Where(i => i.Active
                && ((i.OwnerUserId != null && people.Contains(i.OwnerUserId.Value)) || (i.OwnerTeamId != null && teams.Contains(i.OwnerTeamId.Value))))
            .Select(i => new { i.Id, i.Name, i.OwnerUserId, i.OwnerTeamId, i.NextReviewOn }).ToListAsync(ct);
        return items.Select(i =>
        {
            var row = new Row(InternalItem, i.Id) { Title = i.Name };
            row.Reasons.UnionWith(who.Named(i.OwnerUserId, i.OwnerTeamId));
            if (i.NextReviewOn is { } d) row.Dates.Add(new WorkDate(d, "review"));
            return row;
        }).ToList();
    }

    private static DateOnly LocalDay(DateTime moment, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(moment, DateTimeKind.Utc), zone));

    /// <summary>A new version of a listed obligation, applied within the window by someone other than the reader (D-25).</summary>
    private async Task Versions(WorkReader reader, Dictionary<Guid, Row> register, TimeZoneInfo zone, CancellationToken ct)
    {
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-settings.MyWorkAwareDays);
        var ids = register.Keys.ToList();
        var versions = await db.ObligationVersions.Where(v => ids.Contains(v.ObligationId) && v.VersionNumber > 1 && v.CreatedAt >= since
                && (v.ApprovedById == null || v.ApprovedById != reader.UserId)
                && (v.AppliedByProposal == null || v.AppliedByProposal.ProposedByUserId == null || v.AppliedByProposal.ProposedByUserId != reader.UserId))
            .Select(v => new { v.ObligationId, v.CreatedAt }).ToListAsync(ct);
        foreach (var v in versions) register[v.ObligationId].Aware.Add(new WorkDate(LocalDay(v.CreatedAt, zone), "version_applied"));
    }

    /// <summary>
    /// Open cases, one row each: owned or taken part in, holding a live action someone listed
    /// owns, or linked (confirmed) to a listed obligation. Every linked case counts toward
    /// openChangeCount; a link only the reader confirmed lists nothing by itself.
    /// </summary>
    private async Task<List<Row>> Cases(WorkReader reader, Who who, Dictionary<Guid, Row> register, TimeZoneInfo zone, CancellationToken ct)
    {
        var people = who.People.ToList();
        var teams = who.Teams.ToList();
        var obligationIds = register.Keys.ToList();
        var open = db.ChangeCases.Where(c => !Finished.Contains(c.Status));
        var links = await db.ChangeObligations.Where(l => obligationIds.Contains(l.ObligationId) && l.ConfirmedAt != null && open.Any(c => c.ChangeId == l.ChangeId))
            .Select(l => new { l.ChangeId, l.ObligationId, l.ConfirmedById, ConfirmedAt = l.ConfirmedAt!.Value }).ToListAsync(ct);
        var linkedChanges = links.Select(l => l.ChangeId).Distinct().ToList();
        var cases = await open.Where(c => (c.OwnerId != null && people.Contains(c.OwnerId.Value))
                || c.Participants.Any(p => p.RemovedAt == null && ((p.UserId != null && people.Contains(p.UserId.Value)) || (p.TeamId != null && teams.Contains(p.TeamId.Value))))
                || c.Actions.Any(a => a.DoneAt == null && a.RemovedAt == null && people.Contains(a.OwnerId))
                || linkedChanges.Contains(c.ChangeId))
            .Select(c => new
            {
                c.Id, c.ChangeId, c.OwnerId, c.Change.Title, c.UrgencyId, c.Urgency.Ordinal, c.Change.KeyDate, c.Change.KeyDatePrecision,
                InternalDeadline = c.ImpactAssessment == null ? null : c.ImpactAssessment.InternalDeadline,
            }).ToDictionaryAsync(c => c.Id, ct);
        var rows = new Dictionary<Guid, Row>();
        Row RowOf(Guid caseId)
        {
            if (rows.TryGetValue(caseId, out var r)) return r;
            var c = cases[caseId];
            return rows[caseId] = new Row(Case, c.ChangeId) { Title = c.Title, UrgencyId = c.UrgencyId, UrgencyOrdinal = c.Ordinal, CaseId = c.Id };
        }
        foreach (var c in cases.Values)
            if (c.OwnerId is { } o && who.People.Contains(o)) RowOf(c.Id).Reasons.Add(new Reason("owner", PersonId: o));
        var caseIds = cases.Keys.ToList();
        var parts = await db.Participants.Where(p => p.CaseId != null && caseIds.Contains(p.CaseId.Value) && p.RemovedAt == null)
            .Select(p => new { CaseId = p.CaseId!.Value, p.UserId, p.TeamId }).ToListAsync(ct);
        foreach (var p in parts.Where(p => who.Owns(p.UserId, p.TeamId)))
            RowOf(p.CaseId).Reasons.UnionWith(who.Named(p.UserId, p.TeamId, "participant"));
        // Someone on the case itself answers for all of it; an action's owner for that action.
        var whole = rows.Keys.ToHashSet();
        var actions = await db.CaseActions.Where(a => a.DoneAt == null && a.RemovedAt == null && caseIds.Contains(a.CaseId))
            .Select(a => new { a.CaseId, a.OwnerId, a.DueDate }).ToListAsync(ct);
        foreach (var a in actions)
        {
            if (who.People.Contains(a.OwnerId)) RowOf(a.CaseId).Reasons.Add(new Reason("owner", PersonId: a.OwnerId));
            if (who.People.Contains(a.OwnerId) || whole.Contains(a.CaseId)) rows[a.CaseId].Dates.Add(new WorkDate(a.DueDate, "action_due"));
        }
        var byChange = cases.Values.ToDictionary(c => c.ChangeId);
        var linked = new HashSet<Guid>();
        foreach (var l in links)
        {
            // A case closed between the two reads above is no longer open work.
            if (!byChange.TryGetValue(l.ChangeId, out var c)) continue;
            register[l.ObligationId].OpenChangeCount++;
            if (l.ConfirmedById == reader.UserId) continue;
            linked.Add(c.Id);
            var row = RowOf(c.Id);
            row.Aware.Add(new WorkDate(LocalDay(l.ConfirmedAt, zone), "linked"));
            foreach (var r in register[l.ObligationId].Reasons) row.Reasons.Add(r with { Via = l.ObligationId });
        }
        foreach (var caseId in whole.Union(linked))
        {
            var c = cases[caseId];
            var row = rows[caseId];
            if (c.KeyDate is { } k) row.Dates.Add(new WorkDate(k, "key_date", c.KeyDatePrecision ?? "day"));
            if (whole.Contains(caseId) && c.InternalDeadline is { } d) row.Dates.Add(new WorkDate(d, "internal_deadline"));
        }
        return rows.Values.ToList();
    }

    /// <summary>A comment by someone else on a listed record, within the window and not deleted, readable kinds only (D-25).</summary>
    private async Task Comments(WorkReader reader, List<Row> rows, TimeZoneInfo zone, CancellationToken ct)
    {
        var subjects = new Dictionary<(string, Guid), Row>();
        foreach (var row in rows)
        {
            if (row.Kind == Obligation && reader.Has(Subjects.All["obligation"].ReadPermission)) subjects[("obligation", row.SubjectId)] = row;
            else if (row.CaseId is { } c && reader.Has(Subjects.All["change_case"].ReadPermission)) subjects[("change_case", c)] = row;
        }
        if (subjects.Count == 0) return;
        var ids = subjects.Keys.Select(k => k.Item2).ToList();
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-settings.MyWorkAwareDays);
        var comments = await db.Comments.Where(c => ids.Contains(c.SubjectId) && c.DeletedAt == null && c.CreatedAt >= since && c.AuthorId != reader.UserId)
            .Select(c => new { c.SubjectType, c.SubjectId, c.CreatedAt }).ToListAsync(ct);
        foreach (var c in comments)
            if (subjects.TryGetValue((c.SubjectType, c.SubjectId), out var row)) row.Aware.Add(new WorkDate(LocalDay(c.CreatedAt, zone), "commented"));
    }

    private static WorkDate? Earliest(IEnumerable<WorkDate> dates) =>
        dates.OrderBy(d => d.Value).ThenBy(d => d.Kind, StringComparer.Ordinal).ThenBy(d => d.EntityId is not null)
            .ThenBy(d => d.EntityId?.ToString() ?? "None", StringComparer.Ordinal).FirstOrDefault();

    /// <summary>The earliest open date; a key date counts only while it is ahead (a past one means in force, not overdue).</summary>
    private static WorkDate? Next(Row row, DateOnly today) => Earliest(row.Dates.Where(d => !(d.Kind == "key_date" && d.Value < today)));

    private string Bucket(Row row, DateOnly today)
    {
        var date = Next(row, today);
        if (date is not null && date.Value < today) return "overdue";
        if (date is not null && date.Value <= today.AddDays(settings.MyWorkDueSoonDays)) return "due_soon";
        return row.Aware.Count > 0 ? "aware" : "open";
    }

    private static WorkDate? Shown(string bucket, Row row, DateOnly today) =>
        bucket == "aware" ? row.Aware.OrderByDescending(d => d.Value).ThenByDescending(d => d.Kind, StringComparer.Ordinal).First() : Next(row, today);

    private async Task<List<HomeWorkItem>> Items(List<(string Bucket, WorkDate? Date, Row Row)> shown, string[] order, CancellationToken ct)
    {
        var rows = shown.Select(s => s.Row).ToList();
        var wanted = rows.Where(r => r.Kind == Obligation).Select(r => r.SubjectId)
            .Concat(rows.SelectMany(r => r.Reasons).Where(r => r.Via is not null).Select(r => r.Via!.Value)).Distinct().ToArray();
        var titles = await WatchRows.Titles(db, order, wanted, ct);
        foreach (var r in rows.Where(r => r.Kind == Obligation)) r.Title = titles.GetValueOrDefault(r.SubjectId, "");
        var reasons = rows.SelectMany(r => r.Reasons).ToList();
        var personIds = reasons.Where(r => r.PersonId is not null).Select(r => r.PersonId!.Value).Distinct().ToList();
        var people = await db.AppUsers.Where(u => personIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var teams = await Vocab.Refs(db, "team", reasons.Where(r => r.TeamId is not null).Select(r => r.TeamId!.Value), order, ct);
        var statuses = await Vocab.Refs(db, "compliance_status", rows.Where(r => r.StatusId is not null).Select(r => r.StatusId!.Value), order, ct);
        var urgencies = await Vocab.Refs(db, "urgency", rows.Where(r => r.UrgencyId is not null).Select(r => r.UrgencyId!.Value), order, ct, withKind: false);
        var entityIds = shown.Where(s => s.Date?.EntityId is not null).Select(s => s.Date!.EntityId!.Value).Distinct().ToList();
        var entities = await db.OrgUnits.Where(o => entityIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name, ct);

        HomeWorkReason Out(Reason r) => new(r.Kind,
            new HomeWorkWho(r.PersonId is { } p ? new NamedRef(p, people[p]) : null, r.TeamId is { } t ? teams[t] : null),
            r.Via is { } v ? new HomeWorkVia(v, titles.GetValueOrDefault(v, "")) : null);

        return shown.Select(s => new HomeWorkItem(
            s.Bucket, s.Row.Kind,
            new HomeWorkSubject(s.Row.Kind == Obligation ? s.Row.SubjectId : null, s.Row.Kind == Case ? s.Row.SubjectId : null,
                s.Row.Kind == InternalItem ? s.Row.SubjectId : null, s.Row.Title),
            s.Date?.EntityId is { } e ? new NamedRef(e, entities[e]) : null,
            s.Date is { } d ? new HomeWorkDate(d.Value, d.Kind, d.Precision) : null,
            s.Row.Reasons.OrderBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.PersonId?.ToString() ?? "None", StringComparer.Ordinal)
                .ThenBy(r => r.TeamId?.ToString() ?? "None", StringComparer.Ordinal).ThenBy(r => r.Via?.ToString() ?? "None", StringComparer.Ordinal).Select(Out).ToList(),
            s.Row.StatusId is { } st ? statuses[st] : null,
            s.Row.UrgencyId is { } u ? urgencies[u] : null,
            s.Row.OpenChangeCount)).ToList();
    }
}
