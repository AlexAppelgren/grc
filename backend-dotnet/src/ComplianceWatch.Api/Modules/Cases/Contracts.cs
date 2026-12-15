using System.ComponentModel;
using ComplianceWatch.Modules.Feedback;

namespace ComplianceWatch.Modules.Cases;

// The request and response records of the case workflow, named as the Django schema
// components in /openapi.json so the generated TypeScript types keep their names. A person
// is a NamedRef (the Feedback module's record, the contract's one `NamedRef` component).

[Description("A row of a vocabulary as every picker, pill and export reads it: the key to store and compare, the kind when its list has one, and the label in the reader's language.")]
public sealed record VocabRef(
    [property: Description("The row's immutable key, and the only part to store, compare or send back.")] string Key,
    [property: Description("The row's fixed kind where its list has one, else null. An urgency's kind is always null: its tone comes from its key's severity order.")] string? Kind,
    [property: Description("The row's label in the reader's language: their own, then the organisation's default, then English, then the original, then the key itself.")] string Label);

[Description("PUT /changes/{changeId}/so-what: the organisation's own wording of what a change means for it. Saving it marks the text confirmed.")]
public sealed record CasesSoWhatBody(
    [property: Description("What this change means for the organisation, 1 to 4000 characters. Tenant content: never logged, audited as text or sent to a model.")] string Text);

[Description("The \"So what?\" as the organisation holds it, answered by both the save and the confirm.")]
public sealed record CasesSoWhat(
    [property: Description("The organisation's case for the change.")] Guid CaseId,
    [property: Description("The library change the case is about.")] Guid ChangeId,
    [property: Description("The wording held: the library's AI draft until someone saves over it. Null when no draft exists yet.")] string? Text,
    [property: Description("Whether a person confirmed or rewrote the wording. False means the text is still an AI draft.")] bool Confirmed,
    [property: Description("When a person confirmed it, in UTC. Null while it is a draft.")] DateTime? ConfirmedAt,
    [property: Description("The name of the person who confirmed it. Null while it is a draft.")] string? ConfirmedByName,
    [property: Description("True when the text is still the model's words: text present and not confirmed.")] bool IsAiDraft);

[Description("POST /changes/{changeId}/case/obligation-links: the organisation accepts a suggested obligation as affected by the change.")]
public sealed record CasesObligationLinkBody(
    [property: Description("The active library obligation to accept. An unknown one answers 404; no library row is written.")] Guid ObligationId);

[Description("One obligation-link decision of the organisation. The library's own link is unchanged by it.")]
public sealed record CasesObligationLink(
    [property: Description("The library obligation the decision is about.")] Guid ObligationId,
    [property: Description("The obligation's title in the reader's language.")] string Title,
    [property: Description("The short name of the obligation's instrument, at most INSTRUMENT_SHORT_NAME_MAX_WORDS words (3 by default), else its compact official reference.")] string InstrumentShortName,
    [property: Description("Where in the instrument the obligation sits.")] string RefLabel,
    [property: Description("What the organisation said: accepted (the case works it) or removed (not related; stored, not deleted).")] string Decision,
    [property: Description("When the organisation decided, in UTC.")] DateTime DecidedAt,
    [property: Description("Who decided. Null only for a decision the system made.")] string? DecidedByName);

[Description("The case's impact assessment: whether the change applies, why, what must change, the organisation's own deadline and the effort.")]
public sealed record CasesAssessment(
    [property: Description("Whether the change applies: yes, partly or no. It never says the organisation complies.")] string Applies,
    [property: Description("Why the change matters, at most 4000 characters. Null until written.")] string? Why,
    [property: Description("What must change, at most 4000 characters. Null when nobody wrote it.")] string? WhatMustChange,
    [property: Description("The organisation's own deadline, a plain date, or null.")] DateOnly? InternalDeadline,
    [property: Description("How big the work is, from the effort_size vocabulary (s, m and l on day one), or null.")] VocabRef? Effort,
    [property: Description("Whether a person has saved it. False while it is the empty form the assessment started with.")] bool Saved,
    [property: Description("Who last saved it, or null.")] NamedRef? SavedBy,
    [property: Description("When it was last saved, in UTC, or null.")] DateTime? SavedAt,
    [property: Description("The assessment's own version, starting at 1. Informational: a save sends the case's version in If-Match.")] int Version);

