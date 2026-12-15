using System.ComponentModel;
using ComplianceWatch.Platform.Http;

using FootprintTermRef = ComplianceWatch.Modules.Taxonomy.FootprintTermRef;

namespace ComplianceWatch.Modules.Register;

// The register's wire contract, named as the Django schema components in /openapi.json.
// Enumerated values travel as strings and are checked in the logic, so a wrong value answers
// 422 validation_error with the allowed set, as Django did. "Applies" and "we comply" are two
// separate facts everywhere below (REG-01, REG-02).

[Description("An applicability answer as stored.")]
public sealed record RegisterApplicability(
    [property: Description("The library obligation, as a UUID.")] Guid ObligationId,
    [property: Description("The legal entity answered for, or null for the obligation as a whole.")] Guid? OrgUnitId,
    [property: Description("The Statement of Applicability unit answered for, or null.")] Guid? UnitId,
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, in the bank's own words.")] string Reason,
    [property: Description("When the answer was stored, UTC.")] DateTime DecidedAt,
    [property: Description("The person who set the answer.")] NamedRef DecidedBy,
    [property: Description("The row's version after this write; send it back as If-Match on the next write.")] int Version);

[Description("`PUT /obligations/{obligationId}/applicability`: one confirmed answer.")]
public sealed record RegisterApplicabilityBody(
    [property: Description("One of `applies`, `not_applicable` or `under_assessment` (back to undecided).")] string Applicability,
    [property: Description("Why, 1 to 2000 characters. Stays in the bank.")] string Reason,
    [property: Description("The legal entity to answer for; absent with `unitId` answers for the obligation as a whole.")] Guid? OrgUnitId = null,
    [property: Description("The Statement of Applicability unit to answer for; never together with `orgUnitId`.")] Guid? UnitId = null,
    [property: Description("The `generationId` of the AI draft the reason began from, when it did.")] Guid? ReasonDraftId = null);

[Description("One row of a confirmed batch: the obligation, then the same target and answer as one answer.")]
public sealed record RegisterApplicabilityRow(
    [property: Description("The library obligation, as a UUID.")] Guid ObligationId,
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, 1 to 2000 characters.")] string Reason,
    [property: Description("The legal entity to answer for, or absent.")] Guid? OrgUnitId = null,
    [property: Description("The unit to answer for, or absent; never together with `orgUnitId`.")] Guid? UnitId = null);

[Description("`POST /applicability`: many confirmed answers in one call, at most REGISTER_BULK_MAX (100 by default), each target once.")]
public sealed record RegisterApplicabilityManyBody(
    [property: Description("The answers, at least 1 and at most REGISTER_BULK_MAX, each stored with its own audit event.")] IReadOnlyList<RegisterApplicabilityRow> Rows);

[Description("What a confirmed batch stored, in the order sent.")]
public sealed record RegisterApplicabilityMany(
    [property: Description("Each stored answer, one per row sent, in the same order.")] IReadOnlyList<RegisterApplicability> Items);

[Description("A legal entity of the bank that an obligation spans (D-42).")]
public sealed record RegisterSpannedEntity(
    [property: Description("The legal entity, as a UUID.")] Guid OrgUnitId,
    [property: Description("The legal entity's name, for display.")] string OrgUnitName);

[Description("One version of the bank's reading of a rule, never edited once written.")]
public sealed record RegisterInterpretationVersion(
    [property: Description("The version number, 1 for the first reading.")] int VersionNo,
    [property: Description("How the bank reads the rule, in its own words.")] string Text,
    [property: Description("The person who wrote this version.")] NamedRef Author,
    [property: Description("When it was written, UTC.")] DateTime WrittenAt);

[Description("\"How we read this rule\": the current reading and every earlier one (REG-04).")]
public sealed record RegisterInterpretation(
    [property: Description("The library obligation, as a UUID.")] Guid ObligationId,
    [property: Description("The reading in force, or null; its `versionNo` is the next save's If-Match, 0 when none.")] RegisterInterpretationVersion? Current,
    [property: Description("Every superseded reading, newest first.")] IReadOnlyList<RegisterInterpretationVersion> Earlier);

[Description("`PUT /obligations/{obligationId}/interpretation`: write a new version.")]
public sealed record RegisterInterpretationBody(
    [property: Description("How the bank reads the rule, 1 to 8000 characters.")] string Text);

[Description("One legal entity's row under an obligation that spans several: its own applicability and its own compliance status (REG-01, REG-02, D-42).")]
public sealed record RegisterEntityStatus(
    [property: Description("The legal entity, as a UUID.")] Guid OrgUnitId,
    [property: Description("The legal entity's name, for display.")] string OrgUnitName,
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, in the bank's own words, or null while nobody answered.")] string? ApplicabilityReason,
    [property: Description("When the answer was last set, UTC, or null.")] DateTime? ApplicabilityDecidedAt,
    [property: Description("Who last set the answer, or null.")] NamedRef? ApplicabilityDecidedBy,
    [property: Description("How this entity complies, a row of the bank's `compliance_status` vocabulary.")] VocabRef ComplianceStatus,
    [property: Description("The bank's note on the status, or null.")] string? StatusNote,
    [property: Description("The risk rating, a row of the `risk_rating` vocabulary, or null.")] VocabRef? RiskRating,
    [property: Description("The member who owns the obligation for this entity, or null.")] NamedRef? Owner,
    [property: Description("The owning team, a row of the `team` vocabulary, or null.")] VocabRef? OwnerTeam,
    [property: Description("The business process, or null.")] string? Process,
    [property: Description("The system, or null.")] string? System,
    [property: Description("Where the evidence is kept, or null.")] string? EvidenceLocation,
    [property: Description("The next review date, a plain date, or null.")] DateOnly? NextReviewDate,
    [property: Description("The row's version, 0 for a row nobody has written yet. Send it as If-Match.")] int Version);

