using System.ComponentModel.DataAnnotations;
using ComplianceWatch.Platform.Http;
using System.ComponentModel;
using System.Text.Json;
using ComplianceWatch.Modules.Collab;

namespace ComplianceWatch.Modules.Search;

[Description("Filters applied before ranking, so a filter never answers a short page of a long list.")]
public sealed record SearchFilters(
    [property: Description("in (the regulatory scope, the default), all (lift it) or watched (only what the watched markets add)."), AllowedValues("in", "all", "watched")] string Footprint = "in",
    [property: Description("An instrument's stable key, or null.")] string? Instrument = null,
    [property: Description("A jurisdiction key or a list of keys, or null."), PublishedAs(typeof(string), typeof(IReadOnlyList<string>))] JsonElement? Jurisdiction = null,
    [property: Description("A duty type key, or null.")] string? DutyType = null,
    [property: Description("Binding rules only (true) or guidance only (false), or null for both.")] bool? Binding = null,
    [property: Description("Taxonomy terms as dimension:key, at most 20; a record must carry every one.")] IReadOnlyList<string> Term = null!);

[Description("A search of the shared library.")]
public sealed record SearchRequest(
    [property: Description("What to look for, 1 to SEARCH_QUERY_MAX_CHARS (500) characters: an identifier or a phrase.")] string Q,
    [property: Description("The kinds to search: obligation, provision or change; all when empty."), AllowedValues("obligation", "provision", "change"), Component("SearchHitType")] IReadOnlyList<string> Types = null!,
    [property: Description("Filters, or null.")] SearchFilters? Filters = null,
    [property: Description("The language the query is read in, a content language key; the organisation's default language when null.")] string? Lang = null,
    [property: Description("The date the library is read as of; today when null.")] DateOnly? AsOf = null,
    [property: Description("How many hits, 1 to 100, 20 by default.")] int Limit = 20);

[Description("A piece of text to find the nearest library records to.")]
public sealed record SimilarRequest(
    [property: Description("The text, 1 to SEARCH_SIMILAR_MAX_CHARS (8000) characters. Untrusted, never stored.")] string Text,
    [property: Description("The kinds to search: obligation, provision or change; all when empty."), AllowedValues("obligation", "provision", "change"), Component("SearchHitType")] IReadOnlyList<string> Types = null!,
    [property: Description("How many hits, 1 to 100, 20 by default.")] int Limit = 20);

[Description("One record found.")]
public sealed record SearchHit(
    [property: Description("obligation, provision or change."), AllowedValues("obligation", "provision", "change"), Component("SearchHitType")] string Type,
    [property: Description("The record's id: what opens when the hit is clicked.")] Guid Id,
    [property: Description("The record's heading in the language searched.")] string Title,
    [property: Description("The text around the match, at most SEARCH_SNIPPET_CHARS (240) characters and the ellipses.")] string Snippet,
    [property: Description("keyword, concept or both: which leg found it."), AllowedValues("keyword", "concept", "both"), Component("SearchMatchKind")] string MatchKind,
    [property: Description("The fused reciprocal-rank score, higher is better.")] double Score,
    [property: Description("The obligation version found, or null.")] int? VersionNo = null,
    [property: Description("The instrument's short name, or null.")] string? InstrumentShortName = null,
    [property: Description("Whether the instrument binds, or null.")] bool? Binding = null,
    [property: Description("The first day the text applies, or null.")] DateOnly? ValidFrom = null,
    [property: Description("The last day the text applies, or null.")] DateOnly? ValidTo = null,
    [property: Description("Always null here; the change page shows the urgency.")] VocabRef? Urgency = null);

[Description("One ranked page of hits, best first.")]
public sealed record SearchResponse(
    [property: Description("The hits.")] IReadOnlyList<SearchHit> Items,
    [property: Description("The date the library was read as of.")] DateOnly AsOf);

