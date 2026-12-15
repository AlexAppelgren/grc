using System.Text.Json.Nodes;
using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform.Http;
using AgentDecision = ComplianceWatch.Modules.Watch.AgentDecision;
using System.ComponentModel;
using System.Text.Json;
using ComplianceWatch.Modules.Library;

namespace ComplianceWatch.Modules.Proposals;

// The request and response records of the Proposals operations, named as /openapi.json names
// them (PRO-01 to PRO-04, INV-07, AUD-02). Fixed kinds are spelled out; vocabulary keys are
// rows an admin manages and are returned as keys.

[Description("A platform agent named on a proposal, by its definition key and the version the platform runs now.")]
public sealed record ProposalAgentRef(
    [property: Description("The agent definition's own key, stable and never changed, for example `watch-sweeper`.")] string Key,
    [property: Description("The version of the definition the platform runs for this agent now, counting from 1; the decision's audit row keeps the version it ran then.")] int Version);

[Description("The library record a proposal points at, named by the library's own wording.")]
public sealed record ProposalTarget(
    [property: Description("The record's id.")] Guid Id,
    [property: Description("The record's title in the reader's language, or its original.")] string Title,
    [property: Description("Where the record sits in its instrument, as the source numbers it.")] string ReferenceLabel,
    [property: Description("The short name of the instrument it belongs to.")] string InstrumentShortName);

[Description("Where one changed field's value came from.")]
public sealed record ProposalSource(
    [property: Description("The field, as the queue names it, for example `summaries.sv`.")] string Field,
    [property: Description("The source in words: the proposal's source label for a link, else the provision's stable key.")] string Label,
    [property: Description("The https link, or empty when the source is a provision the library holds.")] string Url);

[Description("A provision a version adds to or drops from its obligation's citations.")]
public sealed record ProposalCitedProvision(
    [property: Description("The provision's stable key.")] string Key,
    [property: Description("The provision's reference as the law numbers it, or empty when the library no longer holds it.")] string ReferenceLabel);

[Description("The obligation version an approval wrote.")]
public sealed record ProposalAppliedVersion(
    [property: Description("The version's id.")] Guid Id,
    [property: Description("Its number, counting from 1.")] int VersionNumber,
    [property: Description("The legal date it binds from, or null when none was given."), Optional] DateOnly? EffectiveFrom);