[Description("The bank's register entry for one obligation: applicability and compliance status, kept as separate facts, and a row per legal entity where it spans several.")]
public record RegisterEntry(
    [property: Description("The library obligation, as a UUID.")] Guid ObligationId,
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, in the bank's own words, or null.")] string? ApplicabilityReason,
    [property: Description("When the answer was last set, UTC, or null.")] DateTime? ApplicabilityDecidedAt,
    [property: Description("Who last set the answer, or null.")] NamedRef? ApplicabilityDecidedBy,
    [property: Description("How the bank complies; the worst of the applying entities' statuses by category (gap, partly, not assessed, compliant) where they have rows.")] VocabRef ComplianceStatus,
    [property: Description("The bank's note on the status, or null.")] string? StatusNote,
    [property: Description("The risk rating, or null.")] VocabRef? RiskRating,
    [property: Description("The first-line owner, or null.")] NamedRef? FirstLineOwner,
    [property: Description("The compliance contact, or null.")] NamedRef? ComplianceContact,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam,
    [property: Description("The business process, or null.")] string? Process,
    [property: Description("The system, or null.")] string? System,
    [property: Description("Where the evidence is kept, or null.")] string? EvidenceLocation,
    [property: Description("The next review date, or null.")] DateOnly? NextReviewDate,
    [property: Description("One row per legal entity answered for, by the entity's name.")] IReadOnlyList<RegisterEntityStatus> Entities,
    [property: Description("The entry's version, 0 for an entry nobody has written yet. Send it as If-Match.")] int Version,
    [property: Description("When the entry was last written, UTC, or null.")] DateTime? UpdatedAt,
    [property: Description("How the bank reads this rule, current and earlier.")] RegisterInterpretation Interpretation);

[Description("The bank's register entry for one obligation and what the obligation page's panels show on load, in one read.")]
public sealed record RegisterEntryWithPanels(
    Guid ObligationId, string Applicability, string? ApplicabilityReason, DateTime? ApplicabilityDecidedAt, NamedRef? ApplicabilityDecidedBy,
    VocabRef ComplianceStatus, string? StatusNote, VocabRef? RiskRating, NamedRef? FirstLineOwner, NamedRef? ComplianceContact,
    VocabRef? OwnerTeam, string? Process, string? System, string? EvidenceLocation, DateOnly? NextReviewDate,
    IReadOnlyList<RegisterEntityStatus> Entities, int Version, DateTime? UpdatedAt, RegisterInterpretation Interpretation,
    [property: Description("What the obligation page's panels show on load, each part gated by the permission its own route takes.")] RegisterPanels Panels)
    : RegisterEntry(ObligationId, Applicability, ApplicabilityReason, ApplicabilityDecidedAt, ApplicabilityDecidedBy, ComplianceStatus, StatusNote,
        RiskRating, FirstLineOwner, ComplianceContact, OwnerTeam, Process, System, EvidenceLocation, NextReviewDate, Entities, Version, UpdatedAt, Interpretation);

[Description("`PATCH /obligations/{obligationId}/register`: the bank's status and details on the obligation as a whole. Applicability has its own route (D-75). Only the fields sent change.")]
public sealed record RegisterPatch(
    [property: Description("A `compliance_status` key, at most 64 characters; only an obligation that applies takes a status other than one of the `not_assessed` kind.")] string? ComplianceStatus = null,
    [property: Description("The bank's note on the status, at most 4000 characters.")] string? StatusNote = null,
    [property: Description("A `risk_rating` key, at most 64 characters.")] string? RiskRating = null,
    [property: Description("The first-line owner, an active member by user UUID.")] Guid? FirstLineOwnerId = null,
    [property: Description("The compliance contact, an active member by user UUID.")] Guid? ComplianceContactId = null,
    [property: Description("A `team` key, at most 64 characters.")] string? OwnerTeam = null,
    [property: Description("The business process, at most 500 characters.")] string? Process = null,
    [property: Description("The system, at most 500 characters.")] string? System = null,
    [property: Description("Where the evidence is kept, at most 500 characters.")] string? EvidenceLocation = null,
    [property: Description("The next review date, a plain date.")] DateOnly? NextReviewDate = null,
    [property: Description("Why the status is what it is, at most 4000 characters, stored on the assessment row a status change writes.")] string? Rationale = null);

