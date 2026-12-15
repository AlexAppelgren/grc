using System.ComponentModel;
using System.Text.Json;
using ComplianceWatch.Modules.Feedback;

namespace ComplianceWatch.Modules.Taxonomy;

// The contract of the taxonomy routes, named as /openapi.json names each schema (VOC-01 to
// VOC-08, FP-01 to FP-05, I18N-01). Keys and kinds go out, never a phrase; a label is the
// screen's, resolved in the caller's language order.

[Description("A vocabulary value or term as a picker shows it: its stable key, its fixed kind, and its label in the caller's language.")]
public sealed record VocabRef(
    [property: Description("The value's stable key, which never changes.")] string Key,
    [property: Description("The value's fixed kind, or null when its list has none.")] string? Kind,
    [property: Description("The label in the caller's language, else the organisation's language, else English, else the original, else the key.")] string Label);

[Description("An agent as a screen names it: by its definition key.")]
public sealed record AgentRef(
    [property: Description("The agent's id.")] Guid Id,
    [property: Description("The agent definition's key, such as `watch_researcher`.")] string Key);

[Description("An agent named on a proposal: its definition key and the version that acted.")]
public sealed record ProposalAgentRef(
    [property: Description("The agent definition's key.")] string Key,
    [property: Description("The definition's version that acted.")] int Version);

[Description("One vocabulary list: its name, its tier (2 the shared library, 3 the organisation's own), its fixed kinds and how many values it holds.")]
public sealed record VocabularyListEntry(
    [property: Description("The list's name, as `/vocab/{list}` takes it.")] string List,
    [property: Description("2 for a shared library list, changed through proposals; 3 for one of the organisation's own lists, changed by holders of `vocab.manage`.")] int Tier,
    [property: Description("The name of the fixed kind the list's values carry, or null when they carry none.")] string? Kind,
    [property: Description("The values that kind may take; empty when the list has none.")] IReadOnlyList<string> Kinds,
    [property: Description("How many active values the list holds.")] int Count,
    [property: Description("How many retired values the list holds.")] int RetiredCount,
    [property: Description("Whether a library list takes proposals; always true for the lists served here.")] bool Proposable);

[Description("Every vocabulary list, whole: the set is short and fixed by the product.")]
public sealed record VocabularyListPage(
    [property: Description("The lists, library lists first.")] IReadOnlyList<VocabularyListEntry> Items,
    [property: Description("How many lists there are.")] int Total);

[Description("One value of a vocabulary list with its labels, usage and the list's own columns.")]
public record VocabularyRow(
    [property: Description("The stable key, which never changes.")] string Key,
    [property: Description("The fixed kind, or null when the list has none.")] string? Kind,
    [property: Description("The label in the caller's language order.")] string Label,
    [property: Description("Every label, keyed by content language code such as `en` or `sv`.")] IReadOnlyDictionary<string, string> Labels,
    [property: Description("When to use the value, as the admin wrote it.")] string UsageNote,
    [property: Description("Its place in pickers, lowest first.")] int SortOrder,
    [property: Description("False once retired: records keep it, pickers stop offering it.")] bool Active,
    [property: Description("A system value can be relabelled but never retired or merged away.")] bool IsSystem,
    [property: Description("Whether a new record takes this value by default.")] bool IsDefault,
    [property: Description("How many records carry the value.")] int UsageCount,
    [property: Description("The value's version: send it in If-Match to change it.")] int Version,
    [property: Description("The list's own columns, camelCased, such as `slaDays` or `restrictsFootprint`; a reference is the referenced row's key.")] IReadOnlyDictionary<string, object?> Extra,
    [property: Description("Who confirmed the wording of a library value: `seed`, `person`, `agent` or empty.")] string VerifiedOrigin,
    [property: Description("The agent that confirmed the approval that wrote it, or null.")] AgentRef? ConfirmedByAgent,
    [property: Description("The agent that proposed what an approval wrote, or null.")] AgentRef? ProposedByAgent);