[Description("One row of the review queue: a change somebody wants made to the shared library, and how far it has got. Until `status` is `approved` the library still says what it said before.")]
public record ProposalRow(
    [property: Description("The proposal's id."), Required] Guid Id,
    [property: Description("What it changes. A fixed kind: vocabulary_create, vocabulary_relabel, vocabulary_retire, vocabulary_restore, vocabulary_merge, term_create, term_update, new_obligation_version, new_instrument, new_obligation, new_provision, new_provision_version, new_recurring_duty, new_control, new_instrument_summary, new_translations or obligation_scope (a batch)."), Required] string Kind,
    [property: Description("Where it stands. The values are `open` (waiting), `approved` (applied, see appliedAt), `rejected` (refused with a reason) and `superseded`."), Required] string Status,
    [property: Description("The request in one line, at most 500 characters."), Required] string Title,
    [property: Description("What it changes when it changes one record: `obligation` or `provision`; empty when it creates one and for a batch."), Required] string TargetType,
    [property: Description("The record it changes, or null."), Optional] Guid? TargetId,
    [property: Description("The regulatory change that prompted it, or null when none was linked."), Optional] Guid? ChangeId,
    [property: Description("What was proposed, in the shape its kind names, kept as it arrived even when a reviewer corrected it."), Optional, PublishedAs(typeof(IReadOnlyDictionary<string, JsonElement>))] JsonElement Payload,
    [property: Description("Per changed field, an https link or a provision's stable key, each at most 2000 characters."), Optional] IReadOnlyDictionary<string, string> FieldSources,
    [property: Description("The source in words, at most 500 characters."), Required] string SourceLabel,
    [property: Description("The page the proposal was drawn from, or empty."), Required] string SourceUrl,
    [property: Description("What the injection screen found in the proposal's own text, and what the source gateway's screen found on a page the filing agent fetched and the proposal cites: empty, or `embedded_instructions`. A proposal with a flag is decided by a person: an agent's approval answers 409 `risk_flagged`."), Optional] IReadOnlyList<string> RiskFlags,
    [property: Description("The legal date the change comes into force, or null."), Optional] DateOnly? EffectiveFrom,
    [property: Description("Who made it. The values are `agent` and `user`."), Required] string Origin,
    [property: Description("The agent run that filed it, or null for a person's."), Optional] Guid? AgentRunId,
    [property: Description("The model that drafted it, at most 200 characters, or empty."), Required] string Model,
    [property: Description("The person who proposed it, or null for an agent's proposal."), Optional] NamedRef? ProposedBy,
    [property: Description("The agent that filed it, or null."), Optional] ProposalAgentRef? ProposedByAgent,
    [property: Description("Always false: every proposal is the organisation's own."), Required] bool FromOrganisation,
    [property: Description("The person who decided it, never the proposer; null while open or when an agent decided."), Optional] NamedRef? ReviewedBy,
    [property: Description("The independent agent that decided it, never the proposing agent; null otherwise."), Optional] ProposalAgentRef? ReviewedByAgent,
    [property: Description("The person who corrected the payload on the way to approving it, or null."), Optional] NamedRef? CorrectedBy,
    [property: Description("The agent that corrected it, or null; agents never correct today."), Optional] ProposalAgentRef? CorrectedByAgent,
    [property: Description("When it was decided, or null while open."), Optional] DateTime? ReviewedAt,
    [property: Description("The key of the rejection_reason row it was refused with, or empty."), Required] string RejectionCode,
    [property: Description("The reviewer's sentence to the proposer, or empty."), Required] string ReviewNote,
    [property: Description("When it reached the library, or null unless approved."), Optional] DateTime? AppliedAt,
    [property: Description("True for a batch, whose rows GET /proposal-batches/{batch_id} reads."), Required] bool IsBatch,
    [property: Description("How many records a batch changes; 0 for a single proposal."), Required] int RowCount,
    [property: Description("Scope terms an agent suggests. Always empty today."), Optional, PublishedAs(typeof(IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>))] IReadOnlyList<JsonElement> ScopeSuggestion,
    [property: Description("When it was filed."), Required] DateTime CreatedAt);

[Description("A queue row with the record it would change and whether the reader filed it.")]
public sealed record ProposalQueueRow : ProposalRow
{
    public ProposalQueueRow(ProposalRow row, ProposalTarget? target, bool isMine) : base(row) => (Target, IsMine) = (target, isMine);

    [Description("The record it changes, named by the library, or null."), Optional] public ProposalTarget? Target { get; init; }
    [Description("True when the reader filed it, which four eyes will not let them decide.")] public bool IsMine { get; init; }
}

[Description("One proposal as a reviewer decides it: the row, the wording it replaces against the wording it proposes, and the source behind every changed field.")]
public sealed record ProposalDetail : ProposalRow
{
    public ProposalDetail(ProposalQueueRow row) : base(row) => (Target, IsMine) = (row.Target, row.IsMine);

