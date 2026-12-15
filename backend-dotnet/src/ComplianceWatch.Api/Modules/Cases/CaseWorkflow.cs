using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// The case's moves (CAS-02, CAS-03, CAS-06, CAS-08; D-92): triage, dismissal, restore, the
/// one-person close, the assessment and sign-off. Each loads the case under a row lock, checks
/// If-Match, sets what its move supplies and calls <see cref="CaseCore.Transition"/>. A key is
/// resolved against its list, else 422 unknown_key.
/// </summary>
public sealed class CaseWorkflow(AppDb db, Caller caller, Auditor auditor, CaseCore core)
{
    private static readonly HashSet<string> OnePersonCloseFrom = [Category.Assigned, Category.Assessing];
    private static readonly HashSet<string> Savable = [Category.Assessing, Category.Implementing];
    private static readonly HashSet<string> Applies = ["yes", "partly", "no"];

    private Guid Me => caller.RequireUserId();

    private async Task<ChangeCase> Open(Guid changeId, int? expected, CancellationToken ct)
    {
        var c = await core.Load(changeId, forUpdate: true, ct);
        CaseCore.CheckVersion(expected, c.Version);
        return c;
    }

    // --- Triage, dismissal, restore and the one-person close ---

    /// <summary>new to assigned, with a confirmed urgency and an owner who works cases, who is told; optionally a team beside the owner.</summary>
    public async Task<CasesCase> Triage(Guid changeId, int? expected, CasesTriageBody body, CancellationToken ct)
    {
        var urgencyKey = Field.Key("urgency", body.Urgency);
        if (body.OwnerId == Guid.Empty) throw Problems.Invalid("ownerId", "required", "Choose an owner.");
        var teamKey = Field.OptionalKey("ownerTeam", body.OwnerTeam);
        var subKey = Field.OptionalKey("subStatus", body.SubStatus);
        var c = await Open(changeId, expected, ct);
        var urgency = await core.Row(VocabList.Urgency, urgencyKey, ct);
        c.UrgencyId = urgency.Id;
        c.UrgencyConfirmed = true;
        // Anyone but an active member whose roles work a case is refused as no owner at all.
        if (!await core.Holding(Permissions.CasesWork).AnyAsync(id => id == body.OwnerId, ct)) throw CaseState.Refusal("owner_required");
        c.OwnerId = body.OwnerId;
        var team = teamKey is null ? null : await core.Row(VocabList.Team, teamKey, ct);
        c.OwnerTeamId = team?.Id;
        c.SubStatusId = subKey is null ? null : (await core.Row(VocabList.SubStatus, subKey, ct, kind: Category.Assigned)).Id;
        c.TriagedById = Me;
        c.TriagedAt = core.Now;
        var audit = new Dictionary<string, object?> { ["ownerId"] = body.OwnerId.ToString(), ["urgency"] = urgency.Key };
        if (team is not null) audit["ownerTeam"] = team.Key;
        await core.Transition(c, Category.Assigned, ct, audit: audit,
            notify: new Notice("assigned", CaseCore.SubjectType, c.Id, [new NoticeCandidate(body.OwnerId, "owner")], Me));
        return await core.Response(changeId, ct);
    }

    /// <summary>new to dismissed, with a reason from the organisation's list.</summary>
    public async Task<CasesCase> Dismiss(Guid changeId, int? expected, CasesReasonBody body, CancellationToken ct)
    {
        var key = Field.Key("reasonKey", body.ReasonKey);
        var c = await Open(changeId, expected, ct);
        var reason = await core.Row(VocabList.DismissalReason, key, ct);
        c.DismissedReasonId = reason.Id;
        c.DismissedById = Me;
        c.DismissedAt = core.Now;
        c.SubStatusId = null;
        await core.Transition(c, Category.Dismissed, ct, audit: new Dictionary<string, object?> { ["reasonKey"] = reason.Key });
        return await core.Response(changeId, ct);
    }

    /// <summary>
    /// dismissed, or a one-person close, back to new. The state machine reads the close reason,
    /// so the decision is cleared only once the move is allowed; the ledger and the audit keep it.
    /// </summary>
    public async Task<CasesCase> Restore(Guid changeId, int? expected, CancellationToken ct)
    {
        var c = await Open(changeId, expected, ct);
        await core.Transition(c, Category.New, ct);
        c.DismissedReasonId = c.DismissedById = null;
        c.DismissedAt = null;
        c.CloseReasonId = c.SubStatusId = null;
        c.ClosedAt = null;
        c.ClosedNote = "";
        await db.SaveChangesAsync(ct);
        return await core.Response(changeId, ct);
    }