[Description("A question for Ask.")]
public sealed record AskRequest(
    [property: Description("The question, 1 to ASK_QUESTION_MAX_CHARS (2000) characters. Reaches the model, never a log.")] string Question,
    [property: Description("The language the question is read in, or null for the organisation's default.")] string? Lang = null,
    [property: Description("The date the library is read as of; today when null.")] DateOnly? AsOf = null);

[Description("One sentence of an answer with the passages it rests on.")]
public sealed record AnswerStatement(
    [property: Description("The sentence, citations removed.")] string Text,
    [property: Description("The citations it rests on, by their index in the answer's citations.")] IReadOnlyList<int> CitationIndexes,
    [property: Description("A registered change that will move a cited obligation after the as-of date, or null.")] Guid? PendingChangeId = null,
    [property: Description("That change's title, or null.")] string? PendingChangeLabel = null,
    [property: Description("When it takes effect, or null.")] DateOnly? PendingChangeInForceOn = null,
    [property: Description("day, month, quarter or year, or null."), AllowedValues("day", "month", "quarter", "year")] string? PendingChangeInForceOnPrecision = null);

[Description("One passage an answer cites.")]
public sealed record AnswerCitation(
    [property: Description("The number the statements use, from 1.")] int Index,
    [property: Description("The obligation.")] Guid ObligationId,
    [property: Description("The version cited.")] int VersionNo,
    [property: Description("The instrument's short name.")] string InstrumentShortName,
    [property: Description("The obligation's reference label.")] string RefLabel,
    [property: Description("Always null: answers cite obligations.")] Guid? ProvisionId = null);

[Description("An answer, labelled AI output until a person confirms it.")]
public sealed record Answer(
    [property: Description("The answer's id, also its row in the AI log.")] Guid Id,
    [property: Description("The question as asked.")] string Question,
    [property: Description("The date the library was read as of.")] DateOnly AsOf,
    [property: Description("The cited sentences.")] IReadOnlyList<AnswerStatement> Statements,
    [property: Description("The passages cited.")] IReadOnlyList<AnswerCitation> Citations,
    [property: Description("True when nothing could be said with a citation.")] bool NoAnswer,
    [property: Description("The model that wrote it, or empty when none was asked.")] string Model,
    [property: Description("Always true: written by a model.")] bool AiGenerated,
    [property: Description("When it was asked.")] DateTime CreatedAt);

[Description("First event: the answer's id, before the model is asked.")]
public sealed record AskStartEvent([property: Description("The answer's id.")] Guid Id,
    [property: Description("Always start."), AllowedValues("start")] string Event = "start");

[Description("One cited sentence as the model writes it.")]
public sealed record AskStatementEvent([property: Description("The sentence.")] AnswerStatement Statement,
    [property: Description("Always statement."), AllowedValues("statement")] string Event = "statement");

[Description("The whole answer, last.")]
public sealed record AskAnswerEvent(
    [property: Description("The answer.")] Answer Answer,
    [property: Description("How the model stopped, or null.")] string? StopReason = null,
    [property: Description("Always answer."), AllowedValues("answer")] string Event = "answer");

[Description("The stream failed after it began.")]
public sealed record AskProblemEvent(
    [property: Description("model_unavailable.")] string Code,
    [property: Description("What to do.")] string Detail,
    [property: Description("Always problem."), AllowedValues("problem")] string Event = "problem");

[Description("A reader's verdict on their own answer.")]
public sealed record AnswerFeedbackBody(
    [property: Description("helpful or wrong."), AllowedValues("helpful", "wrong"), Component("AnswerFeedbackKind")] string Feedback,
    [property: Description("Why, at most SEARCH_FEEDBACK_NOTE_MAX_CHARS (2000) characters. Stays on the answer, never in the audit trail.")] string Note = "");