    [Description("The record it changes, or null.")] public ProposalTarget? Target { get; init; }
    [Description("True when the reader filed it."), Required] public bool IsMine { get; init; }
    [Description("One source per changed field.")] public IReadOnlyList<ProposalSource> Sources { get; init; } = [];
    [Description("The reason it was refused, by key and label, or null.")] public VocabRef? RejectionReason { get; init; }
    [Description("The language the diff compares, the version's original; empty for other kinds."), Required] public string Language { get; init; } = "";
    [Description("The wording the version replaces, or null.")] public LocalizedText? CurrentSummary { get; init; }
    [Description("The proposed wording in that language."), Required] public string ProposedText { get; init; } = "";
    [Description("Sentence by sentence, the current wording against the proposed one.")] public IReadOnlyList<DiffSegment> Diff { get; init; } = [];
    [Description("The obligation's scope terms before, as dimension:key.")] public IReadOnlyList<string> ScopeBefore { get; init; } = [];
    [Description("The scope terms after, or null when the version leaves the scope alone.")] public IReadOnlyList<string>? ScopeAfter { get; init; }
    [Description("The obligation's title before."), Required] public string TitleBefore { get; init; } = "";
    [Description("The title after, or null when the version leaves it alone.")] public string? TitleAfter { get; init; }
    [Description("The citation before."), Required] public string RefLabelBefore { get; init; } = "";
    [Description("The citation after, or null when left alone.")] public string? RefLabelAfter { get; init; }
    [Description("Provisions the version starts citing.")] public IReadOnlyList<ProposalCitedProvision> ProvisionsAdded { get; init; } = [];
    [Description("Provisions the version stops citing.")] public IReadOnlyList<ProposalCitedProvision> ProvisionsRemoved { get; init; } = [];
    [Description("The version the approval wrote, or null unless approved.")] public ProposalAppliedVersion? AppliedVersion { get; init; }
    [Description("The short name of the instrument a new record sits under, or empty."), Required] public string InstrumentShortName { get; init; } = "";
    [Description("A translation's original title, or null.")] public LocalizedText? OriginalTitle { get; init; }
    [Description("A translation's original summary, or null.")] public LocalizedText? OriginalSummary { get; init; }
}

[Description("A page of the review queue.")]
public sealed record ProposalPage(
    [property: Description("The rows, at most `limit` (1 to 100).")] IReadOnlyList<ProposalQueueRow> Items,
    [property: Description("How many rows match the filters.")] int Total);

[Description("One change somebody wants made to the shared library, with the source behind every value it would write. Fields the schema does not name answer 422.")]
public sealed record ProposalCreateBody(
    [property: Description("What is asked for, which decides the shape of payload; one of the fixed kinds ProposalRow.kind lists, except obligation_scope (a batch) and new_control (filed by the organisation's own agent).")] string Kind,
    [property: Description("The request in one line, 1 to 500 characters.")] string Title,
    [property: Description("What the library should hold, in the shape kind names, with camelCase field names."), PublishedAs(typeof(IReadOnlyDictionary<string, JsonElement>))] JsonObject Payload = null!,
    [property: Description("What it changes, at most 64 characters: `obligation` for new_obligation_version and new_recurring_duty, `provision` for new_provision_version; empty for a new record.")] string TargetType = "",
    [property: Description("The record changed, with targetType.")] Guid? TargetId = null,
    [property: Description("The regulatory change that prompted it.")] Guid? ChangeId = null,
    [property: Description("The open run of the calling agent this was found in. Required from a key bound to an agent; a person names none.")] Guid? AgentRunId = null,
    [property: Description("The model or pipeline that drafted it, at most 200 characters.")] string Model = "",
    [property: Description("Per field the payload sets, where its value came from: an https link or a provision's stable key, each at most PROPOSAL_SOURCE_MAX_CHARS (2000) characters.")] Dictionary<string, string> FieldSources = null!,
    [property: Description("The source in words, at most 500 characters.")] string SourceLabel = "",
    [property: Description("The authority's page, at most 2000 characters, an https link. Required for a new record.")] string SourceUrl = "",
    [property: Description("The legal date the change starts binding; for a version or a new obligation or provision it equals the payload's effectiveFrom.")] DateOnly? EffectiveFrom = null);