[Description("One vocabulary value with where its labels came from.")]
public sealed record VocabularyRowDetail(
    string Key, string? Kind, string Label, IReadOnlyDictionary<string, string> Labels, string UsageNote, int SortOrder, bool Active,
    bool IsSystem, bool IsDefault, int UsageCount, int Version, IReadOnlyDictionary<string, object?> Extra, string VerifiedOrigin,
    AgentRef? ConfirmedByAgent, AgentRef? ProposedByAgent,
    [property: Description("The language the value was first written in, or null.")] string? OriginalLanguage,
    [property: Description("The languages whose label a machine translated and no person has confirmed.")] IReadOnlyList<string> MachineLanguages)
    : VocabularyRow(Key, Kind, Label, Labels, UsageNote, SortOrder, Active, IsSystem, IsDefault, UsageCount, Version, Extra, VerifiedOrigin, ConfirmedByAgent, ProposedByAgent);

[Description("A list's values, whole: a list holds at most TENANT_LIST_MAX_ROWS values.")]
public sealed record VocabularyRowPage(
    [property: Description("The values in their order.")] IReadOnlyList<VocabularyRow> Items,
    [property: Description("How many values were returned.")] int Total);

[Description("A new value for a list.")]
public sealed record VocabularyCreateBody(
    [property: Description("The labels by content language code; at least one, each at most 200 characters.")] Dictionary<string, string> Labels,
    [property: Description("The stable key, at most 80 characters; made from the English label when left out.")] string? Key = null,
    [property: Description("The fixed kind, one of the list's `kinds`; required on lists whose values sit inside categories.")] string? Kind = null,
    [property: Description("When to use the value.")] string? UsageNote = null,
    [property: Description("Its place in pickers; after the last value when left out.")] int? SortOrder = null,
    [property: Description("The list's own columns, by name or camelCase; others are ignored.")] Dictionary<string, JsonElement>? Extra = null,
    [property: Description("True to add the value although a near match exists. Defaults to false.")] bool? Force = null);

[Description("A change to a value: only the fields sent change; the key never does.")]
public sealed record VocabularyPatchBody(
    [property: Description("Labels to write, by content language code.")] Dictionary<string, string>? Labels = null,
    [property: Description("The new usage note.")] string? UsageNote = null,
    [property: Description("The new place in pickers.")] int? SortOrder = null,
    [property: Description("The list's own columns to change.")] Dictionary<string, JsonElement>? Extra = null);

[Description("The keys in the order people should see them; keys left out keep their order after them.")]
public sealed record VocabularyReorderBody([property: Description("Keys of the list, in the new order.")] List<string> Keys);

[Description("Retire a value.")]
public sealed record VocabularyRetireBody([property: Description("True to retire a value records still carry. Defaults to false.")] bool? Confirm = null);

[Description("A value retired.")]
public sealed record VocabularyRetired(
    [property: Description("The value's key.")] string Key,
    [property: Description("How many records carry it and keep it.")] int UsageCount,
    [property: Description("Always true.")] bool Retired);

[Description("A value restored.")]
public sealed record VocabularyRestored(
    [property: Description("The value's key.")] string Key,
    [property: Description("How many records carry it.")] int UsageCount,
    [property: Description("Always true.")] bool Restored);

[Description("The value to keep.")]
public sealed record VocabularyMergeBody([property: Description("The key of the value the duplicate folds into.")] string Into);

[Description("A merge, previewed or done.")]
public sealed record VocabularyMerged(
    [property: Description("The key merged away.")] string From,
    [property: Description("The key kept.")] string Into,
    [property: Description("How many records carried the merged-away value.")] int UsageCount,
    [property: Description("How many records move; a record that already carries the kept value keeps one link and is not counted.")] int Repointed,
    [property: Description("True when nothing was written.")] bool DryRun);

[Description("A value a member asks for.")]
public sealed record VocabularySuggestBody(
    [property: Description("The labels by content language code; at least one.")] Dictionary<string, string> Labels,
    [property: Description("The stable key; made from the English label when left out.")] string? Key = null,
    [property: Description("When to use the value.")] string? UsageNote = null);

[Description("A suggestion waiting for an admin, or answered.")]
public sealed record VocabularySuggestionRow(
    [property: Description("The suggestion's id.")] Guid Id,
    [property: Description("The list it is for.")] string List,
    [property: Description("The key asked for.")] string Key,
    [property: Description("The labels asked for, by content language code.")] JsonElement Labels,
    [property: Description("The usage note asked for.")] string UsageNote,
    [property: Description("Who suggested it.")] NamedRef? SuggestedBy,
    [property: Description("`pending`, `accepted` once the value was created, or `declined`.")] string Status,
    [property: Description("When it was suggested.")] DateTime CreatedAt);