[Description("The organisation's case for one regulatory change, as every workflow move answers it.")]
public sealed record CasesCase(
    [property: Description("The case. One per change.")] Guid Id,
    [property: Description("The library change the case is about, and the address of every workflow route.")] Guid ChangeId,
    [property: Description("The fixed category: new (needs triage), assigned, assessing, implementing, signoff (waiting for sign-off), closed or dismissed.")] string Status,
    [property: Description("The organisation's sub-status inside the category, from case_sub_status, whose kind is the category; or null.")] VocabRef? SubStatus,
    [property: Description("How soon to act, from the urgency vocabulary (act_now, within_3_months, six_months_plus, monitor, no_action on day one). Its kind is always null.")] VocabRef Urgency,
    [property: Description("Whether a person confirmed the urgency at triage. False means it is still the agent's suggestion.")] bool UrgencyConfirmed,
    [property: Description("Whether the change's scope matches the organisation's footprint. It never says the change applies or that the organisation complies.")] bool FootprintMatch,
    [property: Description("Who owns the case, named at triage, or null.")] NamedRef? Owner,
    [property: Description("The team that owns the case beside the owner, from the team vocabulary, or null.")] VocabRef? OwnerTeam,
    [property: Description("Who triaged the case, or null.")] NamedRef? TriagedBy,
    [property: Description("When it was triaged, in UTC, or null.")] DateTime? TriagedAt,
    [property: Description("Why it was dismissed, from dismissal_reason (out_of_scope, duplicate, already_covered on day one), or null.")] VocabRef? DismissedReason,
    [property: Description("Who dismissed it, or null.")] NamedRef? DismissedBy,
    [property: Description("When it was dismissed, in UTC, or null.")] DateTime? DismissedAt,
    [property: Description("Who asked for sign-off; this person can never sign it off. Null until someone asks.")] NamedRef? SignoffRequestedBy,
    [property: Description("When sign-off was asked for, in UTC, or null.")] DateTime? SignoffRequestedAt,
    [property: Description("The second person who signed it off, or null.")] NamedRef? SignedOffBy,
    [property: Description("Why it was closed, from close_reason, whose kind is signed_off, no_action or not_applicable; or null.")] VocabRef? CloseReason,
    [property: Description("The note written at the close, at most 2000 characters, or null.")] string? ClosedNote,
    [property: Description("When it was closed, in UTC, or null.")] DateTime? ClosedAt,
    [property: Description("The impact assessment once it has started, else null.")] CasesAssessment? Assessment,
    [property: Description("How many live actions are not done. Sign-off can be requested only at 0.")] int OpenActionCount,
    [property: Description("True when the case is implementing, no action is open and at least one piece of evidence passed the scan: the rule the sign-off request checks.")] bool CanRequestSignoff,
    [property: Description("The categories this case may move to next for the reader, from the state machine and its guards.")] IReadOnlyList<string> AllowedTransitions,
    [property: Description("The case's version, raised by every write to it. Send it in If-Match on every workflow write.")] int Version);

[Description("POST /changes/{changeId}/triage: how urgent the change is and who owns it.")]
public sealed record CasesTriageBody(
    [property: Description("A key of the urgency vocabulary, 1 to 64 characters.")] string Urgency,
    [property: Description("The member who will own the case; they must be an active member whose roles hold cases.work.")] Guid OwnerId,
    [property: Description("An optional key of the team vocabulary, at most 64 characters.")] string? OwnerTeam = null,
    [property: Description("An optional key of a case_sub_status row inside assigned, at most 64 characters.")] string? SubStatus = null);

[Description("POST /changes/{changeId}/dismiss: why the organisation is not taking the change on.")]
public sealed record CasesReasonBody(
    [property: Description("A key of the dismissal_reason vocabulary, 1 to 64 characters.")] string ReasonKey);

[Description("POST /changes/{changeId}/close: one person closes a case that needs no work, with a reason.")]
public sealed record CasesCloseBody(
    [property: Description("A key of the close_reason vocabulary, 1 to 64 characters. Only a row of kind no_action or not_applicable closes on one person's word; signed_off answers 409 four_eyes_violation.")] string ReasonKey,
    [property: Description("An optional note for the case file, at most 2000 characters. Never in the audit values.")] string? Note = null);

[Description("The second person's optional word on a sign-off or a send-back.")]
public sealed record CasesNoteBody(
    [property: Description("An optional note stored with the move, at most 2000 characters. Never in the audit values.")] string? Note = null);

