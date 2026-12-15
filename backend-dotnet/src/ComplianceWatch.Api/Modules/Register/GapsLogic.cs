using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// Gaps (REG-03): how the bank falls short of an obligation that applies, with an owner, a
/// severity, a target date and a plan. A risk is accepted by a second person, never the
/// requester, with a fresh step-up; the check constraint gap_four_eyes and the trigger
/// cw_gap_accepted_guard hold the same rule in the database. Audit rows carry ids, keys and
/// dates, never the text a person typed.
/// </summary>
public sealed class GapsLogic(AppDb db, Caller caller, Auditor auditor, RegisterReading reading, EntryLogic entries, TimeProvider clock)
{
    public const string GapRecorded = "register.gap_recorded";
    public const string GapAmended = "register.gap_amended";
    public const string RiskAcceptanceRequested = "register.gap_risk_acceptance_requested";
    public const string RiskAccepted = "register.gap_risk_accepted";
    public const string GapReopened = "register.gap_reopened";
    private static readonly string[] Movable = ["open", "remediating"];
    private static readonly string[] Reopenable = ["closed", "risk_accepted"];

    private IQueryable<Gap> Gaps() => db.Gaps.Include(g => g.TenantObligation).Include(g => g.Owner).Include(g => g.IdentifiedBy)
        .Include(g => g.AcceptanceRequestedBy).Include(g => g.AcceptedBy);

