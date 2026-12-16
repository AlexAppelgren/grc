using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// Recurring duties in the bank's calendar (REG-07): the first occurrence is scheduled when an
/// obligation, or one legal entity's row of it, is set to apply; completing one schedules the
/// next from the library's rule, in the bank's time zone. An occurrence is the bank's own row.
/// </summary>
public sealed class DutiesLogic(AppDb db, Caller caller, Auditor auditor, RegisterReading reading, RegisterSettings settings, TimeProvider clock)
{
    public const string DutyScheduled = "register.duty_scheduled";
    public const string DutyCompleted = "register.duty_completed";
    private static readonly string[] Open = ["upcoming", "in_progress", "missed"];

    public async Task<DateOnly> Today(DateTime at, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(await db.Organisations.Select(o => o.Timezone).SingleAsync(ct));
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(at, zone));
    }

    private Task<List<RecurringDuty>> Active(IEnumerable<Guid> obligationIds)
    {
        var ids = obligationIds.Distinct().ToArray();
        return db.RecurringDuties.Where(d => ids.Contains(d.ObligationId) && d.Status == "active")
            .OrderBy(d => d.Obligation.StableKey).ThenBy(d => d.Title).ToListAsync();
    }

    /// <summary>The first occurrence of each recurring duty of the targets that has none yet.</summary>
    public async Task ScheduleFirst(IReadOnlyList<(TenantObligation Entry, TenantObligationScope? Scope)> targets, DateTime at, Actor actor, CancellationToken ct)
    {
        var duties = (await Active(targets.Select(t => t.Entry.ObligationId))).ToLookup(d => d.ObligationId);
        if (duties.Count == 0) return;
        var entryIds = targets.Select(t => t.Entry.Id).Distinct().ToArray();
        var have = (await db.DutyOccurrences.Where(o => entryIds.Contains(o.TenantObligationId))
            .Select(o => new { o.RecurringDutyId, o.TenantObligationId, o.OrgUnitId }).ToListAsync(ct)).ToHashSet();
        var today = await Today(at, ct);
        foreach (var (entry, scope) in targets)
        {
            var orgUnitId = scope?.OrgUnitId;
            var (ownerId, teamId) = scope is null ? (entry.FirstLineOwnerId, entry.OwnerTeamId) : (scope.OwnerId, scope.OwnerTeamId);
            foreach (var duty in duties[entry.ObligationId])
            {
                if (have.Contains(new { RecurringDutyId = duty.Id, TenantObligationId = entry.Id, OrgUnitId = orgUnitId })) continue;
                if (Recurrence.NextDue(duty.RecurrenceRule, today, true, settings.RecurrenceMaxOccurrences) is not { } due) continue;
                if (await Occurrence(duty.Id, entry.Id, orgUnitId, due, ownerId, teamId, ct) is { } created)
                    await auditor.Record(new AuditEntry(DutyScheduled, "duty_occurrence", created.Id, $"{duty.Title}, {due:yyyy-MM-dd}",
                        "Duty occurrence scheduled.", After: new { recurringDutyId = duty.Id, tenantObligationId = entry.Id, orgUnitId, dueDate = due }, Actor: actor), ct);
            }
        }
    }

    /// <summary>Creates the occurrence unless the duty already has one on that day for that entity; null when it had.</summary>
    private async Task<DutyOccurrence?> Occurrence(Guid dutyId, Guid entryId, Guid? orgUnitId, DateOnly due, Guid? ownerId, Guid? teamId, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        var owner = teamId is null ? ownerId : null;
        var inserted = await db.Database.SqlQuery<Guid>($"""
            INSERT INTO duty_occurrence (id, due_date, status, note, version, org_unit_id, owner_id, owner_team_id, recurring_duty_id, tenant_obligation_id)
            VALUES ({id}, {due}, 'upcoming', '', 1, {orgUnitId}, {owner}, {teamId}, {dutyId}, {entryId})
            ON CONFLICT (recurring_duty_id, org_unit_id, due_date) DO NOTHING RETURNING id AS "Value"
            """).ToListAsync(ct);
        return inserted.Count == 0 ? null : await db.DutyOccurrences.FirstAsync(o => o.Id == id, ct);
    }

    public async Task<RegisterDutyPage> List(Guid obligationId, (int Limit, int Offset) page, CancellationToken ct)
    {
        await reading.Heading(obligationId, ct);
        var duties = await Active([obligationId]);
        var ids = duties.Select(d => d.Id).ToArray();
        var occurrences = await Query().Where(o => ids.Contains(o.RecurringDutyId) && Open.Contains(o.Status))
            .OrderBy(o => o.DueDate).ThenBy(o => o.OrgUnitId != null).ThenBy(o => o.OrgUnitId).ThenBy(o => o.Id).ToListAsync(ct);
        var next = occurrences.GroupBy(o => o.RecurringDutyId).ToDictionary(g => g.Key, g => g.First());
        var items = duties.Select(d => new RegisterDuty(d.Id, d.Title, EntryLogic.NullIfEmpty(d.DueRuleNote), next.TryGetValue(d.Id, out var o) ? Out(o) : null))
            .OrderBy(d => d.NextOccurrence is null).ThenBy(d => d.NextOccurrence?.DueDate ?? DateOnly.MaxValue).ToList();
        return new RegisterDutyPage([.. items.Skip(page.Offset).Take(page.Limit)], items.Count);
    }

    public async Task<RegisterDutyCompletion> Complete(Guid occurrenceId, RegisterDutyCompleteBody body, CancellationToken ct)
    {
        EntryLogic.Text(body.Note, "note", 2000);
        var person = caller.RequireUserId();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM duty_occurrence WHERE id = {occurrenceId} FOR UPDATE", ct);
        var occurrence = await db.DutyOccurrences.AsTracking().Include(o => o.RecurringDuty).FirstOrDefaultAsync(o => o.Id == occurrenceId, ct)
                         ?? throw Problems.NotFound("That duty occurrence is not here.");
        var duty = occurrence.RecurringDuty;
        var due = duty.Status == "active" ? Recurrence.NextDue(duty.RecurrenceRule, occurrence.DueDate, false, settings.RecurrenceMaxOccurrences) : null;
        Guid? followingId;
        if (occurrence.Status == "done")
        {
            // Completing twice is not an error: it answers what the first completion made.
            followingId = due is null ? null : await db.DutyOccurrences
                .Where(o => o.RecurringDutyId == occurrence.RecurringDutyId && o.OrgUnitId == occurrence.OrgUnitId && o.DueDate == due)
                .Select(o => (Guid?)o.Id).FirstOrDefaultAsync(ct);
            return new RegisterDutyCompletion(await Reread(occurrence.Id, ct), followingId is { } f ? await Reread(f, ct) : null);
        }
        var before = occurrence.Status;
        occurrence.Status = "done";
        occurrence.CompletedAt = clock.GetUtcNow().UtcDateTime;
        occurrence.CompletedById = person;
        occurrence.Note = body.Note ?? "";
        occurrence.Version += 1;
        await db.SaveChangesAsync(ct);
        DutyOccurrence? following = null;
        if (due is { } nextDue)
        {
            following = await Occurrence(duty.Id, occurrence.TenantObligationId, occurrence.OrgUnitId, nextDue, occurrence.OwnerId, occurrence.OwnerTeamId, ct)
                        ?? await db.DutyOccurrences.FirstAsync(o => o.RecurringDutyId == duty.Id && o.OrgUnitId == occurrence.OrgUnitId && o.DueDate == nextDue, ct);
        }
        await auditor.Record(new AuditEntry(DutyCompleted, "duty_occurrence", occurrence.Id, $"{duty.Title}, {occurrence.DueDate:yyyy-MM-dd}",
            "Duty occurrence completed.", Before: new { status = before },
            After: new { status = "done", noted = occurrence.Note.Length > 0, nextOccurrenceId = following?.Id, nextDueDate = following?.DueDate }), ct);
        return new RegisterDutyCompletion(await Reread(occurrence.Id, ct), following is null ? null : await Reread(following.Id, ct));
    }

    private IQueryable<DutyOccurrence> Query() => db.DutyOccurrences.Include(o => o.Owner).Include(o => o.CompletedBy);

    private async Task<RegisterDutyOccurrence> Reread(Guid id, CancellationToken ct) => Out(await Query().FirstAsync(o => o.Id == id, ct));

    private static RegisterDutyOccurrence Out(DutyOccurrence o) => new(
        o.Id, o.OrgUnitId, o.DueDate, o.Status, RegisterReading.Person(o.Owner), o.CompletedAt, RegisterReading.Person(o.CompletedBy), EntryLogic.NullIfEmpty(o.Note));
}