[Description("`PATCH /obligations/{obligationId}/register/entities/{orgUnitId}`: one legal entity's own status and details (REG-02). Only the fields sent change.")]
public sealed record RegisterEntityPatch(
    [property: Description("A `compliance_status` key, at most 64 characters.")] string? ComplianceStatus = null,
    [property: Description("The bank's note on the status, at most 4000 characters.")] string? StatusNote = null,
    [property: Description("A `risk_rating` key, at most 64 characters.")] string? RiskRating = null,
    [property: Description("The entity's owner, an active member by user UUID; clears the owning team.")] Guid? OwnerId = null,
    [property: Description("A `team` key, at most 64 characters; clears the owner.")] string? OwnerTeam = null,
    [property: Description("The business process, at most 500 characters.")] string? Process = null,
    [property: Description("The system, at most 500 characters.")] string? System = null,
    [property: Description("Where the evidence is kept, at most 500 characters.")] string? EvidenceLocation = null,
    [property: Description("The next review date, a plain date.")] DateOnly? NextReviewDate = null,
    [property: Description("Why the status is what it is, at most 4000 characters.")] string? Rationale = null);

[Description("One status assessment, kept unchanged for ever (append-only).")]
public sealed record RegisterAssessment(
    [property: Description("The assessment's UUID.")] Guid Id,
    [property: Description("The legal entity assessed, or null for the obligation as a whole.")] Guid? OrgUnitId,
    [property: Description("The legal entity's name, or null.")] string? OrgUnitName,
    [property: Description("When, UTC.")] DateTime AssessedAt,
    [property: Description("Who assessed.")] NamedRef AssessedBy,
    [property: Description("One of `self_assessment`, `second_line_review`, `internal_audit`, `external_audit` or `regulator`.")] string Method,
    [property: Description("The status assessed.")] VocabRef Status,
    [property: Description("The risk rated at the time, or null.")] VocabRef? RiskRating,
    [property: Description("Why, in the assessor's words.")] string Rationale,
    [property: Description("The next review date set at the time, or null.")] DateOnly? NextReviewDate);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterAssessmentPage(
    [property: Description("The assessments on this page, newest first.")] IReadOnlyList<RegisterAssessment> Items,
    [property: Description("How many assessments in total.")] int Total);

[Description("A request to accept a gap's risk, and its approval by a second person with a step-up.")]
public sealed record RegisterRiskAcceptance(
    [property: Description("Why the risk is accepted, a row of the risk-acceptance reason vocabulary.")] VocabRef Reason,
    [property: Description("The requester's note, or null.")] string? Note,
    [property: Description("Who asked.")] NamedRef RequestedBy,
    [property: Description("When it was asked, UTC.")] DateTime RequestedAt,
    [property: Description("The second person who approved it with a step-up, never the requester; null while waiting.")] NamedRef? ApprovedBy,
    [property: Description("When it was approved, UTC, or null.")] DateTime? ApprovedAt);

[Description("A gap: how the bank falls short of an obligation, with an owner, a severity, a target date and a plan (REG-03).")]
public sealed record RegisterGap(
    [property: Description("The gap's UUID.")] Guid Id,
    [property: Description("The library obligation, as a UUID.")] Guid ObligationId,
    [property: Description("The legal entity, or null for the obligation as a whole.")] Guid? OrgUnitId,
    [property: Description("The Statement of Applicability unit, or null.")] Guid? UnitId,
    [property: Description("What falls short.")] string Title,
    [property: Description("The longer account, or null.")] string? Description,
    [property: Description("How serious, a row of the `risk_rating` vocabulary.")] VocabRef Severity,
    [property: Description("Where it was found, a row of the `gap_source` vocabulary.")] VocabRef Source,
    [property: Description("Where it stands, a row of the `gap_status` vocabulary; its kind is one of `open`, `remediating`, `risk_accepted` and `closed`.")] VocabRef Status,
    [property: Description("The member who owns closing it, or null.")] NamedRef? Owner,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam,
    [property: Description("The target date, or null.")] DateOnly? TargetDate,
    [property: Description("The plan, or null.")] string? Remediation,
    [property: Description("Who recorded it.")] NamedRef IdentifiedBy,
    [property: Description("When it was recorded, UTC.")] DateTime IdentifiedAt,
    [property: Description("The risk acceptance, or null when nobody asked.")] RegisterRiskAcceptance? RiskAcceptance,
    [property: Description("The gap's version. Send it as If-Match.")] int Version);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterGapPage(
    [property: Description("The gaps on this page, by target date then id; no target date last.")] IReadOnlyList<RegisterGap> Items,
    [property: Description("How many gaps match in total.")] int Total);

[Description("`POST /obligations/{obligationId}/gaps`: record a gap.")]
public sealed record RegisterGapBody(
    [property: Description("What falls short, 1 to 300 characters.")] string Title,
    [property: Description("A `risk_rating` key, at most 64 characters.")] string Severity,
    [property: Description("A `gap_source` key, at most 64 characters.")] string Source,
    [property: Description("The longer account, at most 4000 characters.")] string? Description = null,
    [property: Description("The legal entity, or absent for the obligation as a whole.")] Guid? OrgUnitId = null,
    [property: Description("The unit, or absent.")] Guid? UnitId = null,
    [property: Description("The owner, an active member by user UUID; never with `ownerTeam`.")] Guid? OwnerId = null,
    [property: Description("A `team` key, at most 64 characters; never with `ownerId`.")] string? OwnerTeam = null,
    [property: Description("The target date.")] DateOnly? TargetDate = null,
    [property: Description("The plan, at most 4000 characters.")] string? Remediation = null);