    private async Task<RegisterGapPage> Page(IQueryable<Gap> gaps, (int Limit, int Offset) page, CancellationToken ct)
    {
        var rows = await gaps.OrderBy(g => g.TargetDate == null).ThenBy(g => g.TargetDate).ThenBy(g => g.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new RegisterGapPage(await Out(rows, ct), await gaps.CountAsync(ct));
    }

    private async Task<List<RegisterGap>> Out(List<Gap> rows, CancellationToken ct)
    {
        var risks = await reading.Vocab("risk_rating", rows.Select(g => g.SeverityId), ct);
        var sources = await reading.Vocab("gap_source", rows.Select(g => g.SourceId), ct);
        var statuses = await reading.Vocab("gap_status", rows.Select(g => g.StatusId), ct);
        var teams = await reading.Vocab("team", rows.Select(g => g.OwnerTeamId).OfType<Guid>(), ct);
        var reasons = await reading.Vocab("risk_acceptance_reason", rows.Select(g => g.AcceptanceReasonId).OfType<Guid>(), ct);
        return [.. rows.Select(g => new RegisterGap(
            g.Id, g.TenantObligation.ObligationId, g.OrgUnitId, g.UnitId, g.Title, EntryLogic.NullIfEmpty(g.Description),
            risks[g.SeverityId], sources[g.SourceId], statuses[g.StatusId], RegisterReading.Person(g.Owner),
            g.OwnerTeamId is { } t ? teams[t] : null, g.TargetDate, EntryLogic.NullIfEmpty(g.Remediation),
            RegisterReading.Person(g.IdentifiedBy)!, g.IdentifiedAt,
            g.AcceptanceRequestedById is null ? null : new RegisterRiskAcceptance(
                reasons[g.AcceptanceReasonId!.Value], EntryLogic.NullIfEmpty(g.AcceptanceNote), RegisterReading.Person(g.AcceptanceRequestedBy)!,
                g.AcceptanceRequestedAt!.Value, RegisterReading.Person(g.AcceptedBy), g.AcceptedAt),
            g.Version))];
    }

    private async Task<RegisterGap> Answer(Guid gapId, CancellationToken ct) => (await Out([await Gaps().FirstAsync(g => g.Id == gapId, ct)], ct))[0];

    public async Task<RegisterGapPage> ForObligation(Guid obligationId, (int, int) page, CancellationToken ct)
    {
        await reading.Heading(obligationId, ct);
        return await ObligationPage(obligationId, page, ct);
    }

    public Task<RegisterGapPage> ObligationPage(Guid obligationId, (int, int) page, CancellationToken ct) =>
        Page(Gaps().Where(g => g.TenantObligation.ObligationId == obligationId), page, ct);

    public Task<RegisterGapPage> List(string? status, string? severity, Guid? owner, Guid? entity, DateOnly? from, DateOnly? to, (int, int) page, CancellationToken ct)
    {
        EntryLogic.Text(status, "status", 64);
        EntryLogic.Text(severity, "severity", 64);
        var gaps = Gaps();
        if (status is not null) gaps = gaps.Where(g => g.Status.Key == status);
        if (severity is not null) gaps = gaps.Where(g => g.Severity.Key == severity);
        if (owner is not null) gaps = gaps.Where(g => g.OwnerId == owner);
        if (entity is not null) gaps = gaps.Where(g => g.OrgUnitId == entity);
        if (from is not null) gaps = gaps.Where(g => g.TargetDate >= from);
        if (to is not null) gaps = gaps.Where(g => g.TargetDate <= to);
        return Page(gaps, page, ct);
    }

    private static async Task<T> Row<T>(IQueryable<T> active, Func<T, string> keyOf, string key, string list, CancellationToken ct)
    {
        var rows = await active.ToListAsync(ct);
        return rows.FirstOrDefault(r => keyOf(r) == key)
               ?? throw Problems.Of("unknown_key", $"'{key}' is not in the bank's {list} list. Use one of: {string.Join(", ", rows.Select(keyOf))}.");
    }

    private Task<GapStatus> CategoryRow(string kind, CancellationToken ct) => db.GapStatuses.FirstAsync(s => s.Kind == kind && s.IsSystem, ct);

    private async Task Member(Guid userId, CancellationToken ct)
    {
        if (!await db.Memberships.AnyAsync(m => m.UserId == userId && m.DeactivatedAt == null && m.User.Status == "active", ct))
            throw Problems.Of("unknown_member", "That person is not an active member of the bank.");
    }

    private async Task<(Guid? Owner, Guid? Team)?> Owner(Guid? ownerId, string? ownerTeam, CancellationToken ct)
    {
        EntryLogic.Text(ownerTeam, "ownerTeam", 64);
        if (ownerId is not null && ownerTeam is not null) throw Problems.Of("validation_error", "A gap is owned by a person or a team, not both.");
        if (ownerId is { } person)
        {
            await Member(person, ct);
            return (person, null);
        }
        if (ownerTeam is not null) return (null, (await Row(db.Teams.Where(t => t.Active), t => t.Key, ownerTeam, "team", ct)).Id);
        return null;
    }

    private static void RefuseDoesNotApply(string applicability)
    {
        if (applicability == RegisterReading.DoesNotApply)
            throw new ProblemException(409, "does_not_apply", "This obligation does not apply here, so it has no gap. Set it to apply first.");
    }

    private async Task<Gap> Locked(Guid gapId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM gap WHERE id = {gapId} FOR UPDATE", ct);
        return await db.Gaps.AsTracking().Include(g => g.Status).FirstOrDefaultAsync(g => g.Id == gapId, ct) ?? throw Problems.NotFound("That gap is not here.");
    }

    private async Task<Dictionary<string, object?>> Facts(Guid gapId, CancellationToken ct)
    {
        var v = await db.Gaps.Where(g => g.Id == gapId).Select(g => new
        {
            Severity = g.Severity.Key, Source = g.Source.Key, Status = g.Status.Key, g.OwnerId, OwnerTeam = g.OwnerTeam!.Key, g.TargetDate, g.OrgUnitId, g.UnitId,
        }).FirstAsync(ct);
        return new()
        {
            ["severity"] = v.Severity, ["source"] = v.Source, ["status"] = v.Status, ["ownerId"] = v.OwnerId?.ToString(), ["ownerTeam"] = v.OwnerTeam,
            ["targetDate"] = v.TargetDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["orgUnitId"] = v.OrgUnitId?.ToString(), ["unitId"] = v.UnitId?.ToString(),
        };
    }

    private static void CheckTexts(string? title, string? description, string? remediation, bool titleRequired)
    {
        if (titleRequired ? title is null || title.Length is < 1 or > 300 : title is { Length: < 1 or > 300 })
            throw Problems.Invalid("title", "length", "Give a title of 1 to 300 characters.");
        EntryLogic.Text(description, "description", 4000);
        EntryLogic.Text(remediation, "remediation", 4000);
    }

    public async Task<RegisterGap> Create(Guid obligationId, RegisterGapBody body, CancellationToken ct)
    {
        CheckTexts(body.Title, body.Description, body.Remediation, true);
        EntryLogic.Text(body.Severity, "severity", 64);
        EntryLogic.Text(body.Source, "source", 64);
        var heading = await reading.Heading(obligationId, ct);
        var existing = await db.TenantObligations.FirstOrDefaultAsync(e => e.ObligationId == obligationId, ct);
        if (existing is not null) RefuseDoesNotApply(existing.Applicability);
        var orgUnitId = body.OrgUnitId;
        if (body.UnitId is { } unitId)
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM soa_unit WHERE id = {unitId} FOR UPDATE", ct);
            var unit = await db.SoaUnits.Include(u => u.Scope)
                .FirstOrDefaultAsync(u => u.Id == unitId && u.RemovedAt == null && u.Scope.TenantObligation.ObligationId == obligationId, ct);
            if (unit is null || (orgUnitId is not null && orgUnitId != unit.Scope.OrgUnitId))
                throw Problems.Of("unknown_unit", "That unit is not one of this obligation's units for this legal entity.");
            RefuseDoesNotApply(unit.Applicability);
            orgUnitId = unit.Scope.OrgUnitId;
        }
        if (orgUnitId is { } entityId)
        {
            if (!await db.OrgUnits.AnyAsync(u => u.Id == entityId && u.Kind == "legal_entity", ct)) throw Problems.NotFound("That legal entity is not here.");
            if (existing is not null && await db.TenantObligationScopes.FirstOrDefaultAsync(
                    s => s.TenantObligationId == existing.Id && s.OrgUnitId == entityId && s.ProductId == null, ct) is { } scope)
                RefuseDoesNotApply(scope.Applicability);
        }
        if (body.Severity is null || body.Source is null) throw Problems.Invalid("severity", "required", "Give a severity and a source.");
        var severity = await Row(db.RiskRatings.Where(r => r.Active), r => r.Key, body.Severity, "risk_rating", ct);
        var source = await Row(db.GapSources.Where(r => r.Active), r => r.Key, body.Source, "gap_source", ct);
        var owner = await Owner(body.OwnerId, body.OwnerTeam, ct);
        var entry = (await entries.EnsureEntries(new Dictionary<Guid, Heading> { [obligationId] = heading }, ct))[obligationId];
        var gap = new Gap
        {
            Id = Guid.CreateVersion7(), TenantObligationId = entry.Id, OrgUnitId = orgUnitId, UnitId = body.UnitId, Title = body.Title,
            Description = body.Description ?? "", StatusId = (await CategoryRow("open", ct)).Id, IdentifiedById = caller.RequireUserId(),
            IdentifiedAt = clock.GetUtcNow().UtcDateTime, TargetDate = body.TargetDate, Remediation = body.Remediation ?? "", AcceptanceNote = "",
            SeverityId = severity.Id, SourceId = source.Id, OwnerId = owner?.Owner, OwnerTeamId = owner?.Team, Version = 1,
        };
        db.Gaps.Add(gap);
        await db.SaveChangesAsync(ct);
        var after = await Facts(gap.Id, ct);
        after["obligationId"] = obligationId.ToString();
        await auditor.Record(new AuditEntry(GapRecorded, "gap", gap.Id, gap.Title, "Gap recorded.", After: after), ct);
        return await Answer(gap.Id, ct);
    }

