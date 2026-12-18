using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform.Http;
using System.ComponentModel;

namespace ComplianceWatch.Modules.Library;

// The library's contracts, named as the Django schema components in /openapi.json so the
// generated TypeScript types keep their names. Every list value is a key and a kind with a
// label in the reader's language; the screens branch on the key, never on the label.

[Description("One language of a text, saying whether it is the original and whether a machine translated it and no person has confirmed it yet.")]
public sealed record LocalizedText(
    [property: Description("The text.")] string Text,
    [property: Description("Its language key, for example sv or en.")] string Language,
    [property: Description("True for the language the text was written or published in.")] bool IsOriginal,
    [property: Description("True for a machine translation no person has confirmed; the screen labels it.")] bool IsMachine);

[Description("A legal date known to a precision: a plain date, never a timestamp.")]
public sealed record PartialDate(
    [property: Description("The date. For a coarser precision it is the first day of the month, quarter or year.")] DateOnly Date,
    [property: Description("How precisely the date is known: day, month, quarter or year.")] string Precision);

[Description("An instrument as a row or a pill names it.")]
public sealed record ObligationInstrumentRef(
    [property: Description("The instrument's id, the one GET /instruments/{instrumentId} opens.")] Guid Id,
    [property: Description("The instrument's stable key.")] string Key,
    [property: Description("The name it goes by on screen, one to three words: the short name, or a compact form of the official reference when the short name is longer.")] string ShortName);

[Description("Who confirmed the approval that wrote a version, and which agent proposed it.")]
public sealed record VersionConfirmation(
    [property: Description("Who confirmed it: person, agent, or empty for a seeded row. Only person reads as verified by a person.")] string VerifiedOrigin,
    [property: Description("The agent that confirmed it, or null when a person did or for a seeded row.")] AgentRef? ConfirmedByAgent,
    [property: Description("The agent that proposed it, or null when a person proposed it, for a seeded row or for a private proposal.")] AgentRef? ProposedByAgent);

[Description("A version of an obligation's summary as a row carries it.")]
public sealed record ObligationVersionRef(
    [property: Description("The version number, 1 for the first.")] int VersionNumber,
    [property: Description("The day it takes effect, or null for since always.")] PartialDate? EffectiveFrom,
    [property: Description("When its proposal was approved, or null for a seeded version.")] DateTime? ApprovedAt,
    [property: Description("Who confirmed it: person, agent, or empty for a seeded row.")] string VerifiedOrigin,
    [property: Description("The confirming agent, or null.")] AgentRef? ConfirmedByAgent,
    [property: Description("The proposing agent, or null.")] AgentRef? ProposedByAgent);

[Description("A version of an obligation's summary with the dates it runs between.")]
public sealed record ObligationVersionRow(
    [property: Description("The version number, 1 for the first.")] int VersionNumber,
    [property: Description("The day it takes effect, or null for since always.")] PartialDate? EffectiveFrom,
    [property: Description("The day before the next version takes effect, derived and never stored; null for the last version.")] PartialDate? EffectiveTo,
    [property: Description("When its proposal was approved, or null for a seeded version.")] DateTime? ApprovedAt,
    [property: Description("Who confirmed it: person, agent, or empty for a seeded row.")] string VerifiedOrigin,
    [property: Description("The confirming agent, or null.")] AgentRef? ConfirmedByAgent,
    [property: Description("The proposing agent, or null.")] AgentRef? ProposedByAgent);

[Description("One scope dimension of a record and the terms it carries in it.")]
public sealed record ScopeDimension(
    [property: Description("The dimension.")] VocabRef Dimension,
    [property: Description("The terms the record carries in it; empty means no restriction.")] IReadOnlyList<VocabRef> Terms,
    [property: Description("True when the record carries every active term of the dimension.")] bool AllSelected);

