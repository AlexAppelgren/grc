using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform.Http;
using System.ComponentModel;
using System.Text.Json.Serialization;
using ComplianceWatch.Modules.Cases;

namespace ComplianceWatch.Modules.Watch;

// The request and response records of the watch and home routes, named as the Django schema
// components in /openapi.json so the generated TypeScript keeps its names. Inputs refuse an
// unknown field (additionalProperties false). Values are keys and kinds, never phrases.

[Description("One curated fact of a change (its type, a flag or a scope term) with who suggested and who confirmed it.")]
public sealed record WatchFact(
    [property: Description("The fact itself.")] VocabRef Ref,
    [property: Description("The suggester's confidence from 0 to 1, or null.")] double? Confidence,
    [property: Description("True while nobody has confirmed it; a suggestion is never a settled fact.")] bool Suggested,
    [property: Description("Who confirmed it: agent (machine-confirmed, never read as a person's) or user; null while unconfirmed."), Optional, AllowedValues("agent", "user")] string? ConfirmedOrigin,
    [property: Description("The agent that suggested it, or null for a person or nobody."), Optional] AgentRef? SuggestedByAgent,
    [property: Description("The agent that confirmed it, or null."), Optional] AgentRef? ConfirmedByAgent);

[Description("A library obligation a change affects, with the library's confirmation of the link.")]
public sealed record WatchObligationLink(
    [property: Description("The obligation's id.")] Guid ObligationId,
    [property: Description("The obligation's title in the reader's language, or its stable key.")] string Title,
    [property: Description("The instrument's short name, one to three words.")] string InstrumentShortName,
    [property: Description("The obligation's reference inside its instrument.")] string RefLabel,
    [property: Description("Who filed the link: agent or user."), AllowedValues("agent", "user")] string Origin,
    [property: Description("The suggester's confidence from 0 to 1, or null.")] double? Confidence,
    [property: Description("True once an independent agent or a person confirmed the link for the library.")] bool Confirmed,
    [property: Description("agent or user once confirmed, else null."), Optional, AllowedValues("agent", "user")] string? ConfirmedOrigin,
    [property: Description("The agent that suggested it, or null."), Optional] AgentRef? SuggestedByAgent,
    [property: Description("The agent that confirmed it, or null."), Optional] AgentRef? ConfirmedByAgent);

// ---------------------------------------------------------------- sources

[Description("A registered place the agents check.")]
public sealed record WatchSourceOut(
    [property: Description("The source's id.")] Guid Id,
    [property: Description("Its unique name, which a run reports against.")] string Name,
    [property: Description("Its address, or null.")] string? Url,
    [property: Description("Its kind, a source_kind vocabulary row.")] VocabRef Kind,
    [property: Description("The authority it belongs to, or null.")] Guid? AuthorityId,
    [property: Description("How often a sweep reads it: daily, weekly or monthly."), AllowedValues("daily", "weekly", "monthly")] string CheckFrequency,
    [property: Description("False when automated checks are off, as a standards publisher's are.")] bool Active);

[Description("A source with the last line of its coverage log and whether it has gone stale.")]
public sealed record WatchSourceCoverage(
    [property: Description("The source.")] WatchSourceOut Source,
    [property: Description("When the latest sweep ran, or null.")] DateTime? LastCheckedAt,
    [property: Description("ok, failed, or never when no sweep has run."), AllowedValues("ok", "failed", "never")] string LastStatus,
    [property: Description("What the latest sweep's failure said, or null.")] string? LastError,
    [property: Description("True when the latest SOURCE_STALE_AFTER_CHECKS sweeps failed, or the last good one is older than the cadence plus SOURCE_STALE_GRACE_HOURS.")] bool Overdue);