    public async Task<RegisterGap> Update(Guid gapId, RegisterGapPatch body, int? expected, CancellationToken ct)
    {
        CheckTexts(body.Title, body.Description, body.Remediation, false);
        EntryLogic.Text(body.Severity, "severity", 64);
        EntryLogic.Text(body.Status, "status", 64);
        var gap = await Locked(gapId, ct);
        if (expected != gap.Version) throw Problems.Of("stale_write", "Someone changed this gap since you read it. Reload it and try again.");
        var factsSent = body.Title is not null || body.Description is not null || body.Remediation is not null || body.Severity is not null || body.TargetDate is not null;
        if (factsSent)
        {
            if (gap.Status.Kind == "risk_accepted")
                throw Problems.Of("invalid_transition", "The risk on this gap was accepted as it stands. Reopen the gap to change it.");
            if (gap.AcceptanceRequestedById is not null)
                throw Problems.Of("request_pending", "A risk acceptance is waiting for approval on this gap as it stands. Close the gap or wait for the decision.");
        }
        var before = await Facts(gap.Id, ct);
        var edited = new List<string>();
        if (body.Title is not null) { gap.Title = body.Title; edited.Add("title"); }
        if (body.Description is not null) { gap.Description = body.Description; edited.Add("description"); }
        if (body.Remediation is not null) { gap.Remediation = body.Remediation; edited.Add("remediation"); }
        if (body.TargetDate is not null) gap.TargetDate = body.TargetDate;
        if (body.Severity is not null) gap.SeverityId = (await Row(db.RiskRatings.Where(r => r.Active), r => r.Key, body.Severity, "risk_rating", ct)).Id;
        if (await Owner(body.OwnerId, body.OwnerTeam, ct) is { } owner)
        {
            gap.OwnerId = owner.Owner;
            gap.OwnerTeamId = owner.Team;
        }
        if (body.Status is not null)
        {
            var target = await Row(db.GapStatuses.Where(s => s.Active), s => s.Key, body.Status, "gap_status", ct);
            if (!Movable.Contains(gap.Status.Kind) || target.Kind is not ("open" or "remediating" or "closed"))
                throw Problems.Of("invalid_transition", "A gap moves between open and remediating and on to closed here; accept a risk or reopen a gap with its own action.");
            gap.StatusId = target.Id;
            if (target.Kind == "closed")
            {
                gap.ClosedById = caller.RequireUserId();
                gap.ClosedAt = clock.GetUtcNow().UtcDateTime;
                NoAcceptance(gap);
            }
        }
        gap.Version += 1;
        await db.SaveChangesAsync(ct);
        var after = await Facts(gap.Id, ct);
        after["edited"] = edited;
        await auditor.Record(new AuditEntry(GapAmended, "gap", gap.Id, gap.Title, "Gap amended.", Before: before, After: after), ct);
        return await Answer(gap.Id, ct);
    }