[Description("A dimension in which a record falls outside the organisation's regulatory scope, with the terms it carries there.")]
public sealed record OutsideReason(
    [property: Description("The dimension.")] VocabRef Dimension,
    [property: Description("The record's terms in it, none of which the scope names.")] IReadOnlyList<VocabRef> Terms);

[Description("One duty of the inventory as a list row: the library's facts and the organisation's register overlay beside them.")]
public sealed record ObligationRow(
    [property: Description("The obligation's id.")] Guid Id,
    [property: Description("The obligation's stable key; it never changes and is what an agent cites.")] string StableKey,
    [property: Description("Where in its instrument the duty sits, for example 9 kap. 6 §.")] string RefLabel,
    [property: Description("The title in the reader's best language, or null.")] LocalizedText? Title,
    [property: Description("The instrument it comes from.")] ObligationInstrumentRef Instrument,
    [property: Description("The instrument's level.")] VocabRef BindingLevel,
    [property: Description("False for guidance a bank complies with or explains.")] bool Binding,
    [property: Description("The duty type.")] VocabRef DutyType,
    [property: Description("The library's tags on the duty.")] IReadOnlyList<VocabRef> Tags,
    [property: Description("The organisation's own tags on the duty.")] IReadOnlyList<VocabRef> TenantTags,
    [property: Description("True for the organisation's own record rather than a shared library fact.")] bool PrivateToUs,
    [property: Description("Every active scope dimension with the terms the duty carries.")] IReadOnlyList<ScopeDimension> Scope,
    [property: Description("The version in force on the date read, or null before the first.")] ObligationVersionRef? Version,
    [property: Description("The next version to take effect after that date, or null.")] ObligationVersionRef? UpcomingVersion,
    [property: Description("The jurisdiction the instrument is filed under.")] VocabRef Jurisdiction,
    [property: Description("True when the duty falls inside the organisation's regulatory scope.")] bool InFootprint,
    [property: Description("Why the scope would hide it: one entry per dimension it falls outside; empty when inside.")] IReadOnlyList<OutsideReason> OutsideReason,
    [property: Description("When a person last held the record against its source, or null.")] DateTime? LastVerifiedAt,
    [property: Description("Who did, or null.")] NamedRef? VerifiedBy,
    [property: Description("Open regulatory changes touching the duty; always 0 here.")] int OpenChangeCount,
    [property: Description("The organisation's answer: applies, not_applicable or under_assessment."), AllowedValues("applies", "not_applicable", "under_assessment")] string Applicability,
    [property: Description("The compliance status where it applies, the worst applying entity's; null otherwise.")] VocabRef? ComplianceStatus,
    [property: Description("The first-line owner, or null.")] NamedRef? FirstLineOwner,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam);

[Description("One page of the obligations inventory.")]
public sealed record ObligationPage(
    [property: Description("The rows, at most limit of them, ordered by stable key.")] IReadOnlyList<ObligationRow> Items,
    [property: Description("How many rows match in all.")] int Total);

[Description("The instrument an obligation comes from, as its card heads it.")]
public sealed record ObligationInstrumentSummary(
    [property: Description("The instrument's id.")] Guid Id,
    [property: Description("The instrument's stable key.")] string Key,
    [property: Description("The name it goes by on screen, one to three words.")] string ShortName,
    [property: Description("Its full name in the reader's best language, or null.")] LocalizedText? Name,
    [property: Description("Its official reference.")] string OfficialRef,
    [property: Description("What it implements, as the official numbers say it, or empty.")] string ImplementsNote);

[Description("A provision an obligation cites, with the law's own words in every language its version in force holds.")]
public sealed record ObligationProvisionRef(
    [property: Description("The provision's id.")] Guid Id,
    [property: Description("How the law numbers it.")] string RefLabel,
    [property: Description("Its place in the instrument's tree.")] string Path,
    [property: Description("Its heading, or null.")] string? Heading,
    [property: Description("Every language of its text in force, the original first, then by key; empty when the library holds none yet.")] IReadOnlyList<LocalizedText> Texts);