[Description("The reviewer's word that this change may enter the shared library, and the corrections they made first.")]
public sealed record ProposalApproveBody(
    [property: Description("The reviewer's sentence to the proposer, stored on the proposal and never in an audit value.")] string Note = "",
    [property: Description("A person's corrections, merged field by field over the payload; an agent sends none.")] Dictionary<string, JsonElement>? PayloadOverrides = null,
    [property: Description("The fresh source of every value the corrections change, keyed as the queue names the field.")] Dictionary<string, string>? FieldSources = null,
    [property: Description("An agent's model call behind the decision; a person sends none.")] AgentDecision? Decision = null,
    [property: Description("The open run of the deciding agent's own principal; a person sends none.")] Guid? AgentRunId = null);

[Description("A refusal: a live reason and a note the proposer reads.")]
public sealed record ProposalRejectBody(
    [property: Description("The key of a live row of the rejection_reason list.")] string RejectionCode = "",
    [property: Description("The sentence the proposer reads, never blank.")] string Note = "",
    [property: Description("An agent's model call behind the decision; a person sends none.")] AgentDecision? Decision = null,
    [property: Description("The open run of the deciding agent's own principal; a person sends none.")] Guid? AgentRunId = null);

[Description("A proposal as the list of the organisation's own requests shows it: what was asked and how far it got.")]
public sealed record TenantProposalRow(
    [property: Description("The proposal's id.")] Guid Id,
    [property: Description("Its fixed kind, as ProposalRow.kind lists.")] string Kind,
    [property: Description("Where it stands: open, approved, rejected or superseded.")] string Status,
    [property: Description("The request in one line.")] string Title,
    [property: Description("When it was filed.")] DateTime CreatedAt);

[Description("A page of the organisation's proposals.")]
public sealed record TenantProposalPage(
    [property: Description("The rows, oldest first, at most `limit` (1 to 100).")] IReadOnlyList<TenantProposalRow> Items,
    [property: Description("How many match.")] int Total);

[Description("A proposal of the organisation's own records, as its own queue shows it.")]
public sealed record PrivateProposalRow(
    [property: Description("The proposal's id.")] Guid Id,
    [property: Description("Its fixed kind: new_instrument, new_obligation or new_control.")] string Kind,
    [property: Description("Where it stands: open, approved, rejected or superseded.")] string Status,
    [property: Description("The request in one line.")] string Title,
    [property: Description("Who made it: agent or user.")] string Origin,
    [property: Description("True when the reader filed it, which four eyes will not let them decide.")] bool IsMine,
    [property: Description("What was proposed, in the shape its kind names."), Optional, PublishedAs(typeof(IReadOnlyDictionary<string, JsonElement>))] JsonElement Payload,
    [property: Description("Per changed field, the https link its value came from."), Optional] IReadOnlyDictionary<string, string> FieldSources,
    [property: Description("The page the record is read from.")] string SourceUrl,
    [property: Description("When it was filed.")] DateTime CreatedAt);

[Description("A page of the organisation's own proposals waiting for a decision.")]
public sealed record PrivateProposalPage(
    [property: Description("The rows, oldest first, at most `limit` (1 to 100).")] IReadOnlyList<PrivateProposalRow> Items,
    [property: Description("How many wait.")] int Total);

[Description("The approval of one of the organisation's own proposals.")]
public sealed record PrivateProposalApproveBody(
    [property: Description("The approver's sentence to the proposer, at most 2000 characters.")] string Note = "");

[Description("The refusal of one of the organisation's own proposals.")]
public sealed record PrivateProposalRejectBody(
    [property: Description("The key of a live row of the rejection_reason list.")] string RejectionCode = "",
    [property: Description("The sentence the proposer reads, 1 to 2000 characters.")] string Note = "");

[Description("Approve all: every waiting proposal under the queue's filters, approved by the worker one by one.")]
public sealed record ProposalApproveAllBody(
    [property: Description("Comma-separated fixed kinds to keep, at most 200 characters; null for every kind.")] string? Kind = null,
    [property: Description("Who filed them: agent or user; null for both.")] string? Origin = null);