[Description("`PATCH /gaps/{gapId}`: amend a gap or move its status; only the fields sent change.")]
public sealed record RegisterGapPatch(
    [property: Description("What falls short, 1 to 300 characters.")] string? Title = null,
    [property: Description("The longer account, at most 4000 characters.")] string? Description = null,
    [property: Description("A `risk_rating` key, at most 64 characters.")] string? Severity = null,
    [property: Description("A `gap_status` key under `open`, `remediating` or `closed`; `risk_accepted` comes only through the approval.")] string? Status = null,
    [property: Description("The owner, an active member by user UUID.")] Guid? OwnerId = null,
    [property: Description("A `team` key, at most 64 characters.")] string? OwnerTeam = null,
    [property: Description("The target date.")] DateOnly? TargetDate = null,
    [property: Description("The plan, at most 4000 characters.")] string? Remediation = null);

[Description("`POST /gaps/{gapId}/accept-risk`: ask for the gap's risk to be accepted.")]
public sealed record RegisterRiskAcceptanceBody(
    [property: Description("A risk-acceptance reason key, at most 64 characters.")] string Reason,
    [property: Description("A note, at most 2000 characters.")] string? Note = null);

[Description("One of the bank's own policies, procedures, controls, processes or systems, as the link dialog offers it (REG-05).")]
public sealed record RegisterInternalItem(
    [property: Description("The item's UUID; send it as `internalItemId`.")] Guid Id,
    [property: Description("What the item is, a row of the `link_kind` vocabulary.")] VocabRef Kind,
    [property: Description("The item's name.")] string Name,
    [property: Description("The bank's own reference, or null.")] string? Reference);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterInternalItemPage(
    [property: Description("The active items on this page, by name.")] IReadOnlyList<RegisterInternalItem> Items,
    [property: Description("How many active items match in total.")] int Total);

[Description("An item of the bank's own linked to an obligation.")]
public sealed record RegisterInternalLink(
    [property: Description("The link's UUID.")] Guid Id,
    [property: Description("What the item is, a row of the `link_kind` vocabulary.")] VocabRef Kind,
    [property: Description("The item's name as the bank calls it.")] string Label,
    [property: Description("Where the item lives, or null. Never fetched by the server.")] string? Url,
    [property: Description("The reference in the bank's GRC system, or null.")] string? ExternalRef,
    [property: Description("The outside system that reference belongs to, or null.")] string? ExternalSystem,
    [property: Description("The internal item, as a UUID.")] Guid InternalItemId,
    [property: Description("Who made the link.")] NamedRef CreatedBy,
    [property: Description("When, UTC.")] DateTime CreatedAt);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterInternalLinkPage(
    [property: Description("The links on this page, oldest first; removed links are not listed.")] IReadOnlyList<RegisterInternalLink> Items,
    [property: Description("How many live links in total.")] int Total);

[Description("`POST /obligations/{obligationId}/internal-links`: link an item of the bank's own, picked or described.")]
public sealed record RegisterInternalLinkBody(
    [property: Description("A `link_kind` key, at most 64 characters.")] string Kind,
    [property: Description("The item's name, 1 to 300 characters.")] string Label,
    [property: Description("An item to link; absent to create one from this call.")] Guid? InternalItemId = null,
    [property: Description("An http or https address, at most 2000 characters. Never fetched.")] string? Url = null,
    [property: Description("The reference in the bank's GRC system, at most 200 characters.")] string? ExternalRef = null,
    [property: Description("The outside system of a new item, at most 100 characters.")] string? ExternalSystem = null,
    [property: Description("The bank's reference for a new item, at most 200 characters.")] string? Reference = null,
    [property: Description("A new item's owner, a member by user UUID; never with `ownerTeamId`.")] Guid? OwnerId = null,
    [property: Description("A new item's owning team, by UUID; never with `ownerId`.")] Guid? OwnerTeamId = null,
    [property: Description("The part of the organisation a new item belongs to.")] Guid? OrgUnitId = null,
    [property: Description("When a new item was last reviewed.")] DateOnly? LastReviewedOn = null,
    [property: Description("When a new item is next due for review.")] DateOnly? NextReviewOn = null);

[Description("A unit as listed: one clause or control of a standard a legal entity follows, in the bank's own words (REG-08).")]
public record RegisterUnit(
    [property: Description("The unit's UUID.")] Guid Id,
    [property: Description("The standard's conformance obligation.")] Guid ObligationId,
    [property: Description("The legal entity the unit belongs to.")] Guid OrgUnitId,
    [property: Description("The bank's reference, such as `A.5.1`.")] string Reference,
    [property: Description("The bank's name for the clause or control.")] string Title,
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, or null.")] string? ApplicabilityReason,
    [property: Description("When the answer was last set, UTC, or null.")] DateTime? ApplicabilityDecidedAt,
    [property: Description("Who last set it, or null.")] NamedRef? ApplicabilityDecidedBy,
    [property: Description("How the bank complies with the unit.")] VocabRef ComplianceStatus,
    [property: Description("True once the unit has a decision, a status or a gap; its reference and title are then fixed.")] bool HasHistory,
    [property: Description("The unit's version. Send it as If-Match.")] int Version);

[Description("One applicability answer a unit was given, as its audit event recorded it.")]
public sealed record RegisterUnitDecision(
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why.")] string Reason,
    [property: Description("Who set it.")] NamedRef DecidedBy,
    [property: Description("When, UTC.")] DateTime DecidedAt);