[Description("One page of waiting suggestions, oldest first.")]
public sealed record VocabularySuggestionPage(
    [property: Description("The suggestions.")] IReadOnlyList<VocabularySuggestionRow> Items,
    [property: Description("How many are waiting.")] int Total);

[Description("A proposal for the shared library, as the queue shows it.")]
public sealed record ProposalRow(
    [property: Description("The proposal's id.")] Guid Id,
    [property: Description("What it proposes, such as `vocabulary_create` or `term_update`.")] string Kind,
    [property: Description("`open` until a second person or agent decides it.")] string Status,
    [property: Description("A one-line title.")] string Title,
    [property: Description("The kind of record it targets, such as a list name or `taxonomy_term`.")] string TargetType,
    [property: Description("The record it targets, or null for a new one.")] Guid? TargetId,
    [property: Description("The change it came from, or null.")] Guid? ChangeId,
    [property: Description("What it proposes, as the approval would write it.")] JsonElement Payload,
    [property: Description("A source per field, or empty.")] JsonElement FieldSources,
    [property: Description("The source's label, or empty.")] string SourceLabel,
    [property: Description("The source's https link, or empty.")] string SourceUrl,
    [property: Description("Risk flag keys the screen raised; empty when none.")] IReadOnlyList<string> RiskFlags,
    [property: Description("The legal date it takes effect, or null.")] DateOnly? EffectiveFrom,
    [property: Description("`user` for a person, `agent` for an agent.")] string Origin,
    [property: Description("The agent run it was filed under, or null.")] Guid? AgentRunId,
    [property: Description("The model that drafted it, or empty.")] string Model,
    [property: Description("The person who proposed it, or null.")] NamedRef? ProposedBy,
    [property: Description("The agent that proposed it, or null.")] ProposalAgentRef? ProposedByAgent,
    [property: Description("Always false in this edition: there is one organisation.")] bool FromOrganisation,
    [property: Description("The person who decided it, or null.")] NamedRef? ReviewedBy,
    [property: Description("The agent that decided it, or null.")] ProposalAgentRef? ReviewedByAgent,
    [property: Description("The person who corrected it, or null.")] NamedRef? CorrectedBy,
    [property: Description("The agent that corrected it, or null.")] ProposalAgentRef? CorrectedByAgent,
    [property: Description("When it was decided, or null.")] DateTime? ReviewedAt,
    [property: Description("Why it was rejected, or empty.")] string RejectionCode,
    [property: Description("The reviewer's note, or empty.")] string ReviewNote,
    [property: Description("When the approval wrote it, or null.")] DateTime? AppliedAt,
    [property: Description("Whether it carries many rows.")] bool IsBatch,
    [property: Description("How many rows a batch carries.")] int RowCount,
    [property: Description("When it was filed.")] DateTime CreatedAt);

[Description("A library change filed as a proposal: nothing changes until a second person or agent approves it.")]
public sealed record ProposalAccepted([property: Description("The proposal filed.")] ProposalRow Proposal);

[Description("One taxonomy term with its dimension, labels and whether it mirrors a jurisdiction.")]
public sealed record TaxonomyTermRow(
    [property: Description("The term's id.")] Guid Id,
    [property: Description("The term's stable key.")] string Key,
    [property: Description("Always null: a term carries no kind.")] string? Kind,
    [property: Description("The label in the caller's language order.")] string Label,
    [property: Description("Every label, by content language code.")] IReadOnlyDictionary<string, string> Labels,
    [property: Description("The dimension the term sits in.")] VocabRef Dimension,
    [property: Description("The parent term's key, or null.")] string? ParentKey,
    [property: Description("When to use the term.")] string UsageNote,
    [property: Description("Its place in its dimension.")] int SortOrder,
    [property: Description("False once retired.")] bool Active,
    [property: Description("Whether the platform seeded it.")] bool IsSystem,
    [property: Description("The term's version: send it in If-Match to propose a change.")] int Version,
    [property: Description("True when the dimension's terms mirror the jurisdictions and are never proposed.")] bool Mirrored,
    [property: Description("Who confirmed the wording: `seed`, `person`, `agent` or empty.")] string VerifiedOrigin,
    [property: Description("The agent that confirmed it, or null.")] AgentRef? ConfirmedByAgent,
    [property: Description("The agent that proposed it, or null.")] AgentRef? ProposedByAgent);