[Description("A duty filed beside this one.")]
public sealed record RelatedObligation(
    [property: Description("The related obligation's id.")] Guid Id,
    [property: Description("Its title in the reader's best language, or null.")] LocalizedText? Title,
    [property: Description("Its instrument.")] ObligationInstrumentRef Instrument,
    [property: Description("Whether its instrument binds.")] bool Binding,
    [property: Description("How the two relate.")] VocabRef Relation);

[Description("Where a record came from and who last held it against its source.")]
public sealed record ObligationProvenance(
    [property: Description("How it was created: seed, agent or person.")] string CreatedOrigin,
    [property: Description("The model that drafted it, or empty.")] string CreatedModel,
    [property: Description("When it was created.")] DateTime CreatedAt,
    [property: Description("The person who last re-verified it, or null.")] NamedRef? VerifiedBy,
    [property: Description("When it was last re-verified, or null.")] DateTime? LastVerifiedAt,
    [property: Description("The public page it was taken from.")] string SourceUrl,
    [property: Description("How that page is named.")] string SourceLabel,
    [property: Description("Who confirmed the approval that wrote the version in force: agent when a second, independent agent reviewed it, user when a person approved it, empty for a seeded version or when no version is in force. Never the later re-verification, which is verifiedBy.")] string VerifiedOrigin = "",
    [property: Description("The independent agent that confirmed the approval, by definition key, when verifiedOrigin is agent. Null when a person approved it.")] AgentRef? ConfirmedByAgent = null,
    [property: Description("The agent that proposed the version in force, by definition key. Null when a person proposed it, and for the organisation's own private proposals, whose proposer is never shown.")] AgentRef? ProposedByAgent = null);

[Description("One duty as it stood on a date, with its facts, versions, citations and the organisation's register overlay.")]
public sealed record ObligationDetail(
    [property: Description("The obligation's id.")] Guid Id,
    [property: Description("Its stable key.")] string StableKey,
    [property: Description("Where in its instrument it sits.")] string RefLabel,
    [property: Description("Its title in the reader's best language, or null.")] LocalizedText? Title,
    [property: Description("Its instrument.")] ObligationInstrumentSummary Instrument,
    [property: Description("The instrument's regime, the sector boundary.")] VocabRef Regime,
    [property: Description("The instrument's level.")] VocabRef BindingLevel,
    [property: Description("False for guidance a bank complies with or explains.")] bool Binding,
    [property: Description("The duty type.")] VocabRef DutyType,
    [property: Description("What triggers the duty or how often it recurs.")] string TriggerFrequency,
    [property: Description("How long records must be kept.")] string Retention,
    [property: Description("What a breach can cost.")] string SanctionExposure,
    [property: Description("Which products it reaches, in words.")] string ProductScope,
    [property: Description("The library's tags.")] IReadOnlyList<VocabRef> Tags,
    [property: Description("The organisation's own tags.")] IReadOnlyList<VocabRef> TenantTags,
    [property: Description("True for the organisation's own record.")] bool PrivateToUs,
    [property: Description("Every active scope dimension with the terms the duty carries.")] IReadOnlyList<ScopeDimension> Scope,
    [property: Description("True when it falls inside the organisation's regulatory scope.")] bool InFootprint,
    [property: Description("Why the scope would hide it; empty when inside.")] IReadOnlyList<OutsideReason> OutsideReason,
    [property: Description("The summary in force in the reader's best language, or null before the first version.")] LocalizedText? Summary,
    [property: Description("Every language of the summary in force.")] IReadOnlyList<LocalizedText> Translations,
    [property: Description("The version in force, or null before the first.")] ObligationVersionRow? Version,
    [property: Description("Every version, in order.")] IReadOnlyList<ObligationVersionRow> Versions,
    [property: Description("The provisions it cites that this caller may read, with their words.")] IReadOnlyList<ObligationProvisionRef> Provisions,
    [property: Description("The duties filed beside it that this caller may read.")] IReadOnlyList<RelatedObligation> Related,
    [property: Description("Where it came from and when it was last re-verified.")] ObligationProvenance Provenance,
    [property: Description("The organisation's answer: applies, not_applicable or under_assessment."), AllowedValues("applies", "not_applicable", "under_assessment")] string Applicability,
    [property: Description("The compliance status where it applies; null otherwise.")] VocabRef? ComplianceStatus,
    [property: Description("The first-line owner, or null.")] NamedRef? FirstLineOwner,
    [property: Description("The owning team, or null.")] VocabRef? OwnerTeam);