[Description("A unit as the Statement of Applicability shows it: the unit and its decisions.")]
public sealed record RegisterStatementUnit(
    Guid Id, Guid ObligationId, Guid OrgUnitId, string Reference, string Title, string Applicability, string? ApplicabilityReason,
    DateTime? ApplicabilityDecidedAt, NamedRef? ApplicabilityDecidedBy, VocabRef ComplianceStatus, bool HasHistory, int Version,
    [property: Description("Every answer the unit was given, oldest first.")] IReadOnlyList<RegisterUnitDecision> History)
    : RegisterUnit(Id, ObligationId, OrgUnitId, Reference, Title, Applicability, ApplicabilityReason, ApplicabilityDecidedAt, ApplicabilityDecidedBy, ComplianceStatus, HasHistory, Version);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterUnitPage(
    [property: Description("The units on this page, by reference; removed units are not listed.")] IReadOnlyList<RegisterUnit> Items,
    [property: Description("How many units match in total.")] int Total);

[Description("`POST /obligations/{obligationId}/units`: list one unit.")]
public sealed record RegisterUnitBody(
    [property: Description("The legal entity; its conformance row must apply.")] Guid OrgUnitId,
    [property: Description("The bank's reference, 1 to 64 characters, unique per legal entity.")] string Reference,
    [property: Description("The bank's name for it, 1 to 300 characters.")] string Title);

[Description("`PATCH /units/{unitId}`: rename a unit that has no history yet.")]
public sealed record RegisterUnitPatch(
    [property: Description("The new reference, 1 to 64 characters.")] string? Reference = null,
    [property: Description("The new title, 1 to 300 characters.")] string? Title = null);

[Description("One pasted line: a reference, a title and optionally an answer.")]
public sealed record RegisterUnitPasteLine(
    [property: Description("The reference as pasted, at most 1000 characters.")] string Reference,
    [property: Description("The title as pasted, at most 1000 characters.")] string Title,
    [property: Description("`applies` or `not_applicable`, or absent to leave the unit undecided.")] string? Applicability = null,
    [property: Description("Why, at most 2000 characters; sent with `applicability` and only with it.")] string? Reason = null);

[Description("`POST /obligations/{obligationId}/units/paste`: many units for one entity, with a dry run.")]
public sealed record RegisterUnitPasteBody(
    [property: Description("The legal entity; its conformance row must apply.")] Guid OrgUnitId,
    [property: Description("The pasted lines, at least 1 and at most REGISTER_BULK_MAX.")] IReadOnlyList<RegisterUnitPasteLine> Lines,
    [property: Description("True, the default, stores nothing; false creates the units when no line is refused.")] bool DryRun = true);

[Description("What happens to one pasted line.")]
public sealed record RegisterUnitPasteRow(
    [property: Description("The line's position, from 1.")] int Line,
    [property: Description("The reference, trimmed.")] string Reference,
    [property: Description("The title, trimmed.")] string Title,
    [property: Description("One of `will_create`, `created` or `refused`.")] string Outcome,
    [property: Description("Why a line is refused: `duplicate_reference`, `reference_exists`, `reference_too_long`, `title_too_long`, `empty_line` or `reason_missing`; else null.")] string? Problem,
    [property: Description("The created unit's UUID, or null.")] Guid? UnitId);

[Description("The dry run's or the commit's answer, one row per pasted line.")]
public sealed record RegisterUnitPaste(
    [property: Description("True when nothing was stored.")] bool DryRun,
    [property: Description("How many units were created.")] int Created,
    [property: Description("One row per pasted line, in order.")] IReadOnlyList<RegisterUnitPasteRow> Rows);

[Description("The register filtered by a standard and a legal entity: the conformance row and the entity's units (REG-08).")]
public sealed record RegisterStatementOfApplicability(
    [property: Description("The standard's conformance obligation.")] Guid ObligationId,
    [property: Description("The entity's conformance row, never computed from the units.")] RegisterEntityStatus Conformance,
    [property: Description("The entity's live units on this page, by reference.")] IReadOnlyList<RegisterStatementUnit> Units,
    [property: Description("How many units the entity has under the standard.")] int Total);

[Description("The units of the legal entity the units panel opens on.")]
public sealed record RegisterPanelUnits(
    [property: Description("The legal entity, as a UUID.")] Guid OrgUnitId,
    [property: Description("Its first page of units, up to 100.")] RegisterUnitPage Units);

[Description("One dated instance of a recurring duty in the bank's calendar.")]
public sealed record RegisterDutyOccurrence(
    [property: Description("The occurrence's UUID.")] Guid Id,
    [property: Description("The legal entity, or null for the bank as a whole.")] Guid? OrgUnitId,
    [property: Description("The due date in the bank's time zone.")] DateOnly DueDate,
    [property: Description("One of `upcoming`, `in_progress`, `done`, `missed` or `not_applicable`.")] string Status,
    [property: Description("The owner, or null.")] NamedRef? Owner,
    [property: Description("When it was completed, UTC, or null.")] DateTime? CompletedAt,
    [property: Description("Who completed it, or null.")] NamedRef? CompletedBy,
    [property: Description("The completer's note, or null.")] string? Note);