    private static void NoAcceptance(Gap gap)
    {
        gap.AcceptanceReasonId = null;
        gap.AcceptanceNote = "";
        gap.AcceptanceRequestedById = null;
        gap.AcceptanceRequestedAt = null;
        gap.AcceptedById = null;
        gap.AcceptedAt = null;
    }

    public async Task<RegisterGap> RequestAcceptance(Guid gapId, RegisterRiskAcceptanceBody body, CancellationToken ct)
    {
        EntryLogic.Text(body.Reason, "reason", 64);
        EntryLogic.Text(body.Note, "note", 2000);
        var gap = await Locked(gapId, ct);
        if (!Movable.Contains(gap.Status.Kind)) throw Problems.Of("invalid_transition", "Only an open or remediating gap can have its risk accepted.");
        if (gap.AcceptanceRequestedById is not null) throw Problems.Of("request_pending", "A risk acceptance is already waiting for approval on this gap.");
        if (body.Reason is null) throw Problems.Invalid("reason", "required", "Give a reason.");
        var reason = await Row(db.RiskAcceptanceReasons.Where(r => r.Active), r => r.Key, body.Reason, "risk_acceptance_reason", ct);
        var person = caller.RequireUserId();
        gap.AcceptanceReasonId = reason.Id;
        gap.AcceptanceNote = body.Note ?? "";
        gap.AcceptanceRequestedById = person;
        gap.AcceptanceRequestedAt = clock.GetUtcNow().UtcDateTime;
        gap.Version += 1;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(RiskAcceptanceRequested, "gap", gap.Id, gap.Title, "Risk acceptance requested.",
            After: new { reason = reason.Key, requestedBy = person.ToString() }), ct);
        return await Answer(gap.Id, ct);
    }

    /// <summary>The second person approves with a fresh step-up; the requester never can (four eyes).</summary>
    public async Task<RegisterGap> ApproveAcceptance(Guid gapId, Guid stepUpEventId, CancellationToken ct)
    {
        var gap = await Locked(gapId, ct);
        if (gap.AcceptanceRequestedById is null || gap.AcceptedById is not null || !Movable.Contains(gap.Status.Kind))
            throw Problems.Of("invalid_transition", "No risk acceptance is waiting for approval on this gap.");
        var approver = caller.RequireUserId();
        if (gap.AcceptanceRequestedById == approver)
            throw Problems.Of("four_eyes_violation", "You asked for this risk to be accepted, so someone else approves it.");
        var before = await Facts(gap.Id, ct);
        gap.StatusId = (await CategoryRow("risk_accepted", ct)).Id;
        gap.AcceptedById = approver;
        gap.AcceptedAt = clock.GetUtcNow().UtcDateTime;
        gap.Version += 1;
        await db.SaveChangesAsync(ct);
        var after = await Facts(gap.Id, ct);
        after["reason"] = await db.RiskAcceptanceReasons.Where(r => r.Id == gap.AcceptanceReasonId).Select(r => r.Key).FirstOrDefaultAsync(ct);
        after["requestedBy"] = gap.AcceptanceRequestedById.ToString();
        after["approvedBy"] = approver.ToString();
        await auditor.Record(new AuditEntry(RiskAccepted, "gap", gap.Id, gap.Title, "Risk accepted.", Before: before, After: after, StepUpEventId: stepUpEventId), ct);
        return await Answer(gap.Id, ct);
    }

    public async Task<RegisterGap> Reopen(Guid gapId, CancellationToken ct)
    {
        var gap = await Locked(gapId, ct);
        if (!Reopenable.Contains(gap.Status.Kind)) throw Problems.Of("invalid_transition", "Only a closed or risk-accepted gap can be reopened.");
        var before = await Facts(gap.Id, ct);
        NoAcceptance(gap);
        gap.ClosedById = null;
        gap.ClosedAt = null;
        gap.StatusId = (await CategoryRow("open", ct)).Id;
        gap.Version += 1;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(GapReopened, "gap", gap.Id, gap.Title, "Gap reopened.", Before: before, After: await Facts(gap.Id, ct)), ct);
        return await Answer(gap.Id, ct);
    }
}

/// <summary>
/// The risk acceptances behind Today's "Decide now" panel (identity/me_logic.py): what
/// <see cref="GapsLogic.ApproveAcceptance"/> would take from this person. Asked for, not yet
/// accepted, on an open or remediating gap, and never the person's own request. 0 without
/// risk.accept.approve.
/// </summary>
public sealed class RiskAcceptanceCounter(AppDb db) : IMeCounter
{
    public async Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct) => new Dictionary<string, int>
    {
        ["riskAcceptances"] = caller.Has(Permissions.RiskAcceptApprove)
            ? await db.Gaps.CountAsync(g => g.AcceptanceRequestedById != null && g.AcceptanceRequestedById != caller.UserId && g.AcceptedById == null
                && (g.Status.Kind == "open" || g.Status.Kind == "remediating"), ct)
            : 0,
    };
}
