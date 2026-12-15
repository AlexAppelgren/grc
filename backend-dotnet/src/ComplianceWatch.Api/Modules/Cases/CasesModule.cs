using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Mvc;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// The organisation's case for each regulatory change, from triage to sign-off (CAS-01 to
/// CAS-08), with its actions, evidence, assessment, "So what?", obligation links and case
/// file; the reminders and escalations on its dates; and the cases counts of /me. Routes
/// only: every rule is in the logic classes.
/// </summary>
public sealed class CasesModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => CasesSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddScoped<CaseCore>();
        services.AddScoped<CaseWorkflow>();
        services.AddScoped<CaseActions>();
        services.AddScoped<CaseEvidence>();
        services.AddScoped<CaseJudgement>();
        services.AddScoped<CaseFile>();
        services.AddScoped<Reports.IExporter, CaseFileExporter>();
        services.AddScoped<IOutboxHandler, CaseCreation>();
        services.AddScoped<IOutboxHandler, FootprintMatching>();
        services.AddScoped<IOutboxHandler, SoWhatDraftApplied>();
        services.AddScoped<IOutboxHandler, EvidenceScan>();
        services.AddScoped<IOutboxHandler, InfectedBytes>();
        services.AddScoped<IScheduledJob, CaseReminders>();
        services.AddScoped<IScheduledJob, CaseEscalation>();
        services.AddScoped<IMeCounter, CaseCounts>();
    }

    private const string Stale = "`stale_write` (409, with `currentVersion`) when If-Match is missing or names an old version";
    private const string Moves = "`invalid_transition` (409) when the case cannot move there from where it is";

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var cases = api.MapGroup("").WithTags("Cases").AddEndpointFilter(CaseProblems.Filter);
        var evidenceRequestMaxBytes = ((IEndpointRouteBuilder)api).ServiceProvider.GetRequiredService<CasesSettings>().EvidenceRequestMaxBytes;
        var change = cases.MapGroup("/changes/{change_id:guid}");

        // --- The workflow ---

        change.MapPost("/triage", ([FromRoute(Name = "change_id")] Guid changeId, CasesTriageBody body, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.Triage(changeId, CaseCore.IfMatchOf(http), body, ct))
            .RequirePermission(Permissions.CasesTriage)
            .WithName("triageChange")
            .WithSummary("Decide how urgent a change is for your bank and who owns it")
            .WithDescription("Moves a new case to assigned with a confirmed urgency, an owner (an active member whose roles hold cases.work, who is notified), an optional owning team and an optional sub-status inside assigned. "
                             + $"Errors: {Stale}; {Moves}; `owner_required` (422) when the owner cannot work cases; `unknown_key` (422, with `vocabulary` and `validKeys`) for a key outside its list; `validation_error` (422); 404 when the change has no case.");

        change.MapPost("/dismiss", ([FromRoute(Name = "change_id")] Guid changeId, CasesReasonBody body, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.Dismiss(changeId, CaseCore.IfMatchOf(http), body, ct))
            .RequirePermission(Permissions.CasesTriage)
            .WithName("dismissChange")
            .WithSummary("Set a change aside as not relevant to your bank, with a reason")
            .WithDescription($"Moves a new case to dismissed with a reason from the dismissal_reason list. Errors: {Stale}; {Moves}; `unknown_key` (422); 404 when the change has no case.");

        change.MapPost("/restore", ([FromRoute(Name = "change_id")] Guid changeId, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.Restore(changeId, CaseCore.IfMatchOf(http), ct))
            .RequirePermission(Permissions.CasesTriage)
            .WithName("restoreChange")
            .WithSummary("Bring a dismissed change back to triage")
            .WithDescription($"Moves a dismissed case, or one closed on one person's word, back to new and clears that decision; the history keeps it. A signed-off case stays closed. Errors: {Stale}; {Moves}; 404 when the change has no case.");

        change.MapPost("/close", ([FromRoute(Name = "change_id")] Guid changeId, CasesCloseBody body, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.CloseWithoutAction(changeId, CaseCore.IfMatchOf(http), body, ct))
            .RequirePermission(Permissions.CasesWork)
            .WithName("closeWithoutAction")
            .WithSummary("Close a case that needs no work, with a reason")
            .WithDescription($"Closes an assigned or assessing case on one person's word with a close reason of kind no_action or not_applicable and an optional note. Errors: {Stale}; {Moves}; `four_eyes_violation` (409) for a reason that needs sign-off; `unknown_key` (422); 404 when the change has no case.");

        change.MapPost("/assessment/start", ([FromRoute(Name = "change_id")] Guid changeId, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.StartAssessment(changeId, CaseCore.IfMatchOf(http), ct))
            .RequirePermission(Permissions.CasesWork)
            .WithName("startAssessment")
            .WithSummary("Start working out what a change means for your bank")
            .WithDescription($"Moves an assigned case to assessing and opens its empty assessment; a case assessed before keeps its assessment. Errors: {Stale}; {Moves}; 404 when the change has no case.");

        change.MapPut("/assessment", ([FromRoute(Name = "change_id")] Guid changeId, CasesAssessmentBody body, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.SaveAssessment(changeId, CaseCore.IfMatchOf(http), body, ct))
            .RequirePermission(Permissions.CasesContribute)
            .WithName("saveAssessment")
            .WithSummary("Save whether a change applies to your bank, why, and what must change")
            .WithDescription("Replaces the whole assessment of an assessing or implementing case under the case's If-Match. applies = no closes an assessing case as not applicable and needs cases.work. "
                             + $"Errors: `permission_denied` (403, requiredPermission cases.work) for applies = no without it; {Stale}; {Moves}; `unknown_key` (422) for an effort or sub-status outside its list; `validation_error` (422); 404 when the change has no case.");

        change.MapPost("/signoff/request", ([FromRoute(Name = "change_id")] Guid changeId, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.RequestSignoff(changeId, CaseCore.IfMatchOf(http), ct))
            .RequirePermission(Permissions.CasesWork)
            .WithName("requestSignoff")
            .WithSummary("Ask a second person to sign off a case")
            .WithDescription($"Moves an implementing case to signoff and notifies the members who sign off, the requester left out. Errors: {Stale}; {Moves}; `open_actions` (409) while an action is open and `evidence_missing` (409) without a clean piece of evidence, both with `openActionCount` and `cleanEvidenceCount`; 404 when the change has no case.");

        change.MapPost("/signoff/approve", ([FromRoute(Name = "change_id")] Guid changeId, CasesNoteBody body, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.ApproveSignoff(changeId, CaseCore.IfMatchOf(http), body, Gates.EnforceStepUp(http), ct))
            .RequirePermission(Permissions.CasesSignoff)
            .RequireStepUp()
            .WithName("approveSignoff")
            .WithSummary("Sign off a case someone else worked, confirming by signing in again")
            .WithDescription("Closes a case waiting for sign-off as signed off. The approver is a second person, never the requester, and confirms with a fresh sign-in; the audit row names the step-up and any absent approvers whose delegate approved. "
                             + $"Errors: `step_up_required` (403) without a fresh step-up; `four_eyes_violation` (409) for the requester; {Stale}; {Moves}; 404 when the change has no case.");

        change.MapPost("/signoff/send-back", ([FromRoute(Name = "change_id")] Guid changeId, CasesNoteBody body, HttpContext http, CaseWorkflow logic, CancellationToken ct) =>
                logic.SendBack(changeId, CaseCore.IfMatchOf(http), body, ct))
            .RequirePermission(Permissions.CasesSignoff)
            .WithName("sendBackSignoff")
            .WithSummary("Send a case back for more work instead of signing it off")
            .WithDescription($"Moves a case waiting for sign-off back to implementing with an optional note, and clears the request. Errors: {Stale}; {Moves}; 404 when the change has no case.");

        // --- The organisation's judgement ---

        change.MapPut("/so-what", ([FromRoute(Name = "change_id")] Guid changeId, CasesSoWhatBody body, CaseJudgement logic, CancellationToken ct) =>
                logic.SaveSoWhat(changeId, body, ct))
            .RequirePermission(Permissions.CasesWork)
            .WithName("saveSoWhat")
            .WithSummary("Say in your own words what a change means for your bank")
            .WithDescription("Replaces the drafted \"So what?\" with the organisation's own wording, which is then confirmed, and raises the case's version. Errors: `validation_error` (422) for an empty text or one over 4000 characters; 404 when the change has no case.");

        change.MapPost("/so-what/confirm", ([FromRoute(Name = "change_id")] Guid changeId, CaseJudgement logic, CancellationToken ct) =>
                logic.ConfirmSoWhat(changeId, ct))
            .RequirePermission(Permissions.CasesWork)
            .WithName("confirmSoWhat")
            .WithSummary("Confirm the drafted wording as your bank's own")
            .WithDescription("Confirms the drafted \"So what?\" as it stands, so it no longer reads as an AI draft. Errors: 404 when the change has no case or the case holds no wording.");

        change.MapPost("/case/obligation-links", async ([FromRoute(Name = "change_id")] Guid changeId, CasesObligationLinkBody body, CaseJudgement logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.DecideLink(changeId, body.ObligationId, "accepted", ct)))
            .RequirePermission(Permissions.CasesWork)
            .WithName("acceptCaseObligationLink")
            .WithSummary("Confirm that a suggested obligation really is affected for your bank")
            .WithDescription("Stores the organisation's decision that the obligation is affected by the change; no library row changes. Errors: 404 when the change has no case or the obligation is unknown or retired.");

        change.MapDelete("/case/obligation-links/{obligation_id:guid}", ([FromRoute(Name = "change_id")] Guid changeId, [FromRoute(Name = "obligation_id")] Guid obligationId, CaseJudgement logic, CancellationToken ct) =>
                logic.DecideLink(changeId, obligationId, "removed", ct))
            .RequirePermission(Permissions.CasesWork)
            .WithName("removeCaseObligationLink")
            .WithSummary("Say that a suggested obligation is not related to your bank")
            .WithDescription("Stores the organisation's decision that the obligation is not related; nothing is deleted and the answer is the stored decision. Errors: 404 when the change has no case or the obligation is unknown or retired.");

        change.MapGet("/case-file", async ([FromRoute(Name = "change_id")] Guid changeId, CaseFile file, CancellationToken ct) =>
                TypedResults.Text(await file.Write(changeId, ct), "text/plain; charset=utf-8"))
            .Produces<string>(200, "text/plain")
            .RequirePermission(Permissions.CasesRead)
            .WithName("getCaseFile")
            .WithSummary("Read a case's whole story as one text that stands alone")
            .WithDescription("The case as plain text in the reader's language: the change, the \"So what?\", the assessment, participants, actions, evidence with hashes and scans, the sign-off with its step-up reference, the outcome and every move; removed items are printed and marked. Errors: 404 when the change has no case.");

        // --- Actions ---

        change.MapGet("/actions", ([FromRoute(Name = "change_id")] Guid changeId, int? limit, int? offset, CaseActions logic, Settings settings, CancellationToken ct) =>
                logic.List(changeId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.CasesRead)
            .WithName("listActions")
            .WithSummary("See what must be done for a case, and by whom")
            .WithDescription("One page of the case's live actions, earliest due date first. Errors: 404 when the change has no case; `validation_error` (422) for a limit outside 1 to the page maximum.");

        change.MapPost("/actions", async ([FromRoute(Name = "change_id")] Guid changeId, CasesActionBody body, HttpContext http, CaseActions logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Add(changeId, CaseCore.IfMatchOf(http), body, ct)))
            .RequirePermission(Permissions.CasesWork)
            .WithName("addAction")
            .WithSummary("Add something that must be done for a case, with an owner and a due date")
            .WithDescription("Adds an action under the case's If-Match; the first moves an assessing case to implementing. The owner is an active member, the case's owner by default. "
                             + $"Errors: `actions_locked` (409) from sign-off on; `invalid_transition` (409) before the assessment starts; `why_required` (422) when the first action finds no saved why; {Stale}; `too_many_actions` (409) at CASE_ACTIONS_MAX; `unknown_member` (422); 404 when the change has no case.");

        cases.MapPatch("/actions/{action_id:guid}", ([FromRoute(Name = "action_id")] Guid actionId, CasesActionPatch body, HttpContext http, CaseActions logic, CancellationToken ct) =>
                logic.Update(actionId, CaseCore.IfMatchOf(http), body, ct))
            .RequirePermission(Permissions.CasesContribute)
            .WithName("updateAction")
            .WithSummary("Change, complete or reopen an action")
            .WithDescription("Changes what is sent under the action's own If-Match: done true completes it in the caller's name, false reopens it. "
                             + "Errors: `actions_locked` (409) from sign-off on; `invalid_transition` (409) outside assessing and implementing; `stale_write` (409, with `currentVersion`); `unknown_member` (422); 404 for an unknown or removed action.");

        cases.MapDelete("/actions/{action_id:guid}", async ([FromRoute(Name = "action_id")] Guid actionId, HttpContext http, CaseActions logic, CancellationToken ct) =>
            {
                await logic.Delete(actionId, CaseCore.IfMatchOf(http), ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.CasesWork)
            .WithName("deleteAction")
            .WithSummary("Remove an action that is no longer needed")
            .WithDescription("Marks the action removed under its own If-Match; the row and its history stay. Errors: `actions_locked` (409) from sign-off on; `invalid_transition` (409); `stale_write` (409, with `currentVersion`); 404 for an unknown or removed action.");

        // --- Evidence ---

        change.MapGet("/evidence", ([FromRoute(Name = "change_id")] Guid changeId, int? limit, int? offset, CaseEvidence logic, Settings settings, CancellationToken ct) =>
                logic.List(changeId, Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.CasesRead)
            .WithName("listEvidence")
            .WithSummary("See the evidence attached to a case, and whether each file passed the scan")
            .WithDescription("One page of the case's live evidence, newest first, each with its scan state. Errors: 404 when the change has no case; `validation_error` (422) for a limit outside 1 to the page maximum.");

        change.MapPost("/evidence", async ([FromRoute(Name = "change_id")] Guid changeId, [FromForm, Required, AllowedValues("file", "link", "reference")] string? kind, [FromForm, Required] string? name, [FromForm] string? url,
                    IFormFile? file, CaseEvidence logic, CancellationToken ct) =>
                TypedResults.Created((string?)null, await logic.Add(changeId, kind, name, url, file, ct)))
            .DisableAntiforgery()
            // The setting decides how large an upload may be, not the server's default.
            .WithMetadata(new RequestSizeLimitAttribute(evidenceRequestMaxBytes))
            .RequirePermission(Permissions.CasesContribute)
            .WithName("addEvidence")
            .WithSummary("Attach a file, a link or a reference to a case as evidence")
            .WithDescription("Attaches evidence as a multipart form (kind, name, url, file). A file's header, extension and bytes must agree on an allowed type of at most EVIDENCE_MAX_BYTES; it is hashed, stored and starts pending until the malware scan decides. A link must be a full https address and is never fetched. "
                             + "Errors: `case_closed` (409) on a closed or dismissed case; `evidence_locked` (409) while it waits for sign-off; `evidence_limit_reached` (409) at CASE_EVIDENCE_MAX; `validation_error` (422) for a refused file, a wrong part or address; `bad_request` (413) for a request far over the file limit; 404 when the change has no case.");

        cases.MapGet("/evidence/{evidence_id:guid}/download", ([FromRoute(Name = "evidence_id")] Guid evidenceId, HttpResponse response, CaseEvidence logic, CancellationToken ct) =>
                logic.Download(evidenceId, response, ct))
            .Produces<byte[]>(200, "application/octet-stream")
            .RequirePermission(Permissions.CasesRead)
            .WithName("downloadEvidence")
            .WithSummary("Download a file attached to a case as evidence")
            .WithDescription("The bytes of a clean file as an attachment, never cached or sniffed; every download is audited. Errors: `scan_pending` (409) while the scan runs; `scan_failed` (422) when it did not pass; 404 for an unknown or removed piece or one that is not a file.");

        cases.MapDelete("/evidence/{evidence_id:guid}", async ([FromRoute(Name = "evidence_id")] Guid evidenceId, CaseEvidence logic, CancellationToken ct) =>
            {
                await logic.Remove(evidenceId, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.CasesWork)
            .WithName("removeEvidence")
            .WithSummary("Remove a piece of evidence from a case")
            .WithDescription("Marks the evidence removed; the row and its hash stay. Errors: `case_closed` (409) on a closed or dismissed case; `evidence_locked` (409) while it waits for sign-off; 404 for an unknown or removed piece.");
    }
}