[Description("One stretch of a sentence-level diff.")]
public sealed record DiffSegment(
    [property: Description("equal for an unchanged sentence, delete for one the newer version dropped, insert for one it adds.")] string Op,
    [property: Description("The sentence.")] string Text);

[Description("What changed between two versions of one record, sentence by sentence.")]
public sealed record VersionDiff(
    [property: Description("The older version's number.")] int FromVersion,
    [property: Description("The newer version's number.")] int ToVersion,
    [property: Description("When the older version takes effect, or null.")] PartialDate? FromEffective,
    [property: Description("When the newer version takes effect, or null.")] PartialDate? ToEffective,
    [property: Description("Who confirmed the older version; null for a provision.")] VersionConfirmation? FromConfirmation,
    [property: Description("Who confirmed the newer version; null for a provision.")] VersionConfirmation? ToConfirmation,
    [property: Description("The language compared in.")] string Language,
    [property: Description("True when either side is a machine translation no person has confirmed.")] bool IsMachine,
    [property: Description("The sentences, in order.")] IReadOnlyList<DiffSegment> Segments);

[Description("The authority behind an instrument.")]
public sealed record InstrumentAuthorityRef(
    [property: Description("The authority's key.")] string Key,
    [property: Description("Its full name.")] string Name,
    [property: Description("Its short name, for example FI.")] string ShortName,
    [property: Description("Its web address.")] string Url);

[Description("One instrument of the inventory as a list row.")]
public sealed record InstrumentRow(
    [property: Description("The instrument's id.")] Guid Id,
    [property: Description("Its stable key.")] string StableKey,
    [property: Description("The name it goes by on screen, one to three words.")] string ShortName,
    [property: Description("Its full name in the reader's best language, or null.")] LocalizedText? Name,
    [property: Description("Its level.")] VocabRef Level,
    [property: Description("False for guidance a bank complies with or explains.")] bool Binding,
    [property: Description("The jurisdiction it is filed under.")] VocabRef Jurisdiction,
    [property: Description("The authority behind it, or null.")] InstrumentAuthorityRef? Authority,
    [property: Description("Its regime, the sector boundary.")] VocabRef Regime,
    [property: Description("Its official reference.")] string OfficialRef,
    [property: Description("When it comes into force, or null.")] PartialDate? InForceFrom,
    [property: Description("When it ceases to be in force, or null.")] PartialDate? InForceTo,
    [property: Description("What it implements, as the official numbers say it, or empty.")] string ImplementsNote,
    [property: Description("How many of its obligations GET /obligations would list for the same footprint value and obligation filters: what the inventory shows under it.")] int ObligationCount,
    [property: Description("True when it falls inside the organisation's regulatory scope.")] bool InFootprint,
    [property: Description("True for the organisation's own record.")] bool PrivateToUs,
    [property: Description("When a person last re-verified it, or null.")] DateTime? LastVerifiedAt,
    [property: Description("The public page it was taken from.")] string SourceUrl,
    [property: Description("Its obligations counted for the grouped inventory, whatever the footprint value and filters of this read.")] InstrumentRowCounts Counts,
    [property: Description("From POST /instruments/search: the obligations under it that the search found for q and every filter lets through, best first, as GET /obligations lists them; empty when it was found by its name alone. Null from GET /instruments.")] IReadOnlyList<ObligationRow>? Matches = null,
    [property: Description("From POST /instruments/search: true when q is part of its official reference, short name or a title, false when it is listed only for its matches. Null from GET /instruments.")] bool? FoundByName = null);