[Description("Terms, whole, in dimension order.")]
public sealed record TaxonomyTermPage(
    [property: Description("The terms.")] IReadOnlyList<TaxonomyTermRow> Items,
    [property: Description("How many terms were returned.")] int Total);

[Description("A new term for the shared library, filed as a proposal.")]
public sealed record TaxonomyTermCreateBody(
    [property: Description("The dimension's key, such as `service_type`.")] string Dimension,
    [property: Description("The labels by content language code; at least one.")] Dictionary<string, string> Labels,
    [property: Description("The stable key; made from the English label when left out.")] string? Key = null,
    [property: Description("When to use the term.")] string? UsageNote = null,
    [property: Description("The key of a parent term in the same dimension, or null.")] string? Parent = null);

[Description("A jurisdiction the library covers.")]
public sealed record JurisdictionRow(
    [property: Description("The jurisdiction's key, such as `se`.")] string Key,
    [property: Description("`supranational`, `country` or `international`.")] string? Kind,
    [property: Description("The label in the caller's language order.")] string Label,
    [property: Description("The parent's key, such as `eu` for Sweden, or null.")] string? ParentKey,
    [property: Description("The language its law is published in, or null.")] VocabRef? DefaultLanguage);

[Description("One country and how the organisation follows it.")]
public sealed record MarketRow(
    [property: Description("The country.")] VocabRef Jurisdiction,
    [property: Description("`operating` when the regulatory scope names it, `watching` when it is watched, else `not_followed`.")] string Level);

[Description("A country to watch or stop watching.")]
public sealed record MarketWatchBody([property: Description("The country's jurisdiction key, at most 80 characters.")] string Jurisdiction);