[Description("One proposal Approve all could not approve, and why.")]
public sealed record ProposalApproveAllRefusal(
    [property: Description("The proposal's id.")] string Id,
    [property: Description("Its title.")] string Title,
    [property: Description("The refusal's problem code, for example four_eyes_violation.")] string Code,
    [property: Description("The refusal in words.")] string Detail);

[Description("The reviewer's latest Approve all run, as the worker last wrote it.")]
public sealed record ProposalApproveAll(
    [property: Description("Where the run stands. The values are `idle` (no run in the last PROPOSALS_APPROVE_ALL_KEEP_S seconds), `running` and `finished`.")] string Status,
    [property: Description("How many waiting proposals the run lists.")] int Total,
    [property: Description("How many it approved so far.")] int Approved,
    [property: Description("How many it could not approve so far.")] int Refused,
    [property: Description("The first 20 refusals with their reasons.")] IReadOnlyList<ProposalApproveAllRefusal> Refusals,
    [property: Description("When the run started, ISO 8601 UTC; null when idle.")] string? StartedAt,
    [property: Description("When the worker last wrote progress, ISO 8601 UTC; null when idle.")] string? UpdatedAt);

[Description("One obligation's scope change in a re-tag batch.")]
public sealed record ObligationScopeChange(
    [property: Description("The shared obligation in force whose scope changes.")] Guid ObligationId,
    [property: Description("Why: an https link or a provision's stable key, at most PROPOSAL_SOURCE_MAX_CHARS (2000) characters.")] string Source,
    [property: Description("Terms to add, as dimension:key, at most PROPOSAL_SCOPE_MAX_TERMS (20).")] List<string> Add = null!,
    [property: Description("Terms to take off, as dimension:key, at most PROPOSAL_SCOPE_MAX_TERMS (20).")] List<string> Remove = null!);

[Description("A re-tag: many obligations, each changing only its scope terms.")]
public sealed record ObligationScopePayload(
    [property: Description("One entry per obligation, 1 to PROPOSAL_BATCH_MAX_ROWS (100).")] List<ObligationScopeChange> Changes);

[Description("A batch: one request that changes many shared library records the same way.")]
public sealed record ProposalBatchInput(
    [property: Description("The batch kind. The one value is `obligation_scope`.")] string Kind,
    [property: Description("The request in one line, 1 to 500 characters.")] string Title,
    [property: Description("The changes.")] ObligationScopePayload Payload,
    [property: Description("The open run of the calling agent; a person names none.")] Guid? AgentRunId = null,
    [property: Description("The model or pipeline that drafted it, at most 200 characters.")] string Model = "",
    [property: Description("The source in words, at most 500 characters.")] string SourceLabel = "",
    [property: Description("The authority's page, an https link, at most 2000 characters.")] string SourceUrl = "");

[Description("The fields of a record a batch row changes.")]
public sealed record ProposalBatchRowPayload(
    [property: Description("The obligation's scope terms, as dimension:key, sorted."), Optional] IReadOnlyList<string> Terms);

[Description("One record a batch would change, with its preview and the decision made on it.")]
public sealed record ProposalBatchRow(
    [property: Description("The row's id.")] Guid Id,
    [property: Description("What the row changes. The one value is `obligation`.")] string SubjectType,
    [property: Description("The record the row changes.")] Guid SubjectId,
    [property: Description("The record by its own title and reference, or null."), Optional] ProposalTarget? Target,
    [property: Description("The fields as the library held them when the batch was filed.")] ProposalBatchRowPayload Before,
    [property: Description("The fields as approving the row would leave them.")] ProposalBatchRowPayload After,
    [property: Description("The source the proposer gave for this record.")] string Source,
    [property: Description("True when the record changed since the batch was filed: the row can only be rejected.")] bool Stale,
    [property: Description("Where the row stands. The values are `pending`, `approved` and `rejected`.")] string Decision,
    [property: Description("The rejection_reason key it was refused with, or empty.")] string RejectionCode,
    [property: Description("Who decided it, or null while pending."), Optional] NamedRef? DecidedBy,
    [property: Description("When it was decided, or null."), Optional] DateTime? DecidedAt);