[Description("The obligations under one instrument, counted for its row in the grouped inventory.")]
public sealed record InstrumentRowCounts(
    [property: Description("Every obligation under it the caller may read, as GET /obligations with footprint all counts.")] int InLibrary,
    [property: Description("Those inside the organisation's regulatory scope, as GET /obligations with footprint in counts.")] int InScope,
    [property: Description("Of those inside the scope, how many the organisation's register has not decided yet (applicability under_assessment). Null when the caller may not read the register (register.read).")] int? Undecided,
    [property: Description("How many gaps are open or being remediated on the obligations inside the scope. Null when the caller may not read the register (register.read).")] int? OpenGaps);

[Description("One page of the instruments inventory.")]
public sealed record InstrumentPage(
    [property: Description("The rows, at most limit of them, ordered by stable key; from POST /instruments/search, the instruments of the obligations found come first, the one of the best match first.")] IReadOnlyList<InstrumentRow> Items,
    [property: Description("How many rows match in all.")] int Total,
    [property: Description("From POST /instruments/search: true when the search found every obligation that matches, so each row's matches are all of its own; false when it may have left some out, because the query's vector was missing, the vector index answered, a leg stopped at SEARCH_RETRIEVAL_DEPTH (50) records or more than 100 obligations matched. Null from GET /instruments.")] bool? MatchesComplete = null);

[Description("A search of the instruments inventory and their obligations, sent in the body so the phrase never travels in an address or a request log. The filters are those of GET /instruments, each read and refused exactly as there.")]
public sealed record InstrumentSearchRequest(
    [property: Description("What to look for, 1 to 200 characters: matched against each instrument's official reference, short name and titles, and searched for among the obligations by the hybrid search of POST /search.")] string Q,
    [property: Description("in (the regulatory scope, the default), all (lift it) or watched (only what the watched markets add)."), AllowedValues("in", "all", "watched")] string Footprint = "in",
    [property: Description("One instrument's stable key, or null for every instrument.")] string? Instrument = null,
    [property: Description("A regime term key, or null.")] string? Regime = null,
    [property: Description("Jurisdiction keys, at most LIBRARY_TERM_FILTER_MAX (20); an instrument of any of them, or every jurisdiction when empty or null.")] IReadOnlyList<string>? Jurisdiction = null,
    [property: Description("A duty type key the obligations must have, or null.")] string? DutyType = null,
    [property: Description("Taxonomy terms as dimension:key, at most LIBRARY_TERM_FILTER_MAX (20); an obligation must carry every one.")] IReadOnlyList<string>? Term = null,
    [property: Description("The organisation's tag keys, at most LIBRARY_TERM_FILTER_MAX (20); an obligation must carry every one.")] IReadOnlyList<string>? TenantTag = null,
    [property: Description("The register's answer the obligations must have: applies, not_applicable or under_assessment, or null. Needs register.read."), AllowedValues("applies", "not_applicable", "under_assessment")] string? Applicability = null,
    [property: Description("A compliance status key the obligations must have, or null. Needs register.read.")] string? ComplianceStatus = null,
    [property: Description("The id of the person who must own the obligations, or null. Needs register.read.")] string? Owner = null,
    [property: Description("The key of the team that must own the obligations, or null. Needs register.read.")] string? OwnerTeam = null,
    [property: Description("The date the obligations are read and searched as of, such as 2026-06-30; the organisation's today when null.")] string? AsOf = null,
    [property: Description("How many instruments on the page, 1 to 100, 20 by default.")] int? Limit = null,
    [property: Description("How many instruments to skip, 0 or more, 0 by default.")] int? Offset = null);