[Description("One tag on one record.")]
public sealed record TaggingBody(
    [property: Description("The tag's key on the `tenant_tag` list.")] string TagKey,
    [property: Description("`obligation`, `change`, `change_case` or `tenant_obligation`.")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId);

[Description("One tag on many records of one kind.")]
public sealed record TaggingBatchBody(
    [property: Description("The tag's key on the `tenant_tag` list.")] string TagKey,
    [property: Description("`obligation`, `change`, `change_case` or `tenant_obligation`.")] string SubjectType,
    [property: Description("The records' ids, at least one and at most BULK_TAGGING_MAX_RECORDS.")] List<Guid> SubjectIds);

[Description("The tags one record carries.")]
public sealed record TaggingRecordTags(
    [property: Description("The record's kind.")] string SubjectType,
    [property: Description("The record's id.")] Guid SubjectId,
    [property: Description("Its tags.")] IReadOnlyList<VocabRef> Tags);

[Description("Records named by id, with their count.")]
public sealed record TaggingIds([property: Description("How many.")] int Count, [property: Description("Their ids.")] IReadOnlyList<Guid> Ids);

[Description("Records left alone because the caller cannot read them or they do not exist.")]
public sealed record TaggingSkipped([property: Description("How many.")] int Count);

[Description("What a bulk tagging did, or would do on a dry run.")]
public sealed record TaggingBatchOutcome(
    [property: Description("The tag.")] VocabRef Tag,
    [property: Description("The records' kind.")] string SubjectType,
    [property: Description("Records that gain the tag.")] TaggingIds Gained,
    [property: Description("Records that already carried it.")] TaggingIds AlreadyTagged,
    [property: Description("Records skipped.")] TaggingSkipped Skipped);

[Description("A term, by its dimension's key and its own.")]
public sealed record FootprintTermSelector(
    [property: Description("The dimension's key.")] string Dimension,
    [property: Description("The term's key.")] string Key);

[Description("A term in one legal entity's own scope.")]
public sealed record FootprintEntityTermSelector(
    [property: Description("The legal entity's id.")] Guid OrgUnitId,
    [property: Description("`regime`, `service_type` or `licensed_activity`.")] string Dimension,
    [property: Description("The term's key.")] string Key);

[Description("A term as the regulatory scope screens show it.")]
public sealed record FootprintTermRef(
    [property: Description("The term's key.")] string Key,
    [property: Description("Always null.")] string? Kind,
    [property: Description("The label in the caller's language order.")] string Label,
    [property: Description("The dimension's key.")] string Dimension);

[Description("A term taken out of, or put back into, one legal entity's own scope.")]
public sealed record FootprintEntityTermRef(
    [property: Description("The legal entity.")] NamedRef OrgUnit,
    [property: Description("The term.")] FootprintTermRef Term);

[Description("A regulation the library does not cover, asked into the regulatory scope.")]
public sealed record ScopeItemInput(
    [property: Description("Its name, 1 to 200 characters.")] string Name,
    [property: Description("The jurisdiction's key.")] string Jurisdiction,
    [property: Description("The key of a `regime` term.")] string RegimeTerm,
    [property: Description("A public https page that publishes it, at most 2000 characters.")] string SourceUrl,
    [property: Description("What it covers, at most SCOPE_ITEM_DESCRIPTION_MAX_CHARS characters.")] string? Description = null,
    [property: Description("Its official reference, at most 200 characters.")] string? OfficialReference = null);

[Description("A scope item: a regulation the library does not cover, in or asked into the regulatory scope.")]
public sealed record ScopeItemRow(
    [property: Description("Its id, or null on a dry run.")] Guid? Id,
    [property: Description("Its key, made from its name.")] string Key,
    [property: Description("Its name.")] string Name,
    [property: Description("What it covers.")] string Description,
    [property: Description("Its jurisdiction.")] VocabRef Jurisdiction,
    [property: Description("Its regime term.")] FootprintTermRef RegimeTerm,
    [property: Description("Its official reference.")] string OfficialReference,
    [property: Description("The public page that publishes it.")] string SourceUrl,
    [property: Description("`requested`, `in_scope`, `declined` or `removed`.")] string Status,
    [property: Description("`waiting_for_agent` while in scope, else null.")] string? Research);

[Description("A regulatory scope change to ask for. Each list is optional; at least one line is needed.")]
public sealed record FootprintRequestBody(
    [property: Description("Terms to add, at most FOOTPRINT_CHANGE_MAX_TERMS.")] List<FootprintTermSelector>? Adds = null,
    [property: Description("Terms to remove, at most FOOTPRINT_CHANGE_MAX_TERMS.")] List<FootprintTermSelector>? Removes = null,
    [property: Description("Scope items to add, at most FOOTPRINT_CHANGE_MAX_TERMS.")] List<ScopeItemInput>? ScopeItemAdds = null,
    [property: Description("Keys of scope items in scope to remove, at most FOOTPRINT_CHANGE_MAX_TERMS.")] List<string>? ScopeItemRemoves = null,
    [property: Description("Terms to take out of a legal entity's own scope, at most FOOTPRINT_ENTITY_CHANGE_MAX.")] List<FootprintEntityTermSelector>? EntityExclusions = null,
    [property: Description("Terms to put back into a legal entity's own scope, at most FOOTPRINT_ENTITY_CHANGE_MAX.")] List<FootprintEntityTermSelector>? EntityInclusions = null);

[Description("A decision on a regulatory scope change.")]
public sealed record FootprintDecisionBody([property: Description("A note for the record, at most 2000 characters.")] string? Note = null);

[Description("How many records one side of a change hides and reveals.")]
public sealed record FootprintPreviewCount(
    [property: Description("Records now in scope that the change takes out.")] int Hidden,
    [property: Description("Records now out of scope that the change brings in.")] int Revealed,
    [property: Description("Whether the count could be made.")] bool Available);

[Description("What a regulatory scope change hides and reveals: counted again while it waits, kept as it was at the decision.")]
public sealed record FootprintPreview(
    [property: Description("Library obligations.")] FootprintPreviewCount Obligations,
    [property: Description("Open cases.")] FootprintPreviewCount Cases);

[Description("A regulatory scope change request.")]
public sealed record FootprintRequestRow(
    [property: Description("Its id.")] Guid Id,
    [property: Description("`pending`, `approved`, `rejected` or `withdrawn`.")] string Status,
    [property: Description("Who asked.")] NamedRef? RequestedBy,
    [property: Description("When.")] DateTime RequestedAt,
    [property: Description("Terms added.")] IReadOnlyList<FootprintTermRef> Adds,
    [property: Description("Terms removed.")] IReadOnlyList<FootprintTermRef> Removes,
    [property: Description("Scope items added.")] IReadOnlyList<ScopeItemRow> ScopeItemAdds,
    [property: Description("Scope items removed.")] IReadOnlyList<ScopeItemRow> ScopeItemRemoves,
    [property: Description("Terms taken out of a legal entity's own scope.")] IReadOnlyList<FootprintEntityTermRef> EntityExclusions,
    [property: Description("Terms put back into a legal entity's own scope.")] IReadOnlyList<FootprintEntityTermRef> EntityInclusions,
    [property: Description("What it hides and reveals.")] FootprintPreview Preview,
    [property: Description("Who decided, or null.")] NamedRef? DecidedBy,
    [property: Description("When it was decided, or null.")] DateTime? DecidedAt,
    [property: Description("The decision's note.")] string DecisionNote,
    [property: Description("The version: send it in If-Match to decide.")] int Version);

[Description("One page of regulatory scope change requests, newest first.")]
public sealed record FootprintRequestPage(
    [property: Description("The requests.")] IReadOnlyList<FootprintRequestRow> Items,
    [property: Description("How many there are.")] int Total,
    [property: Description("Whether the caller is the only person who may approve, and so may approve their own request.")] bool SoleApprover);

[Description("What a regulatory scope change would do, written nowhere.")]
public sealed record FootprintDryRun(
    [property: Description("Terms added.")] IReadOnlyList<FootprintTermRef> Adds,
    [property: Description("Terms removed.")] IReadOnlyList<FootprintTermRef> Removes,
    [property: Description("Scope items added.")] IReadOnlyList<ScopeItemRow> ScopeItemAdds,
    [property: Description("Scope items removed.")] IReadOnlyList<ScopeItemRow> ScopeItemRemoves,
    [property: Description("Legal entity lines taken out.")] IReadOnlyList<FootprintEntityTermRef> EntityExclusions,
    [property: Description("Legal entity lines put back.")] IReadOnlyList<FootprintEntityTermRef> EntityInclusions,
    [property: Description("What it would hide and reveal.")] FootprintPreview Preview,
    [property: Description("Always true.")] bool DryRun);

[Description("One dimension of the regulatory scope with its chosen terms.")]
public sealed record FootprintDimension(
    [property: Description("The dimension.")] VocabRef Dimension,
    [property: Description("Whether its terms narrow what the organisation sees.")] bool RestrictsFootprint,
    [property: Description("The terms in the scope.")] IReadOnlyList<VocabRef> Terms,
    [property: Description("Whether every active term of the dimension is in the scope.")] bool AllSelected);

[Description("The organisation's regulatory scope.")]
public sealed record FootprintView(
    [property: Description("Every active dimension with its chosen terms.")] IReadOnlyList<FootprintDimension> Dimensions,
    [property: Description("The request waiting for a decision, or null.")] FootprintRequestRow? PendingRequest,
    [property: Description("Every country and how it is followed.")] IReadOnlyList<MarketRow> Markets,
    [property: Description("Scope items in scope.")] IReadOnlyList<ScopeItemRow> ScopeItems);

[Description("Why a term is suggested: the legal entity and the register line behind it.")]
public sealed record FootprintSuggestionReason(
    [property: Description("The legal entity.")] NamedRef OrgUnit,
    [property: Description("The register's own wording, or null.")] string? RegisterLine);

[Description("A term the register facts suggest adding or removing.")]
public sealed record FootprintSuggestionLine(
    [property: Description("The term.")] FootprintTermRef Term,
    [property: Description("Why.")] IReadOnlyList<FootprintSuggestionReason> Reasons);

[Description("Terms the register facts suggest taking out of, or putting back into, one legal entity's own scope.")]
public sealed record FootprintEntitySuggestion(
    [property: Description("The legal entity.")] NamedRef OrgUnit,
    [property: Description("Its main business as the register names it.")] string MainBusiness,
    [property: Description("The terms.")] IReadOnlyList<FootprintTermRef> Terms);

[Description("The regulatory scope the public register facts suggest; nothing changes until a request is approved.")]
public sealed record FootprintSuggestions(
    [property: Description("Terms to add.")] IReadOnlyList<FootprintSuggestionLine> Adds,
    [property: Description("Terms to remove.")] IReadOnlyList<FootprintSuggestionLine> Removes,
    [property: Description("Legal entity lines to take out.")] IReadOnlyList<FootprintEntitySuggestion> EntityExclusions,
    [property: Description("Legal entity lines to put back.")] IReadOnlyList<FootprintEntitySuggestion> EntityInclusions,
    [property: Description("When the registers were last read, or null.")] DateTime? ReadAt);