[Description("A source to register.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchSourceInput(
    [property: Description("A unique name, 1 to 200 characters.")] string Name,
    [property: Description("A source_kind key, at most 80 characters.")] string Kind,
    [property: Description("Its address, http or https, at most 2000 characters, or null.")] string? Url = null,
    [property: Description("The authority it belongs to, from GET /authorities, or null.")] Guid? AuthorityId = null,
    [property: Description("daily (the default), weekly or monthly."), AllowedValues("daily", "weekly", "monthly")] string CheckFrequency = "daily");

[Description("A change to a registered source. Unsent and null fields stay as they are; name and kind never move.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchSourcePatch(
    [property: Description("A new address, http or https, at most 2000 characters.")] string? Url = null,
    [property: Description("daily, weekly or monthly."), AllowedValues("daily", "weekly", "monthly")] string? CheckFrequency = null,
    [property: Description("Switch automated checks on or off.")] bool? Active = null);

[Description("One line of the coverage log: a run checked a source, or re-checked one library record, and how it went.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchSourceCheckInput(
    [property: Description("The registered source's name, 1 to 300 characters, as GET /sources gives it.")] string SourceName,
    [property: Description("ok or failed."), AllowedValues("ok", "failed")] string Status,
    [property: Description("When the check ran; now when omitted.")] DateTime? CheckedAt = null,
    [property: Description("What went wrong; required when failed, refused when ok.")] string? Error = null,
    [property: Description("How many items the check found, 0 or more; a failed check stores 0.")] int? ItemsFound = null,
    [property: Description("sweep (the default) or recheck."), AllowedValues("sweep", "recheck")] string Kind = "sweep",
    [property: Description("For a recheck: instrument, provision or obligation. A sweep sends none."), AllowedValues("instrument", "provision", "obligation")] string? SubjectType = null,
    [property: Description("For a recheck: the record's id. A sweep sends none.")] Guid? SubjectId = null);

// ---------------------------------------------------------------- writing a change

[Description("A page a change was found on.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchChangeDocumentInput(
    [property: Description("The page's address, http or https, 1 to 2000 characters. Unique on its change.")] string Url,
    [property: Description("The page's headline, at most 500 characters.")] string? Title = null,
    [property: Description("Who published it, at most 200 characters.")] string? Publisher = null,
    [property: Description("When the run fetched it.")] DateTime? FetchedAt = null,
    [property: Description("A hash of the fetched body, at most 128 characters.")] string? ContentHash = null,
    [property: Description("True for the one page the change is chiefly about.")] bool IsPrimary = false,
    [property: Description("True for a further sighting of the same text.")] bool IsDuplicate = false,
    [property: Description("Risk flags the run's own screen found in the body, at most 50 keys of 40 characters. The app adds what the source gateway's screen found when the filing agent fetched this address, so leaving a flag out here does not remove it.")] IReadOnlyList<string> RiskFlags = null!);

[Description("One milestone of a change's path. The date is a plain date with its precision.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchChangeEventInput(
    [property: Description("What happens, 1 to 200 characters; the entry's key on its change.")] string Label,
    [property: Description("The date, or null when the source states none.")] DateOnly? EventDate = null,
    [property: Description("day (the default), month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? DatePrecision = null,
    [property: Description("True once it has happened.")] bool Occurred = false,
    [property: Description("Its place on the timeline, 0 or more.")] int SortOrder = 0,
    [property: Description("Where the source states it, http or https, at most 2000 characters.")] string? SourceUrl = null);

[Description("A library obligation a change affects.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchObligationLinkInput(
    [property: Description("An active obligation of the library.")] Guid ObligationId,
    [property: Description("The suggester's confidence from 0 to 1.")] double? Confidence = null);

[Description("The drafted \"So what?\" a run wrote with a model, logged as AI output until a person confirms it on a case.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchSoWhatInput(
    [property: Description("The draft, 1 to 4000 characters.")] string Text,
    [property: Description("The model, 1 to 120 characters.")] string Model,
    [property: Description("The model version, 1 to 120 characters.")] string ModelVersion,
    [property: Description("The pages it rests on, at most 20.")] IReadOnlyList<AiCitation> Citations,
    [property: Description("The prompt template's name, at most 200 characters.")] string? PromptTemplate = null,
    [property: Description("A hash of the prompt, at most 128 characters.")] string? PromptHash = null);

[Description("A reform a run sighted, or a library editor files by hand.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchChangeInput(
    [property: Description("The reform's permanent name, 1 to 120 characters of letters, digits, - and _. A known key merges instead of creating.")] string StableKey,
    [property: Description("The title, 1 to 300 characters.")] string Title,
    [property: Description("A change_type key, at most 80 characters.")] string ChangeType,
    [property: Description("The authority as published, 1 to 200 characters.")] string AuthorityLabel,
    [property: Description("What it is about, 1 to 4000 characters.")] string Summary,
    [property: Description("The source's name, 1 to 300 characters.")] string SourceLabel,
    [property: Description("The source's address, http or https, 1 to 2000 characters.")] string SourceUrl,
    [property: Description("The open run this is filed under. Required for an agent.")] Guid? AgentRunId = null,
    [property: Description("An authority key from GET /authorities, or null.")] string? AuthorityCode = null,
    [property: Description("The type's confidence from 0 to 1.")] double? ChangeTypeConfidence = null,
    [property: Description("The pages it was found on, at most 50, at most one primary.")] IReadOnlyList<WatchChangeDocumentInput> Documents = null!,
    [property: Description("The timeline, at most 50 entries.")] IReadOnlyList<WatchChangeEventInput> Events = null!,
    [property: Description("flag keys, at most 50.")] IReadOnlyList<string> Flags = null!,
    [property: Description("The key date, or null.")] DateOnly? KeyDate = null,
    [property: Description("What the key date is, at most 200 characters.")] string? KeyDateLabel = null,
    [property: Description("day (the default), month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? KeyDatePrecision = null,
    [property: Description("The model the run classified with, at most 200 characters.")] string? Model = null,
    [property: Description("The obligations it affects, at most 200.")] IReadOnlyList<WatchObligationLinkInput> ObligationLinks = null!,
    [property: Description("When it was published, or null.")] DateOnly? PublishedOn = null,
    [property: Description("day (the default), month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? PublishedPrecision = null,
    [property: Description("An RFC 5545 recurrence rule for a recurring duty, at most 500 characters.")] string? RecurrenceRule = null,
    [property: Description("A drafted \"So what?\", or null.")] WatchSoWhatInput? SoWhat = null,
    [property: Description("An urgency key, or null.")] string? SuggestedUrgency = null,
    [property: Description("Taxonomy term ids, at most 100. A new change carries at least one regime term.")] IReadOnlyList<Guid> TermIds = null!);

[Description("A correction of a change's library facts. Unsent and null fields stay; flags and termIds replace their whole set.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchChangePatch(
    [property: Description("A new title, 1 to 300 characters.")] string? Title = null,
    [property: Description("A new summary, 1 to 4000 characters.")] string? Summary = null,
    [property: Description("A change_type key.")] string? ChangeType = null,
    [property: Description("The whole set of flag keys, at most 50.")] IReadOnlyList<string>? Flags = null,
    [property: Description("The whole set of taxonomy term ids, at most 100, with at least one regime.")] IReadOnlyList<Guid>? TermIds = null,
    [property: Description("A new key date.")] DateOnly? KeyDate = null,
    [property: Description("What the key date is, at most 200 characters.")] string? KeyDateLabel = null,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? KeyDatePrecision = null,
    [property: Description("active, superseded or withdrawn. A library editor's only."), AllowedValues("active", "superseded", "withdrawn")] string? Status = null,
    [property: Description("The change that replaced this one. A library editor's only.")] Guid? SupersededBy = null,
    [property: Description("A drafted \"So what?\".")] WatchSoWhatInput? SoWhat = null);

[Description("The model call behind an agent's confirmation, logged as agent_review.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AgentDecision(
    [property: Description("What the model concluded, 1 to 20000 characters.")] string Output,
    [property: Description("The model, 1 to 120 characters.")] string Model,
    [property: Description("The model version, 1 to 120 characters.")] string ModelVersion,
    [property: Description("The pages it rests on, at most 20.")] IReadOnlyList<AiCitation> Citations,
    [property: Description("The prompt template's name, at most 200 characters.")] string? PromptTemplate = null,
    [property: Description("A hash of the prompt, at most 128 characters.")] string? PromptHash = null);

[Description("The curated facts of a change to confirm for the shared library.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchCurationConfirmInput(
    [property: Description("The change's current type key, to confirm it.")] string? ChangeType = null,
    [property: Description("Flag keys the change carries, at most 50.")] IReadOnlyList<string> Flags = null!,
    [property: Description("Term ids the change carries, at most 100.")] IReadOnlyList<Guid> TermIds = null!,
    [property: Description("Obligation ids the change is linked to, at most 200.")] IReadOnlyList<Guid> ObligationIds = null!,
    [property: Description("An agent's open run; a person sends none.")] Guid? AgentRunId = null,
    [property: Description("An agent's model call; a person sends none.")] AgentDecision? Decision = null);

// ---------------------------------------------------------------- reading a change

[Description("A page a change was found on. The fetched text itself is never returned.")]
public sealed record WatchChangeDocument(
    [property: Description("The page's id.")] Guid Id,
    [property: Description("Its address.")] string Url,
    [property: Description("Its headline, or null.")] string? Title,
    [property: Description("Its publisher, or null.")] string? Publisher,
    [property: Description("When it was fetched, or null.")] DateTime? FetchedAt,
    [property: Description("True for the page the change is chiefly about.")] bool IsPrimary,
    [property: Description("True for a further sighting.")] bool IsDuplicate,
    [property: Description("What the content screen found, for example embedded_instructions: in the change's text, in what the run reported, and on the page as the source gateway fetched it for the filing agent. A flag marks the page, not the reform.")] IReadOnlyList<string> RiskFlags);

[Description("One milestone of a change's timeline.")]
public sealed record WatchChangeEvent(
    [property: Description("The entry's id.")] Guid Id,
    [property: Description("What happens.")] string Label,
    [property: Description("The date, or null.")] DateOnly? EventDate,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? DatePrecision,
    [property: Description("True once it has happened.")] bool Occurred,
    [property: Description("Its place on the timeline.")] int SortOrder,
    [property: Description("Where the source states it, or null.")] string? SourceUrl);

[Description("A change's library half as every reader reads it.")]
public sealed record WatchChange(
    [property: Description("The change's id.")] Guid Id,
    [property: Description("Its permanent name.")] string StableKey,
    [property: Description("Its title.")] string Title,
    [property: Description("Its type.")] VocabRef ChangeType,
    [property: Description("The authority as published.")] string AuthorityLabel,
    [property: Description("The library authority, or null.")] Guid? AuthorityId,
    [property: Description("When it was published, or null.")] DateOnly? PublishedOn,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? PublishedPrecision,
    [property: Description("What it is about.")] string Summary,
    [property: Description("The AI-drafted \"So what?\", labelled as AI output until a person confirms it on a case, or null.")] string? SoWhatDraft,
    [property: Description("The suggested urgency, or null.")] VocabRef? SuggestedUrgency,
    [property: Description("The key date, or null.")] DateOnly? KeyDate,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? KeyDatePrecision,
    [property: Description("What the key date is, or null.")] string? KeyDateLabel,
    [property: Description("A recurrence rule, or null.")] string? RecurrenceRule,
    [property: Description("Its flags.")] IReadOnlyList<VocabRef> Flags,
    [property: Description("The source's name.")] string SourceLabel,
    [property: Description("The source's address.")] string SourceUrl,
    [property: Description("active, superseded or withdrawn."), AllowedValues("active", "superseded", "withdrawn")] string Status,
    [property: Description("Its scope terms.")] IReadOnlyList<VocabRef> Terms,
    [property: Description("Its timeline.")] IReadOnlyList<WatchChangeEvent> Events,
    [property: Description("The pages it was found on.")] IReadOnlyList<WatchChangeDocument> Documents,
    [property: Description("How many pages are further sightings.")] int DuplicateCount,
    [property: Description("The obligations it affects.")] IReadOnlyList<WatchObligationLink> Obligations,
    [property: Description("agent or user."), AllowedValues("agent", "user")] string Origin,
    [property: Description("The model the run classified with, or null.")] string? Model,
    [property: Description("The run that registered it, or null.")] Guid? AgentRunId,
    [property: Description("When it was first seen.")] DateTime FirstSeenAt);

[Description("The organisation's decision about one suggested obligation link on its case.")]
public sealed record WatchCaseObligationDecision(
    [property: Description("The obligation.")] Guid ObligationId,
    [property: Description("accepted or removed."), AllowedValues("accepted", "removed")] string Decision,
    [property: Description("When it was decided.")] DateTime DecidedAt,
    [property: Description("Who decided, or null.")] string? DecidedByName);

[Description("The organisation's own case beside a change.")]
public sealed record WatchChangeCase(
    [property: Description("The case's id.")] Guid Id,
    [property: Description("new, assigned, assessing, implementing, signoff, closed or dismissed."), AllowedValues("new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed")] string Category,
    [property: Description("The case's urgency, or null.")] VocabRef? Urgency,
    [property: Description("True once a person confirmed the urgency.")] bool UrgencyConfirmed,
    [property: Description("The owner, or null.")] Guid? OwnerId,
    [property: Description("True when the change matched the footprint when the case opened.")] bool FootprintMatch,
    [property: Description("The case's \"So what?\", or null.")] string? SoWhatText,
    [property: Description("False while the \"So what?\" is still an AI draft.")] bool SoWhatConfirmed,
    [property: Description("When a person confirmed it, or null.")] DateTime? SoWhatConfirmedAt,
    [property: Description("Who confirmed it, or null.")] string? SoWhatConfirmedByName,
    [property: Description("Decisions on the suggested links.")] IReadOnlyList<WatchCaseObligationDecision> ObligationDecisions,
    [property: Description("The case's sub-status, or null.")] VocabRef? SubStatus);

[Description("One row of the watch feed: the change's library half and the organisation's case.")]
public sealed record WatchChangeRow(
    [property: Description("The change's id.")] Guid Id,
    [property: Description("Its permanent name.")] string StableKey,
    [property: Description("Its title.")] string Title,
    [property: Description("Its type with provenance.")] WatchFact ChangeType,
    [property: Description("The authority as published.")] string AuthorityLabel,
    [property: Description("The library authority, or null.")] Guid? AuthorityId,
    [property: Description("When it was published, or null.")] DateOnly? PublishedOn,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? PublishedPrecision,
    [property: Description("The key date, or null.")] DateOnly? KeyDate,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? KeyDatePrecision,
    [property: Description("What the key date is, or null.")] string? KeyDateLabel,
    [property: Description("active, superseded or withdrawn."), AllowedValues("active", "superseded", "withdrawn")] string Status,
    [property: Description("Its flags with provenance.")] IReadOnlyList<WatchFact> Flags,
    [property: Description("Its scope terms with provenance.")] IReadOnlyList<WatchFact> Terms,
    [property: Description("The suggested urgency, or null.")] VocabRef? SuggestedUrgency,
    [property: Description("True when it deserves attention under the footprint. Never that it applies or that anyone complies.")] bool InFootprint,
    [property: Description("The watched market that adds it, or null.")] VocabRef? Market,
    [property: Description("When it was first seen.")] DateTime FirstSeenAt,
    [property: Description("The organisation's case, or null.")] WatchChangeCase? Case);

[Description("One page of the watch feed.")]
public sealed record WatchChangePage(
    [property: Description("The rows.")] IReadOnlyList<WatchChangeRow> Items,
    [property: Description("How many rows match.")] int Total);

[Description("The case on a change page with its workflow: the people, reasons, assessment and the moves the state machine allows the reader.")]
public sealed record WatchCaseWorkflow(
    [property: Description("The case's id.")] Guid Id,
    [property: Description("new, assigned, assessing, implementing, signoff, closed or dismissed."), AllowedValues("new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed")] string Category,
    [property: Description("The urgency, or null.")] VocabRef? Urgency,
    [property: Description("True once a person confirmed the urgency.")] bool UrgencyConfirmed,
    [property: Description("The owner's id, or null.")] Guid? OwnerId,
    [property: Description("True when the change matched the footprint.")] bool FootprintMatch,
    [property: Description("The \"So what?\", or null.")] string? SoWhatText,
    [property: Description("False while it is still an AI draft.")] bool SoWhatConfirmed,
    [property: Description("When a person confirmed it, or null.")] DateTime? SoWhatConfirmedAt,
    [property: Description("Who confirmed it, or null.")] string? SoWhatConfirmedByName,
    [property: Description("Decisions on the suggested links.")] IReadOnlyList<WatchCaseObligationDecision> ObligationDecisions,
    [property: Description("The sub-status, or null.")] VocabRef? SubStatus,
    [property: Description("The owner, or null.")] NamedRef? Owner,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam,
    [property: Description("Who triaged it, or null.")] NamedRef? TriagedBy,
    [property: Description("When, or null.")] DateTime? TriagedAt,
    [property: Description("The dismissal reason, or null.")] VocabRef? DismissedReason,
    [property: Description("Who dismissed it, or null.")] NamedRef? DismissedBy,
    [property: Description("When, or null.")] DateTime? DismissedAt,
    [property: Description("Who asked for sign-off, or null.")] NamedRef? SignoffRequestedBy,
    [property: Description("When, or null.")] DateTime? SignoffRequestedAt,
    [property: Description("Who signed off, or null.")] NamedRef? SignedOffBy,
    [property: Description("The close reason, or null.")] VocabRef? CloseReason,
    [property: Description("The closing note, or null.")] string? ClosedNote,
    [property: Description("When it was closed, or null.")] DateTime? ClosedAt,
    [property: Description("The assessment, or null before it starts.")] CasesAssessment? Assessment,
    [property: Description("Live actions not yet done.")] int OpenActionCount,
    [property: Description("True when the state machine allows the move to signoff now.")] bool CanRequestSignoff,
    [property: Description("The categories the reader may move the case to now."), AllowedValues("new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed")] IReadOnlyList<string> AllowedTransitions,
    [property: Description("The case's version, for If-Match.")] int Version);

[Description("One change with its library facts, timeline, pages, links and the organisation's case and workflow.")]
public sealed record WatchChangeDetail(
    [property: Description("The change's id.")] Guid Id,
    [property: Description("Its permanent name.")] string StableKey,
    [property: Description("Its title.")] string Title,
    [property: Description("Its type.")] VocabRef ChangeType,
    [property: Description("Its type with provenance."), Optional] WatchFact? ChangeTypeFact,
    [property: Description("The authority as published.")] string AuthorityLabel,
    [property: Description("The library authority, or null.")] Guid? AuthorityId,
    [property: Description("When it was published, or null.")] DateOnly? PublishedOn,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? PublishedPrecision,
    [property: Description("What it is about.")] string Summary,
    [property: Description("The AI-drafted \"So what?\", or null.")] string? SoWhatDraft,
    [property: Description("The suggested urgency, or null.")] VocabRef? SuggestedUrgency,
    [property: Description("The key date, or null.")] DateOnly? KeyDate,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? KeyDatePrecision,
    [property: Description("What the key date is, or null.")] string? KeyDateLabel,
    [property: Description("A recurrence rule, or null.")] string? RecurrenceRule,
    [property: Description("Its flags with provenance.")] IReadOnlyList<WatchFact> Flags,
    [property: Description("The source's name.")] string SourceLabel,
    [property: Description("The source's address.")] string SourceUrl,
    [property: Description("active, superseded or withdrawn."), AllowedValues("active", "superseded", "withdrawn")] string Status,
    [property: Description("Its scope terms with provenance.")] IReadOnlyList<WatchFact> Terms,
    [property: Description("Its timeline.")] IReadOnlyList<WatchChangeEvent> Events,
    [property: Description("Its pages.")] IReadOnlyList<WatchChangeDocument> Documents,
    [property: Description("How many pages are further sightings.")] int DuplicateCount,
    [property: Description("The obligations it affects.")] IReadOnlyList<WatchObligationLink> Obligations,
    [property: Description("agent or user."), AllowedValues("agent", "user")] string Origin,
    [property: Description("The model, or null.")] string? Model,
    [property: Description("The run that registered it, or null.")] Guid? AgentRunId,
    [property: Description("When it was first seen.")] DateTime FirstSeenAt,
    [property: Description("True when it deserves attention under the footprint.")] bool InFootprint,
    [property: Description("The case and its workflow, or null.")] WatchCaseWorkflow? Case);

[Description("A change as the library team's queue shows it, with how many of its facts nobody has confirmed.")]
public sealed record WatchConsoleChangeRow(
    [property: Description("The change's id.")] Guid Id,
    [property: Description("Its permanent name.")] string StableKey,
    [property: Description("Its title.")] string Title,
    [property: Description("Its type with provenance.")] WatchFact ChangeType,
    [property: Description("The authority as published.")] string AuthorityLabel,
    [property: Description("The library authority, or null.")] Guid? AuthorityId,
    [property: Description("When it was published, or null.")] DateOnly? PublishedOn,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? PublishedPrecision,
    [property: Description("active, superseded or withdrawn."), AllowedValues("active", "superseded", "withdrawn")] string Status,
    [property: Description("Its flags with provenance.")] IReadOnlyList<WatchFact> Flags,
    [property: Description("Its scope terms with provenance.")] IReadOnlyList<WatchFact> Terms,
    [property: Description("Its obligation links.")] IReadOnlyList<WatchObligationLink> Obligations,
    [property: Description("How many facts nobody has confirmed.")] int UnconfirmedCount,
    [property: Description("When it was first seen.")] DateTime FirstSeenAt,
    [property: Description("True when a page carries a content screen flag, so no agent may confirm it.")] bool RiskFlagged);

[Description("One page of the library team's change queue.")]
public sealed record WatchConsoleChangePage(
    [property: Description("The rows.")] IReadOnlyList<WatchConsoleChangeRow> Items,
    [property: Description("How many rows match.")] int Total);

[Description("The changes linked to one obligation and how many still have open work.")]
public sealed record WatchObligationChangePage(
    [property: Description("The rows, confirmed links first.")] IReadOnlyList<WatchChangeRow> Items,
    [property: Description("How many rows match.")] int Total,
    [property: Description("Open cases among every linked change: open work, never non-compliance.")] int OpenCount);

// ---------------------------------------------------------------- home: briefing, roadmap, upcoming, calendar

[Description("Who an item belongs to: a person or a team.")]
public sealed record HomeWorkWho(
    [property: Description("The person, or null.")] NamedRef? Person,
    [property: Description("The team, or null.")] VocabRef? Team);

[Description("What an internal roadmap item is about.")]
public sealed record HomeRoadmapSubject(
    [property: Description("The legal entity, or null.")] NamedRef? Entity,
    [property: Description("The obligation, or null.")] Guid? ObligationId,
    [property: Description("The licence, or null.")] Guid? LicenceId,
    [property: Description("The gap, or null.")] Guid? GapId);

[Description("One dated item on the roadmap.")]
public sealed record HomeRoadmapItem(
    [property: Description("type:recordId, at most 300 characters.")] string Id,
    [property: Description("regulatory or internal."), AllowedValues("regulatory", "internal")] string Kind,
    [property: Description("change_date, internal_deadline, action_due, review_due, gap_target, certificate_expiry, certificate_audit or duty_due."), AllowedValues("change_date", "internal_deadline", "action_due", "review_due", "gap_target", "certificate_expiry", "certificate_audit", "duty_due")] string ItemType,
    [property: Description("The date.")] DateOnly Date,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string DatePrecision,
    [property: Description("Its quarter, YYYY-Qn.")] string Quarter,
    [property: Description("The title, at most 500 characters.")] string Title,
    [property: Description("What the date is, or null.")] string? Label,
    [property: Description("The source's name, or null.")] string? SourceLabel,
    [property: Description("The change, or null.")] Guid? ChangeId,
    [property: Description("The case's category, or null."), AllowedValues("new", "assigned", "assessing", "implementing", "signoff", "closed", "dismissed")] string? Status,
    [property: Description("The urgency, or null.")] VocabRef? Urgency,
    [property: Description("Who it belongs to, or null.")] HomeWorkWho? Owner,
    [property: Description("What it is about, or null.")] HomeRoadmapSubject? Subject,
    [property: Description("The confirmed obligation links of a change.")] IReadOnlyList<WatchObligationLink> Obligations);

[Description("The dated items ahead and the quarters they fall in.")]
public sealed record HomeRoadmap(
    [property: Description("The items, by date.")] IReadOnlyList<HomeRoadmapItem> Items,
    [property: Description("The distinct quarters, in order.")] IReadOnlyList<string> Quarters);

[Description("A week's briefing: the in-footprint changes first seen that week, the lead and what is coming up.")]
public sealed record HomeBriefing(
    [property: Description("The Monday the week starts.")] DateOnly WeekStart,
    [property: Description("The Sunday it ends.")] DateOnly WeekEnd,
    [property: Description("The first item, or null for a quiet week.")] WatchChangeRow? Lead,
    [property: Description("The week's items, most urgent first.")] IReadOnlyList<WatchChangeRow> Items,
    [property: Description("The next dated regulatory items.")] IReadOnlyList<HomeRoadmapItem> ComingUp,
    [property: Description("When the briefing was mailed, or null.")] DateTime? EmailSentAt);

[Description("A dated change ahead.")]
public sealed record HomeUpcomingItem(
    [property: Description("The change.")] Guid ChangeId,
    [property: Description("Its title, at most 300 characters.")] string Title,
    [property: Description("Its type.")] VocabRef ChangeType,
    [property: Description("The authority as published, at most 300 characters.")] string AuthorityLabel,
    [property: Description("The key date.")] DateOnly KeyDate,
    [property: Description("day, month, quarter or year."), AllowedValues("day", "month", "quarter", "year")] string? KeyDatePrecision,
    [property: Description("What the date is, or null.")] string? KeyDateLabel,
    [property: Description("The suggested urgency, or null.")] VocabRef? SuggestedUrgency,
    [property: Description("The source's address, at most 2000 characters.")] string SourceUrl);

[Description("A calendar subscription. The token is shown once, at creation, and never again.")]
public sealed record HomeCalendarFeed(
    [property: Description("The subscription's id.")] Guid Id,
    [property: Description("When it was created.")] DateTime CreatedAt,
    [property: Description("When a calendar last read it, or null.")] DateTime? LastUsedAt,
    [property: Description("When it was revoked, or null while live.")] DateTime? RevokedAt);

[Description("A new calendar subscription. Takes no fields.")]
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HomeCalendarFeedInput;

[Description("A new calendar subscription and its address, which carries the secret token and is shown only now.")]
public sealed record HomeCalendarFeedCreated(
    [property: Description("The subscription.")] HomeCalendarFeed Feed,
    [property: Description("The .ics address with its token, at most 2000 characters.")] string Url);