[Description("A relation of an instrument to another, from either side.")]
public sealed record InstrumentLineageRef(
    [property: Description("How the two relate, for example implements or amends.")] VocabRef Relation,
    [property: Description("outgoing when this instrument is the relation's subject, incoming when the other is.")] string Direction,
    [property: Description("The other instrument, never the card's own.")] ObligationInstrumentRef Instrument,
    [property: Description("A note on the relation, or empty.")] string Note,
    [property: Description("Where in the subject the relation sits, or empty.")] string FromRef,
    [property: Description("Where in the object it sits, or empty.")] string ToRef);

[Description("The duties the library holds under a linked instrument.")]
public sealed record InstrumentLinkObligationCounts(
    [property: Description("Every duty under it, as GET /obligations with footprint all counts.")] int InLibrary,
    [property: Description("Those inside the organisation's scope, as GET /obligations counts by default.")] int InScope);

[Description("An instrument this one implements or that implements it, read from the official numbers in implementsNote.")]
public sealed record InstrumentLinkRef(
    [property: Description("The linked instrument's id.")] Guid Id,
    [property: Description("Its stable key.")] string Key,
    [property: Description("The name it goes by on screen.")] string ShortName,
    [property: Description("The jurisdiction it is filed under.")] VocabRef Jurisdiction,
    [property: Description("The duties the library holds under it.")] InstrumentLinkObligationCounts ObligationCounts);

[Description("The duties under an instrument.")]
public sealed record InstrumentObligationCounts(
    [property: Description("Every duty under it, as GET /obligations with footprint all counts.")] int InLibrary,
    [property: Description("Those inside the organisation's scope.")] int InScope,
    [property: Description("New duties under a shared instrument still waiting in the review queue.")] int WaitingForReview);

[Description("One instrument as its card reads it: identity, dates, lineage, summary and the duties under it.")]
public sealed record InstrumentDetail(
    [property: Description("The instrument's id.")] Guid Id,
    [property: Description("Its stable key.")] string StableKey,
    [property: Description("The name it goes by on screen, one to three words.")] string ShortName,
    [property: Description("Its full name in the reader's best language, or null.")] LocalizedText? Name,
    [property: Description("Its level.")] VocabRef Level,
    [property: Description("False for guidance a bank complies with or explains.")] bool Binding,
    [property: Description("The jurisdiction it is filed under.")] VocabRef Jurisdiction,
    [property: Description("The authority behind it, or null.")] InstrumentAuthorityRef? Authority,
    [property: Description("Its regime.")] VocabRef Regime,
    [property: Description("Its official reference.")] string OfficialRef,
    [property: Description("Its ELI, or empty.")] string EliUri,
    [property: Description("When it comes into force, or null.")] PartialDate? InForceFrom,
    [property: Description("When it ceases to be in force, or null.")] PartialDate? InForceTo,
    [property: Description("What it implements, as the official numbers say it, or empty.")] string ImplementsNote,
    [property: Description("The public page it was taken from.")] string SourceUrl,
    [property: Description("When a person last re-verified it, or null.")] DateTime? LastVerifiedAt,
    [property: Description("Who did, or null.")] NamedRef? VerifiedBy,
    [property: Description("True for the organisation's own record.")] bool PrivateToUs,
    [property: Description("Its relations to instruments this caller may read, both ways.")] IReadOnlyList<InstrumentLineageRef> Lineage,
    [property: Description("Its plain-language summary in the reader's best language, or null.")] LocalizedText? Summary,
    [property: Description("Every language of its name.")] IReadOnlyList<LocalizedText> NameTranslations,
    [property: Description("Every language of its summary.")] IReadOnlyList<LocalizedText> SummaryTranslations,
    [property: Description("The instruments it implements.")] IReadOnlyList<InstrumentLinkRef> Implements,
    [property: Description("The instruments that implement it.")] IReadOnlyList<InstrumentLinkRef> ImplementedBy,
    [property: Description("The duties under it.")] InstrumentObligationCounts ObligationCounts);

