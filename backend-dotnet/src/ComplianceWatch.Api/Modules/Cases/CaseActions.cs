using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Feedback;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// Actions with an owner and a due date (CAS-04, CAS-08). An action is added only while the
/// case is assessing (the first moves it to implementing through the state machine, so the
/// why must be saved) or implementing. From sign-off on every write is 409 actions_locked:
/// what a second person signs off is what was done. Each action is versioned, every write
/// locks the case row first, and removal stamps removed_at and removed_by. Audit rows carry
/// ids, dates and done, never the typed title.
/// </summary>
public sealed class CaseActions(AppDb db, Caller caller, Auditor auditor, CaseCore core, CasesSettings settings)
{
    private const string SubjectType = "action";

    private Guid Me => caller.RequireUserId();

    /// <summary>One page of the case's live actions, earliest due date first.</summary>
    public async Task<CasesActionPage> List(Guid changeId, (int Limit, int Offset) page, CancellationToken ct)
    {
        var c = await core.Load(changeId, forUpdate: false, ct);
        var live = db.CaseActions.Where(a => a.CaseId == c.Id && a.RemovedAt == null);
        var rows = await Project(live.OrderBy(a => a.DueDate).ThenBy(a => a.CreatedAt).ThenBy(a => a.Id).Skip(page.Offset).Take(page.Limit), changeId).ToListAsync(ct);
        return new CasesActionPage(rows, await live.CountAsync(ct));
    }

    /// <summary>A new action under the case's If-Match. The first moves an assessing case to implementing.</summary>
    public async Task<CasesAction> Add(Guid changeId, int? expected, CasesActionBody body, CancellationToken ct)
    {
        var title = Field.Text("title", body.Title, 1, 500);
        var c = await core.Load(changeId, forUpdate: true, ct);
        CheckOpenToWork(c);
        CaseCore.CheckVersion(expected, c.Version);
        if (await db.CaseActions.CountAsync(a => a.CaseId == c.Id && a.RemovedAt == null, ct) >= settings.ActionsMax)
            throw new ProblemException(409, "too_many_actions",
                $"A case holds at most {settings.ActionsMax} actions. Remove one that is no longer needed first.");
        var owner = await Member(body.OwnerId ?? c.OwnerId, ct);
        if (c.Status == Category.Assessing) await core.Transition(c, Category.Implementing, ct);
        var row = new CaseAction
        {
            Id = Guid.CreateVersion7(), CaseId = c.Id, Title = title, OwnerId = owner, DueDate = body.DueDate,
            CreatedById = Me, CreatedAt = core.Now, Version = 1,
        };
        db.CaseActions.Add(row);
        await db.SaveChangesAsync(ct);
        await Record("case.action_added", row, c, new { }, $"{caller.Label} added an action to a case.", ct);
        return await Read(row.Id, changeId, ct);
    }

    /// <summary>Edit, complete or reopen an action, under the action's own If-Match.</summary>
    public async Task<CasesAction> Update(Guid actionId, int? expected, CasesActionPatch body, CancellationToken ct)
    {
        var title = body.Title is null ? null : Field.Text("title", body.Title, 1, 500);
        var (row, c) = await Locked(actionId, expected, ct);
        var before = Values(row);
        if (title is not null) row.Title = title;
        if (body.OwnerId is { } owner) row.OwnerId = await Member(owner, ct);
        if (body.DueDate is { } due) row.DueDate = due;
        if (body.Done is true && row.DoneAt is null) (row.DoneAt, row.DoneById) = (core.Now, Me);
        else if (body.Done is false) (row.DoneAt, row.DoneById) = (null, null);
        row.Version += 1;
        await db.SaveChangesAsync(ct);
        await Record("case.action_changed", row, c, before, $"{caller.Label} changed an action on a case.", ct);
        return await Read(row.Id, c.ChangeId, ct);
    }

    /// <summary>Remove an action: removed_at and removed_by are set, and the row stays.</summary>
    public async Task Delete(Guid actionId, int? expected, CancellationToken ct)
    {
        var (row, c) = await Locked(actionId, expected, ct);
        var before = Values(row);
        (row.RemovedAt, row.RemovedById) = (core.Now, Me);
        row.Version += 1;
        await db.SaveChangesAsync(ct);
        await Record("case.action_removed", row, c, before, $"{caller.Label} removed an action from a case.", ct);
    }

    /// <summary>Actions change only while the case is worked; from sign-off on they are locked. The lock reads the category, never a sub-status.</summary>
    private static void CheckOpenToWork(ChangeCase c)
    {
        if (c.Status is Category.Signoff or Category.Closed)
            throw new ProblemException(409, "actions_locked", "The actions are locked while the case waits for sign-off. Send it back to change them.");
        if (c.Status is not (Category.Assessing or Category.Implementing))
            throw Problems.Of("invalid_transition", "Start the assessment before planning actions.");
    }

    /// <summary>The live action, read again under its case's row lock, then the lock and the version checked. A removed one answers 404 first.</summary>
    private async Task<(CaseAction Row, ChangeCase Case)> Locked(Guid actionId, int? expected, CancellationToken ct)
    {
        var changeId = await db.CaseActions.Where(a => a.Id == actionId && a.RemovedAt == null).Select(a => (Guid?)a.Case.ChangeId).FirstOrDefaultAsync(ct)
                       ?? throw Problems.NotFound();
        var c = await core.Load(changeId, forUpdate: true, ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM action WHERE id = {actionId} FOR UPDATE", ct);
        var row = await db.CaseActions.AsTracking().FirstOrDefaultAsync(a => a.Id == actionId && a.RemovedAt == null, ct) ?? throw Problems.NotFound();
        CheckOpenToWork(c);
        CaseCore.CheckVersion(expected, row.Version, "Someone changed this action first. Reload it and try again.");
        return (row, c);
    }

    /// <summary>The user when they are an active member, else 422 unknown_member.</summary>
    private async Task<Guid> Member(Guid? userId, CancellationToken ct)
    {
        if (userId is null || !await core.ActiveMembers().AnyAsync(m => m.UserId == userId, ct))
            throw Problems.Of("unknown_member", "Choose an owner who is a member of this company.");
        return userId.Value;
    }

    /// <summary>What an audit row may say about an action: ids, the date and whether it is done.</summary>
    private static Dictionary<string, object?> Values(CaseAction row) => new()
    {
        ["ownerId"] = row.OwnerId.ToString(),
        ["dueDate"] = row.DueDate.ToString("yyyy-MM-dd"),
        ["done"] = row.DoneAt is not null,
        ["removed"] = row.RemovedAt is not null,
        ["version"] = row.Version,
    };

    private Task Record(string action, CaseAction row, ChangeCase c, object before, string summary, CancellationToken ct)
    {
        var after = Values(row);
        after["caseId"] = row.CaseId.ToString();
        return auditor.Record(new AuditEntry(action, SubjectType, row.Id, c.Change.Title, summary, Before: before, After: after), ct);
    }

    private async Task<CasesAction> Read(Guid id, Guid changeId, CancellationToken ct) =>
        await Project(db.CaseActions.Where(a => a.Id == id), changeId).SingleAsync(ct);

    private static IQueryable<CasesAction> Project(IQueryable<CaseAction> query, Guid changeId) => query.Select(a => new CasesAction(
        a.Id, changeId, a.Title, new NamedRef(a.Owner.Id, a.Owner.Name), a.DueDate, a.DoneAt != null, a.DoneAt,
        a.DoneBy == null ? null : new NamedRef(a.DoneBy.Id, a.DoneBy.Name), a.CreatedAt, a.Version));
}