[Description("A question of the search evaluation set.")]
public sealed record EvalQuestionOut(
    [property: Description("Its id.")] Guid Id,
    [property: Description("Its key, for good.")] string Key,
    [property: Description("Its language key.")] string Lang,
    [property: Description("The question.")] string Question,
    [property: Description("The stable keys a good answer returns.")] IReadOnlyList<string> Expected,
    [property: Description("keyword, concept or both."), AllowedValues("keyword", "concept", "both"), Component("SearchMatchKind")] string MatchKind,
    [property: Description("The as-of date, or null.")] DateOnly? AsOf,
    [property: Description("search or ask."), AllowedValues("search", "ask"), Component("EvalVia")] string Via,
    [property: Description("Notes.")] string Notes,
    [property: Description("Whether it is scored.")] bool Active,
    [property: Description("Whether the gate that built this deployment scores it.")] bool InGate);

[Description("One page of the evaluation set.")]
public sealed record EvalQuestionPage(
    [property: Description("The questions, by key.")] IReadOnlyList<EvalQuestionOut> Items,
    [property: Description("How many there are, 0 or more.")] int Total);

[Description("A new evaluation question.")]
public sealed record EvalQuestionInput(
    [property: Description("Its key, 1 to 40 characters of a-z, 0-9 and hyphens, starting with a letter or digit.")] string Key,
    [property: Description("A content language key.")] string Lang,
    [property: Description("The question, 1 to 500 characters.")] string Question,
    [property: Description("keyword, concept or both."), AllowedValues("keyword", "concept", "both"), Component("SearchMatchKind")] string MatchKind,
    [property: Description("The stable keys a good answer returns, at most 100.")] IReadOnlyList<string> Expected = null!,
    [property: Description("The as-of date, or null.")] DateOnly? AsOf = null,
    [property: Description("search (default) or ask."), AllowedValues("search", "ask"), Component("EvalVia")] string Via = "search",
    [property: Description("Notes, at most 2000 characters.")] string Notes = "");

[Description("One scored question of a run.")]
public sealed record EvalQuestionResult(
    [property: Description("The question's key.")] string QuestionKey,
    [property: Description("What came back, stable keys.")] IReadOnlyList<string> Returned,
    [property: Description("Recall at 10, 0 to 1.")] double RecallAt10,
    [property: Description("Reciprocal rank, 0 to 1.")] double Mrr);

[Description("A pair of scores.")]
public sealed record EvalScores(
    [property: Description("Recall at 10, 0 to 1.")] double RecallAt10,
    [property: Description("Mean reciprocal rank, 0 to 1.")] double Mrr);

[Description("A run's scores overall and by slice.")]
public sealed record EvalRunMetrics(
    [property: Description("Over every question.")] EvalScores Overall,
    [property: Description("By language key.")] IReadOnlyDictionary<string, EvalScores> PerLanguage,
    [property: Description("By match kind.")] IReadOnlyDictionary<string, EvalScores> PerMatchKind);

[Description("What a run scored with.")]
public sealed record EvalRunConfig(
    [property: Description("The retriever's name.")] string Retriever,
    [property: Description("Whether it ran on mock adapters.")] bool IsMock,
    [property: Description("How many questions, 0 or more.")] int Questions);

[Description("A recorded evaluation run.")]
public sealed record EvalRunOut(
    [property: Description("Its id.")] Guid Id,
    [property: Description("When it ran.")] DateTime RunAt,
    [property: Description("What it ran with.")] EvalRunConfig Config,
    [property: Description("Its scores.")] EvalRunMetrics Metrics,
    [property: Description("Per question.")] IReadOnlyList<EvalQuestionResult> Results);

[Description("One page of runs, newest first.")]
public sealed record EvalRunPage(
    [property: Description("The runs.")] IReadOnlyList<EvalRunOut> Items,
    [property: Description("How many there are, 0 or more.")] int Total);

[Description("The retrieval track of the gate's baseline in this build; a score nobody recorded is null, never zero.")]
public sealed record EvalBaselineOut(
    [property: Description("Whether the retrieval track was recorded.")] bool Recorded,
    [property: Description("When, or null.")] DateTime? RecordedAt,
    [property: Description("Recall at 10, or null.")] double? RecallAt10,
    [property: Description("Mean reciprocal rank, or null.")] double? Mrr);