[Description("A duty that cites a provision.")]
public sealed record ProvisionCitedObligation(
    [property: Description("The obligation's id.")] Guid Id,
    [property: Description("Its title in the reader's best language, or null.")] LocalizedText? Title,
    [property: Description("Where in its instrument it sits.")] string RefLabel);

[Description("A version of a provision's verbatim text.")]
public sealed record ProvisionVersionRow(
    [property: Description("The version number, 1 for the first.")] int VersionNumber,
    [property: Description("When it takes effect, or null.")] PartialDate? EffectiveFrom,
    [property: Description("The day before the next version takes effect, derived; null for the last.")] PartialDate? EffectiveTo,
    [property: Description("The transitional note, or empty.")] string TransitionalNote,
    [property: Description("The text picked for the reader's languages, or null when the version holds none.")] LocalizedText? Text,
    [property: Description("Every language the version holds, the original first, then by key.")] IReadOnlyList<LocalizedText> Texts);

[Description("A node of an instrument's provision tree.")]
public sealed record ProvisionNode(
    [property: Description("The provision's id.")] Guid Id,
    [property: Description("Its stable key.")] string StableKey,
    [property: Description("What kind of node it is: chapter, section, article and so on.")] VocabRef Kind,
    [property: Description("How the law numbers it.")] string RefLabel,
    [property: Description("Its heading, or empty.")] string Heading,
    [property: Description("Its place in the tree.")] string Path,
    [property: Description("Its child nodes, in the law's order.")] IReadOnlyList<ProvisionNode> Children,
    [property: Description("Every version of its text.")] IReadOnlyList<ProvisionVersionRow> Versions,
    [property: Description("The version number in force on asOf, or null.")] int? InForceVersion,
    [property: Description("The duties citing it that this caller may read.")] IReadOnlyList<ProvisionCitedObligation> Obligations);

[Description("An issuing authority of the shared library.")]
public sealed record LibraryAuthority(
    [property: Description("The authority's id.")] Guid Id,
    [property: Description("Its key; it never changes.")] string Key,
    [property: Description("Its short name.")] string ShortName,
    [property: Description("Its full name.")] string Name,
    [property: Description("The jurisdiction it belongs to.")] VocabRef Jurisdiction,
    [property: Description("Its web address.")] string Url);

[Description("One citation behind a field of an obligation's version in force.")]
public sealed record LibraryRecordSource(
    [property: Description("The field it backs, for example summary.")] string Field,
    [property: Description("The public page or provision key it came from.")] string Url,
    [property: Description("How the source is named.")] string Label,
    [property: Description("The hash of the page as last read, or null.")] string? ContentHash,
    [property: Description("When the page was last read, or null.")] DateTime? FetchedAt,
    [property: Description("The stored document, or null.")] Guid? DocumentId);

[Description("The citations behind the version of an obligation in force today.")]
public sealed record LibraryRecordSources(
    [property: Description("The obligation's id.")] Guid ObligationId,
    [property: Description("The version the citations belong to.")] int VersionNumber,
    [property: Description("The citations; empty when the record has none at field level.")] IReadOnlyList<LibraryRecordSource> Items);

[Description("A check of an obligation against its source.")]
public sealed record ReverificationBody(
    [property: Description("What the checker found: no_change (the only outcome that moves the stamp), change_found or source_unavailable. At most 64 characters.")] string Outcome,
    [property: Description("What the checker saw, kept with the check and never copied onto the record. At most LIBRARY_REPORT_TEXT_MAX_CHARS (4000) characters.")] string Note = "");

[Description("The check that was filed, and the record's stamp after it.")]
public sealed record VerificationCreated(
    [property: Description("The check's id.")] Guid Id,
    [property: Description("What the checker found.")] string Outcome,
    [property: Description("When the check was filed.")] DateTime VerifiedAt,
    [property: Description("The record's re-verification stamp after the check; unchanged unless the outcome is no_change.")] DateTime? LastVerifiedAt,
    [property: Description("The person the stamp names after the check, or null.")] NamedRef? VerifiedBy);