[Description("A batch as a reviewer decides it: the queue's row and every row beneath it.")]
public sealed record ProposalBatch : ProposalRow
{
    public ProposalBatch(ProposalRow row, IReadOnlyList<ProposalBatchRow> rows) : base(row) => Rows = rows;

    [Description("Every row of the batch."), Optional] public IReadOnlyList<ProposalBatchRow> Rows { get; init; }
}

[Description("One row's decision.")]
public sealed record ProposalBatchRowDecision(
    [property: Description("The row.")] Guid RowId,
    [property: Description("The values are `approved` and `rejected`.")] string Decision,
    [property: Description("A live rejection_reason key for a rejection; empty for an approval.")] string RejectionCode = "");

[Description("A decision on a batch: the rows named, and what happens to every row still pending.")]
public sealed record ProposalBatchDecision(
    [property: Description("Decisions on named rows.")] List<ProposalBatchRowDecision> Rows = null!,
    [property: Description("What every other pending row gets: `approved`, `rejected`, or null to leave them pending.")] string? Rest = null,
    [property: Description("The reason for a rejected rest.")] string RestRejectionCode = "",
    [property: Description("The reviewer's sentence, at most 2000 characters.")] string Note = "");

[Description("A regulation a new_instrument update added.")]
public sealed record LibraryUpdateInstrument(
    [property: Description("The instrument's id.")] Guid Id,
    [property: Description("Its short name.")] string ShortName,
    [property: Description("Its official reference.")] string OfficialRef);

[Description("One change that reached the shared library since the reader last looked.")]
public sealed record LibraryUpdateRow(
    [property: Description("The approved change behind it.")] Guid Id,
    [property: Description("Its fixed kind, as ProposalRow.kind lists.")] string Kind,
    [property: Description("When it was applied.")] DateTime AppliedAt,
    [property: Description("The legal date the new wording binds from, or null."), Optional] PartialDate? EffectiveFrom,
    [property: Description("The version it created, or null."), Optional] int? VersionNumber,
    [property: Description("The duty that changed or arrived, or null."), Optional] ProposalTarget? Target,
    [property: Description("The regulation a new_instrument added, or null."), Optional] LibraryUpdateInstrument? Instrument,
    [property: Description("Which shared list or dimension changed, or null."), Optional] string? VocabularyList,
    [property: Description("The row of that list, labelled as it is today, or null."), Optional] VocabRef? Vocabulary,
    [property: Description("True when the duty is inside the footprint.")] bool InFootprint,
    [property: Description("Why the footprint would hide it, one entry per facet."), Optional] IReadOnlyList<OutsideReason> OutsideReason,
    [property: Description("Who confirmed it. The values are `agent` (machine-confirmed) and `user`.")] string VerifiedOrigin,
    [property: Description("The confirming agent, or null when a person approved.")] AgentRef? ConfirmedByAgent,
    [property: Description("The proposing agent, or null.")] AgentRef? ProposedByAgent);

[Description("The changes applied on one day in the organisation's time zone.")]
public sealed record LibraryUpdateDay(
    [property: Description("The day.")] DateOnly Date,
    [property: Description("Its changes, newest first.")] IReadOnlyList<LibraryUpdateRow> Items);

[Description("What changed in the shared library since the reader last marked it seen.")]
public sealed record LibraryUpdatesPage(
    [property: Description("Where the list starts: the reader's bookmark, or LIBRARY_UPDATES_DEFAULT_DAYS back.")] DateTime Since,
    [property: Description("The page's changes, grouped by day, newest first.")] IReadOnlyList<LibraryUpdateDay> Days,
    [property: Description("How many changes match.")] int Total);