[Description("A duty the law repeats on this obligation, with its next occurrence.")]
public sealed record RegisterDuty(
    [property: Description("The library's recurring duty.")] Guid Id,
    [property: Description("The duty's title.")] string Title,
    [property: Description("How often it recurs, in words, or null.")] string? RecurrenceNote,
    [property: Description("The next occurrence, or null when the obligation does not apply.")] RegisterDutyOccurrence? NextOccurrence);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterDutyPage(
    [property: Description("The duties on this page, by next due date.")] IReadOnlyList<RegisterDuty> Items,
    [property: Description("How many duties in total.")] int Total);

[Description("`POST /duty-occurrences/{occurrenceId}/complete`.")]
public sealed record RegisterDutyCompleteBody(
    [property: Description("A note, at most 2000 characters.")] string? Note = null);

[Description("The completed occurrence and the next one it generated.")]
public sealed record RegisterDutyCompletion(
    [property: Description("The occurrence as completed.")] RegisterDutyOccurrence Completed,
    [property: Description("The next occurrence, or null when the duty does not recur again.")] RegisterDutyOccurrence? Next);

[Description("One of the bank's active legal entities, with how its answers stand over the obligations the register offers for it (REG-01, FP-05).")]
public sealed record RegisterApplicabilityCompany(
    [property: Description("The legal entity, by id and name.")] NamedRef OrgUnit,
    [property: Description("How many obligations the register offers for it.")] int Offered,
    [property: Description("How many a person answered `applies`.")] int Applies,
    [property: Description("How many a person answered `not_applicable`.")] int NotApplicable,
    [property: Description("How many stand `under_assessment`.")] int UnderAssessment,
    [property: Description("How many nobody has answered.")] int ToDecide);

[Description("A regulation as the \"What applies\" lists name it.")]
public sealed record RegisterApplicabilityInstrument(
    [property: Description("The regulation's UUID.")] Guid Id,
    [property: Description("The regulation's stable key.")] string Key,
    [property: Description("The short name to print, at most INSTRUMENT_SHORT_NAME_MAX_WORDS words or the compact official reference.")] string ShortName,
    [property: Description("Where it applies, a row of the jurisdiction vocabulary.")] VocabRef Jurisdiction);

[Description("What brings a regulation into a legal entity's scope: its regime and the register lines that give the entity that regime.")]
public sealed record RegisterApplicabilityThrough(
    [property: Description("The regulation's regime.")] FootprintTermRef Term,
    [property: Description("The entity's public register lines that give it the regime, in the register's words.")] IReadOnlyList<string> Lines);

[Description("A regulation with at least one obligation the register offers for one legal entity.")]
public sealed record RegisterApplicabilityRegulation(
    [property: Description("The regulation.")] RegisterApplicabilityInstrument Instrument,
    [property: Description("Its regime and the lines that give it.")] RegisterApplicabilityThrough Through,
    [property: Description("How many obligations are offered.")] int Offered,
    [property: Description("How many answered `applies`.")] int Applies,
    [property: Description("How many answered `not_applicable`.")] int NotApplicable,
    [property: Description("How many stand `under_assessment`.")] int UnderAssessment,
    [property: Description("How many nobody has answered.")] int ToDecide);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterApplicabilityRegulationPage(
    [property: Description("The regulations on this page, by stable key.")] IReadOnlyList<RegisterApplicabilityRegulation> Items,
    [property: Description("How many regulations match in total.")] int Total);

[Description("One obligation the register offers for one legal entity, with the answer so far. Never a suggested answer.")]
public sealed record RegisterApplicabilityAnswer(
    [property: Description("The library obligation.")] Guid ObligationId,
    [property: Description("Where it sits in its regulation.")] string RefLabel,
    [property: Description("Its title in the reader's language, empty when none.")] string Title,
    [property: Description("What an answer must name as `orgUnitId`: the entity where the obligation spans two or more, else null.")] Guid? OrgUnitId,
    [property: Description("One of `applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, or null.")] string? Reason,
    [property: Description("When it was last set, UTC, or null.")] DateTime? DecidedAt,
    [property: Description("Who last set it, or null.")] NamedRef? DecidedBy,
    [property: Description("The version the answer lands on, 0 when nobody wrote it.")] int Version,
    [property: Description("Which of the obligation's own scope terms the entity carries.")] IReadOnlyList<FootprintTermRef> MatchedTerms);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record RegisterApplicabilityAnswerPage(
    [property: Description("The offered obligations on this page, by stable key.")] IReadOnlyList<RegisterApplicabilityAnswer> Items,
    [property: Description("How many match in total.")] int Total);

[Description("How many of a regulation's applying obligations show one compliance status.")]
public sealed record RegisterApplicabilityStatusCount(
    [property: Description("The compliance status.")] VocabRef Status,
    [property: Description("How many show it.")] int Count);

[Description("A regulation rolled up for the bank. \"Applies\" and \"we comply\" stay separate facts.")]
public sealed record RegisterInstrumentApplicability(
    [property: Description("How many of its obligations are in the working inventory.")] int InScope,
    [property: Description("How many apply.")] int Applies,
    [property: Description("How many the bank answered `not_applicable` as a whole.")] int NotApplicable,
    [property: Description("How many nobody has answered.")] int UnderAssessment,
    [property: Description("The applying obligations by the status the inventory shows, in the order of the bank's scale.")] IReadOnlyList<RegisterApplicabilityStatusCount> Statuses,
    [property: Description("The companies the regulation offers something for, in the organisation's order.")] IReadOnlyList<RegisterApplicabilityCompany> Companies);