    /// <summary>
    /// assigned or assessing to closed on one person's word (D-92); the note stays on the case
    /// and the ledger row. Never from signoff: that edge is sign-off's.
    /// </summary>
    public async Task<CasesCase> CloseWithoutAction(Guid changeId, int? expected, CasesCloseBody body, CancellationToken ct)
    {
        var key = Field.Key("reasonKey", body.ReasonKey);
        var note = Field.Text("note", body.Note, 0, 2000);
        var c = await Open(changeId, expected, ct);
        if (!OnePersonCloseFrom.Contains(c.Status)) throw CaseState.Refusal("invalid_transition");
        var reason = await core.Row(VocabList.CloseReason, key, ct);
        c.CloseReasonId = reason.Id;
        c.ClosedNote = note;
        c.ClosedAt = core.Now;
        c.SubStatusId = null;
        await core.Transition(c, Category.Closed, ct, note, new Dictionary<string, object?> { ["reasonKey"] = reason.Key });
        return await core.Response(changeId, ct);
    }

    // --- The assessment ---

    /// <summary>assigned to assessing, opening an empty assessment at version 1. A restored and re-triaged case keeps the one it has.</summary>
    public async Task<CasesCase> StartAssessment(Guid changeId, int? expected, CancellationToken ct)
    {
        var c = await Open(changeId, expected, ct);
        c.SubStatusId = null;
        await core.Transition(c, Category.Assessing, ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO impact_assessment (id, applies, why, what_must_change, saved, version, case_id)
            VALUES ({Guid.CreateVersion7()}, 'yes', '', '', false, 1, {c.Id}) ON CONFLICT (case_id) DO NOTHING
            """, ct);
        return await core.Response(changeId, ct);
    }

    /// <summary>
    /// The whole assessment, replacing what was saved, under the case's If-Match. applies = no
    /// closes a case and needs cases.work, refused before anything else is read.
    /// </summary>
    public async Task<CasesCase> SaveAssessment(Guid changeId, int? expected, CasesAssessmentBody body, CancellationToken ct)
    {
        if (!Applies.Contains(body.Applies ?? "")) throw Problems.Invalid("applies", "enum", "Choose yes, partly or no.");
        var why = Field.Text("why", body.Why, 1, 4000);
        var whatMustChange = Field.Text("whatMustChange", body.WhatMustChange, 0, 4000);
        var effortKey = Field.OptionalKey("effort", body.Effort);
        var subKey = Field.OptionalKey("subStatus", body.SubStatus);
        var c = await core.Load(changeId, forUpdate: true, ct);
        var closes = body.Applies == "no";
        if (closes && !caller.Has(Permissions.CasesWork))
            throw new ProblemException(403, "permission_denied", "Only someone who works the case can close it as not applicable.")
            {
                RequiredPermission = Permissions.CasesWork,
            };
        CaseCore.CheckVersion(expected, c.Version);
        if (!Savable.Contains(c.Status)) throw CaseState.Refusal("invalid_transition");
        var endingIn = closes ? Category.Closed : c.Status;
        var effort = effortKey is null ? null : await core.Row(VocabList.Effort, effortKey, ct);
        var sub = subKey is null ? null : await core.Row(VocabList.SubStatus, subKey, ct, kind: endingIn);
        c.SubStatusId = sub?.Id;

        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM impact_assessment WHERE case_id = {c.Id} FOR UPDATE", ct);
        var assessment = await db.ImpactAssessments.AsTracking().SingleAsync(a => a.CaseId == c.Id, ct);
        assessment.Applies = body.Applies!;
        assessment.Why = why;
        assessment.WhatMustChange = whatMustChange;
        assessment.InternalDeadline = body.InternalDeadline;
        assessment.EffortId = effort?.Id;
        assessment.Saved = true;
        assessment.SavedById = Me;
        assessment.SavedAt = core.Now;
        assessment.Version += 1;
        string? closeReason = null;
        if (closes)
        {
            var reason = await db.CloseReasons.Where(r => r.Kind == CloseKind.NotApplicable && r.Active)
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Key).Select(r => new { r.Id, r.Key }).FirstOrDefaultAsync(ct);
            c.CloseReasonId = reason?.Id;
            closeReason = reason?.Key;
            c.ClosedAt = core.Now;
            await core.Transition(c, Category.Closed, ct);
        }
        else
        {
            c.Version += 1;
            c.UpdatedAt = core.Now;
            await db.SaveChangesAsync(ct);
        }
        await auditor.Record(new AuditEntry("case.assessment_saved", CaseCore.SubjectType, c.Id, c.Change.Title,
            $"{caller.Label} saved the impact assessment.",
            After: new
            {
                applies = assessment.Applies,
                internalDeadline = assessment.InternalDeadline?.ToString("yyyy-MM-dd"),
                effort = effort?.Key,
                subStatus = sub?.Key,
                closeReason,
                version = c.Version,
            }), ct);
        return await core.Response(changeId, ct);
    }

    // --- Sign-off ---

    /// <summary>
    /// implementing to signoff, with no open action and clean evidence. A refusal for either
    /// carries the counts beside its code. The organisation's approvers, the requester left out, are told.
    /// </summary>
    public async Task<CasesCase> RequestSignoff(Guid changeId, int? expected, CancellationToken ct)
    {
        var c = await Open(changeId, expected, ct);
        c.SignoffRequestedById = Me;
        c.SignoffRequestedAt = core.Now;
        var approvers = await core.Holding(Permissions.CasesSignoff).Where(id => id != Me).Distinct().OrderBy(id => id).ToListAsync(ct);
        try
        {
            await core.Transition(c, Category.Signoff, ct,
                notify: new Notice("signoff_requested", CaseCore.SubjectType, c.Id, approvers.Select(id => new NoticeCandidate(id, "approver")).ToList(), Me));
        }
        catch (ProblemException refusal) when (refusal.Code is "open_actions" or "evidence_missing")
        {
            var facts = await core.Facts(c, Me, ct);
            throw refusal.With("openActionCount", facts.OpenActionCount).With("cleanEvidenceCount", facts.CleanEvidenceCount);
        }
        return await core.Response(changeId, ct);
    }

    /// <summary>
    /// signoff to closed by a second person, never the requester, the step-up named on the
    /// audit row. A delegate approves under their own cases.signoff; the audit row also names
    /// the absent approvers who named them (TEN-04), never the requester.
    /// </summary>
    public async Task<CasesCase> ApproveSignoff(Guid changeId, int? expected, CasesNoteBody body, Guid stepUpEventId, CancellationToken ct)
    {
        var note = Field.Text("note", body.Note, 0, 2000);
        var c = await Open(changeId, expected, ct);
        // The sign-off edge only; assigned and assessing reach closed by the one-person close.
        if (c.Status != Category.Signoff) throw CaseState.Refusal("invalid_transition");
        c.SignedOffById = Me;
        c.CloseReasonId = await db.CloseReasons.Where(r => r.Key == CloseKind.SignedOff).Select(r => r.Id).SingleAsync(ct);
        c.ClosedNote = note;
        c.ClosedAt = core.Now;
        var (_, today) = await core.OrgClock(ct);
        var requester = c.SignoffRequestedById;
        var signers = core.Holding(Permissions.CasesSignoff);
        var absent = await db.Memberships
            .Where(m => m.DelegateId == Me && m.OutOfOfficeUntil >= today && m.DeactivatedAt == null && m.UserId != requester && signers.Contains(m.UserId))
            .Select(m => m.UserId).Distinct().ToListAsync(ct);
        var onBehalfOf = absent.Select(id => id.ToString()).Order(StringComparer.Ordinal).ToList();
        await core.Transition(c, Category.Closed, ct, note,
            onBehalfOf.Count > 0 ? new Dictionary<string, object?> { ["onBehalfOf"] = onBehalfOf } : null, stepUpEventId);
        return await core.Response(changeId, ct);
    }

    /// <summary>signoff back to implementing with the second person's note. The request is cleared, so the next is a fresh one.</summary>
    public async Task<CasesCase> SendBack(Guid changeId, int? expected, CasesNoteBody body, CancellationToken ct)
    {
        var note = Field.Text("note", body.Note, 0, 2000);
        var c = await Open(changeId, expected, ct);
        c.SignoffRequestedById = null;
        c.SignoffRequestedAt = null;
        await core.Transition(c, Category.Implementing, ct, note);
        return await core.Response(changeId, ct);
    }
}