[Description("PUT /changes/{changeId}/assessment: the whole assessment, replacing what was saved.")]
public sealed record CasesAssessmentBody(
    [property: Description("Whether the change applies: yes, partly or no. No closes a case being assessed and needs cases.work.")] string Applies,
    [property: Description("Why the change matters, 1 to 4000 characters.")] string Why,
    [property: Description("What must change, at most 4000 characters, empty by default.")] string? WhatMustChange = null,
    [property: Description("The organisation's own deadline, a plain date, or null.")] DateOnly? InternalDeadline = null,
    [property: Description("A key of the effort_size vocabulary, at most 64 characters, or null.")] string? Effort = null,
    [property: Description("An optional key of a case_sub_status row inside the category the case is in after the save, at most 64 characters.")] string? SubStatus = null);

[Description("One thing that must be done for a case, with an owner and a due date.")]
public sealed record CasesAction(
    [property: Description("The action; the address of PATCH and DELETE /actions/{actionId}.")] Guid Id,
    [property: Description("The change whose case the action belongs to.")] Guid ChangeId,
    [property: Description("What must be done, at most 500 characters.")] string Title,
    [property: Description("Who must do it.")] NamedRef Owner,
    [property: Description("When it is due, a plain date. Overdue is judged in the organisation's time zone.")] DateOnly DueDate,
    [property: Description("Whether it is done.")] bool Done,
    [property: Description("When it was marked done, in UTC, or null.")] DateTime? DoneAt,
    [property: Description("Who marked it done, or null.")] NamedRef? DoneBy,
    [property: Description("When it was added, in UTC.")] DateTime CreatedAt,
    [property: Description("The action's version, starting at 1. Send it in If-Match on PATCH and DELETE.")] int Version);

[Description("One page of a case's live actions, earliest due date first.")]
public sealed record CasesActionPage(
    [property: Description("The actions of this page; removed ones are left out.")] IReadOnlyList<CasesAction> Items,
    [property: Description("How many live actions the case has.")] int Total);

[Description("POST /changes/{changeId}/actions: a new action. The first one moves an assessing case to implementing.")]
public sealed record CasesActionBody(
    [property: Description("What must be done, 1 to 500 characters.")] string Title,
    [property: Description("When it is due, a plain date.")] DateOnly DueDate,
    [property: Description("An active member who must do it; null makes the case's owner the owner. Anyone else answers 422 unknown_member.")] Guid? OwnerId = null);

[Description("PATCH /actions/{actionId}: change what is sent and leave the rest. done true completes, false reopens.")]
public sealed record CasesActionPatch(
    [property: Description("A new title, 1 to 500 characters, or null to keep it.")] string? Title = null,
    [property: Description("A new owner, an active member, or null to keep it.")] Guid? OwnerId = null,
    [property: Description("A new due date, or null to keep it.")] DateOnly? DueDate = null,
    [property: Description("True marks it done in the caller's name, false reopens it, null keeps it.")] bool? Done = null);

[Description("One piece of evidence on a case: a file, a link or a reference to an internal document.")]
public sealed record CasesEvidence(
    [property: Description("The evidence; the address of its download and its removal.")] Guid Id,
    [property: Description("What it is: file (scanned and hashed bytes), link (an address never fetched) or reference (a name only).")] string Kind,
    [property: Description("What it is called, at most 500 characters.")] string Name,
    [property: Description("A link's address, else null.")] string? Url,
    [property: Description("A file's size in bytes, else null.")] long? SizeBytes,
    [property: Description("A file's type as the server identified it, else null.")] string? MimeType,
    [property: Description("A file's SHA-256 as sha256: and 64 hex digits, else null.")] string? ContentHash,
    [property: Description("Where the malware scan stands: pending, clean, infected or error. Only clean files download and count for sign-off.")] string ScanState,
    [property: Description("Who added it.")] NamedRef UploadedBy,
    [property: Description("When it was added, in UTC.")] DateTime UploadedAt);

[Description("What POST /changes/{changeId}/evidence answers: the stored evidence; a file starts pending.")]
public sealed record CasesEvidenceCreated(
    [property: Description("The evidence as stored.")] CasesEvidence Evidence);

[Description("One page of a case's live evidence, newest first.")]
public sealed record CasesEvidencePage(
    [property: Description("The evidence of this page; removed pieces are left out.")] IReadOnlyList<CasesEvidence> Items,
    [property: Description("How many live pieces of evidence the case has.")] int Total);