[Description("`POST /applicability/decide-all`: one confirmed decision over everything unanswered for one legal entity, one regulation of it, or the rows ticked.")]
public sealed record RegisterDecideAllBody(
    [property: Description("The legal entity, one of the bank's active legal entities.")] Guid OrgUnitId,
    [property: Description("`applies` or `not_applicable`.")] string Applicability,
    [property: Description("Why, 1 to 2000 characters, stored on every row the run sets.")] string Reason,
    [property: Description("One regulation's stable key, at most 120 characters of letters, digits, hyphens and underscores.")] string? Instrument = null,
    [property: Description("Only these obligations, at least 1, each once, at most REGISTER_DECIDE_ALL_SELECTED_MAX.")] IReadOnlyList<Guid>? ObligationIds = null,
    [property: Description("The `generationId` of the AI draft the reason began from.")] Guid? ReasonDraftId = null);

[Description("One obligation a Decide all run could not set, with the server's reason.")]
public sealed record RegisterDecideAllRefusal(
    [property: Description("The obligation.")] Guid ObligationId,
    [property: Description("Its title, empty when none.")] string Title,
    [property: Description("The problem code the single answer route would give.")] string Code,
    [property: Description("The refusal as a sentence written by the server.")] string Detail);

[Description("The caller's latest Decide all run, as the worker last wrote it. Progress is kept for REGISTER_DECIDE_ALL_KEEP_S after it last moved.")]
public sealed record RegisterDecideAll(
    [property: Description("`idle`, `running` or `finished`.")] string Status,
    [property: Description("The legal entity, or null when idle.")] Guid? OrgUnitId,
    [property: Description("The regulation key it was narrowed to, or null.")] string? Instrument,
    [property: Description("`applies` or `not_applicable`, or null when idle.")] string? Applicability,
    [property: Description("How many it set out to decide.")] int Total,
    [property: Description("How many it has set.")] int Set,
    [property: Description("How many a person answered in between, left alone.")] int Skipped,
    [property: Description("How many it could not set.")] int Refused,
    [property: Description("The first 20 refusals.")] IReadOnlyList<RegisterDecideAllRefusal> Refusals,
    [property: Description("Why it ended early: `permission_revoked`, `membership_ended`, `company_gone`, `reason_expired` or `failed`; else null.")] string? Stopped,
    [property: Description("When it started, UTC, or null.")] DateTime? StartedAt,
    [property: Description("When the worker last wrote progress, UTC, or null.")] DateTime? UpdatedAt);

[Description("`POST /applicability/reason-draft`: what a reason is to be drafted for. The facts are read by the server, never sent.")]
public sealed record RegisterReasonDraftBody(
    [property: Description("The legal entity, one of the bank's active legal entities.")] Guid OrgUnitId,
    [property: Description("`applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("One regulation's stable key, at most 120 characters.")] string? Instrument = null,
    [property: Description("These obligations only, at least 1, each once, at most REGISTER_DECIDE_ALL_SELECTED_MAX.")] IReadOnlyList<Guid>? ObligationIds = null);

[Description("A reason a model drafted. AI output: labelled as a draft until the person sets the answer.")]
public sealed record RegisterReasonDraft(
    [property: Description("The drafted reason, at most 2000 characters.")] string Text,
    [property: Description("Always true: the text is a model's draft.")] bool AiGenerated,
    [property: Description("The AI log row; send it back as `reasonDraftId`.")] Guid GenerationId);

[Description("One person or team taking part in a register entry (COL-04).")]
public sealed record CollabParticipant(
    [property: Description("The participation's UUID.")] Guid Id,
    [property: Description("The person, or null when a team takes part.")] NamedRef? Person,
    [property: Description("The team, or null when a person takes part.")] VocabRef? Team,
    [property: Description("Who added them.")] NamedRef AddedBy,
    [property: Description("When, UTC.")] DateTime AddedAt);

[Description("`{items, total}` of a register entry's participants.")]
public sealed record CollabParticipantPage(
    [property: Description("Those taking part now, in the order added.")] IReadOnlyList<CollabParticipant> Items,
    [property: Description("How many take part now.")] int Total);

[Description("A comment on one record (COL-01).")]
public sealed record CollabComment(
    [property: Description("The comment's UUID.")] Guid Id,
    [property: Description("The kind of record, such as `obligation`.")] string SubjectType,
    [property: Description("The record's UUID.")] Guid SubjectId,
    [property: Description("Who wrote it.")] NamedRef Author,
    [property: Description("The text, or null once deleted.")] string? Body,
    [property: Description("The people mentioned when it was written.")] IReadOnlyList<NamedRef> Mentions,
    [property: Description("When it was written, UTC.")] DateTime CreatedAt,
    [property: Description("When it was last edited, or null.")] DateTime? EditedAt,
    [property: Description("When it was deleted, or null.")] DateTime? DeletedAt,
    [property: Description("Whether the caller may edit it now: the author, within COMMENT_EDIT_MINUTES.")] bool CanEdit,
    [property: Description("Whether the caller may delete it: the author while it stands.")] bool CanDelete);

[Description("`{items, total}` with `limit` and `offset`.")]
public sealed record CollabCommentPage(
    [property: Description("The comments on this page, oldest first.")] IReadOnlyList<CollabComment> Items,
    [property: Description("How many comments in total, deleted ones included.")] int Total);

[Description("One problem report of the bank on a library record.")]
public sealed record ProblemReportRow(
    [property: Description("The report's UUID.")] Guid Id,
    [property: Description("`obligation`, `instrument` or `provision`.")] string SubjectType,
    [property: Description("The record's UUID.")] Guid SubjectId,
    [property: Description("The record's title in the reader's language.")] string SubjectTitle,
    [property: Description("The record's public reference.")] string SubjectReference,
    [property: Description("The summary version on screen, or null.")] int? VersionNumber,
    [property: Description("The language the reporter read, or null.")] string? Language,
    [property: Description("What the reporter believes is wrong.")] string Description,
    [property: Description("`open`, `answered`, `fixed` or `rejected`.")] string Status,
    [property: Description("Who filed it.")] NamedRef Reporter,
    [property: Description("When it was filed, UTC.")] DateTime CreatedAt,
    [property: Description("Who closed it, or null.")] NamedRef? ClosedBy,
    [property: Description("When it was closed, or null.")] DateTime? ClosedAt,
    [property: Description("Why it was closed, or null.")] string? ResolutionNote);

[Description("One page of problem reports, newest first.")]
public sealed record ProblemReportPage(
    [property: Description("The reports on this page.")] IReadOnlyList<ProblemReportRow> Items,
    [property: Description("How many match in total.")] int Total);

[Description("What the obligation page's panels show when it opens, each part the first page its own route reads. A part the caller may not read is null.")]
public sealed record RegisterPanels(
    [property: Description("The legal entities the obligation spans.")] IReadOnlyList<RegisterSpannedEntity> SpannedEntities,
    [property: Description("The gaps, up to 100.")] RegisterGapPage Gaps,
    [property: Description("The newest 20 assessments.")] RegisterAssessmentPage Assessments,
    [property: Description("The first 20 linked internal items.")] RegisterInternalLinkPage InternalLinks,
    [property: Description("A standard's units for the first applying entity, else null.")] RegisterPanelUnits? Units,
    [property: Description("Up to 100 participants.")] CollabParticipantPage Participants,
    [property: Description("The newest 20 problem reports; null without `problems.report`.")] ProblemReportPage? ProblemReports,
    [property: Description("The related-changes panel; read it from `GET /obligations/{obligationId}/changes`. Null in this edition until the watch module serves it here.")] object? Changes,
    [property: Description("The oldest 20 comments; null without `library.read`.")] CollabCommentPage? Comments);

[Description("The bank's decision on the obligation for one of its legal entities.")]
public sealed record RegisterDecisionEntity(
    [property: Description("The legal entity.")] Guid OrgUnitId,
    [property: Description("The legal entity's name.")] string OrgUnitName,
    [property: Description("`applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, or null.")] string? ApplicabilityReason,
    [property: Description("How the bank complies here.")] VocabRef ComplianceStatus,
    [property: Description("The note on the status, or null.")] string? StatusNote,
    [property: Description("The owner, or null.")] NamedRef? Owner,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam,
    [property: Description("The process, or null.")] string? Process,
    [property: Description("The system, or null.")] string? System,
    [property: Description("The next review date, or null.")] DateOnly? NextReviewDate);

[Description("An item of the bank's own linked to the obligation now.")]
public sealed record RegisterDecisionItem(
    [property: Description("What it is, a row of the `link_kind` vocabulary.")] VocabRef Kind,
    [property: Description("Its name.")] string Label,
    [property: Description("Where it lives, or null.")] string? Url,
    [property: Description("Its GRC reference, or null.")] string? ExternalRef,
    [property: Description("The outside system, or null.")] string? ExternalSystem);

[Description("The bank's settled decisions on one obligation, as its own agent reads them (D-76).")]
public sealed record RegisterDecision(
    [property: Description("The library obligation.")] Guid ObligationId,
    [property: Description("Its stable key.")] string ObligationKey,
    [property: Description("`applies`, `not_applicable` or `under_assessment`.")] string Applicability,
    [property: Description("Why, or null.")] string? ApplicabilityReason,
    [property: Description("How the bank complies.")] VocabRef ComplianceStatus,
    [property: Description("The note on the status, or null.")] string? StatusNote,
    [property: Description("The first-line owner, or null.")] NamedRef? Owner,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam,
    [property: Description("The process, or null.")] string? Process,
    [property: Description("The system, or null.")] string? System,
    [property: Description("The next review date, or null.")] DateOnly? NextReviewDate,
    [property: Description("How the bank reads the rule, the version in force, or null.")] string? Interpretation,
    [property: Description("One row per legal entity decided on.")] IReadOnlyList<RegisterDecisionEntity> Entities,
    [property: Description("The items linked now, oldest link first.")] IReadOnlyList<RegisterDecisionItem> InternalItems);

[Description("One page of the bank's register decisions its agent may read.")]
public sealed record RegisterDecisionPage(
    [property: Description("The decisions on this page, by stable key.")] IReadOnlyList<RegisterDecision> Items,
    [property: Description("How many decisions the agent may read in total.")] int Total);

internal static class Wire
{
    public static Page<T> Empty<T>() => new([], 0);
}
