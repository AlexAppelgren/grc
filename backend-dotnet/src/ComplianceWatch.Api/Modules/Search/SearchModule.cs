using System.Text.Json;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Search;

/// <summary>
/// The search evaluation set's console routes (search/eval_sets.py; SRC-05). The gate itself
/// (search_eval.py) is tooling outside this service: its question file and baseline are read
/// from SEARCH_EVAL_DIR when set; without them inGate is false and the baseline reads not
/// recorded, never zero. Writes go through the evaluation door.
/// </summary>
public sealed partial class EvalLogic(AppDb db, Caller caller, Auditor auditor, SearchSettings settings)
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
    private static partial Regex KeyShape();

    private static readonly string[] MatchKinds = ["keyword", "concept", "both"];

    private HashSet<string> KeysInGate()
    {
        var file = settings.EvalDir is null ? null : Path.Combine(settings.EvalDir, "retrieval.jsonl");
        if (file is null || !File.Exists(file)) return [];
        return File.ReadAllLines(file).Where(l => l.Trim().Length > 0 && !l.StartsWith('#'))
            .Select(l => JsonElement.Parse(l).GetProperty("id").GetString()!).ToHashSet();
    }

    private static EvalQuestionOut Out(EvalQuestion q, HashSet<string> gate) =>
        new(q.Id, q.Key, q.Lang, q.Question, q.Expected, q.MatchKind, q.AsOf, q.Via, q.Notes, q.Active, gate.Contains(q.Key));

    public async Task<EvalQuestionPage> Questions((int Limit, int Offset) page, CancellationToken ct)
    {
        var gate = KeysInGate();
        var rows = await db.EvalQuestions.OrderBy(q => q.Key).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        return new EvalQuestionPage(rows.Select(q => Out(q, gate)).ToList(), await db.EvalQuestions.CountAsync(ct));
    }

    public async Task<EvalQuestionOut> Create(EvalQuestionInput body, CancellationToken ct)
    {
        if (body.Key.Length is < 1 or > 40 || !KeyShape().IsMatch(body.Key)) throw Problems.Invalid("key", "validation_error", "A key is 1 to 40 characters of a-z, 0-9 and hyphens.");
        if (body.Question.Trim().Length == 0 || body.Question.Length > 500) throw Problems.Invalid("question", "validation_error", "The question is 1 to 500 characters.");
        if (!MatchKinds.Contains(body.MatchKind)) throw Problems.Invalid("matchKind", "validation_error", "matchKind is keyword, concept or both.");
        if (body.Via is not ("search" or "ask")) throw Problems.Invalid("via", "validation_error", "via is search or ask.");
        if (body.Expected is { Count: > 100 } || body.Notes.Length > 2000) throw Problems.Invalid("expected", "validation_error", "At most 100 expected keys and 2000 characters of notes.");
        if (!await db.Languages.AnyAsync(l => l.Key == body.Lang, ct))
            throw Problems.Of("unknown_key", $"There is no content language '{body.Lang}'. Use a key from GET /reference/languages.");
        if (await db.EvalQuestions.AnyAsync(q => q.Key == body.Key, ct))
            throw Problems.Of("duplicate_key", $"The evaluation set already has a question '{body.Key}'. A key names one question for good; choose another.");
        var question = new EvalQuestion
        {
            Id = Guid.CreateVersion7(), Key = body.Key, Lang = body.Lang, Question = body.Question, Expected = [.. body.Expected ?? []], MatchKind = body.MatchKind,
            AsOf = body.AsOf, Via = body.Via, Notes = body.Notes, Active = true,
        };
        await Door.Through(db, "eval", async () =>
        {
            db.EvalQuestions.Add(question);
            return await db.SaveChangesAsync(ct);
        }, ct);
        await auditor.Record(new AuditEntry("eval_question.created", "eval_question", question.Id, question.Key,
            $"{caller.Label} added a question to the search evaluation set.",
            After: new Dictionary<string, object> { ["key"] = question.Key, ["lang"] = body.Lang, ["match_kind"] = question.MatchKind, ["expected"] = question.Expected.Count }), ct);
        return Out(question, KeysInGate());
    }

    public async Task<EvalRunPage> Runs((int Limit, int Offset) page, CancellationToken ct)
    {
        var rows = await db.EvalRuns.OrderByDescending(r => r.RunAt).ThenBy(r => r.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        return new EvalRunPage(rows.Select(r => new EvalRunOut(r.Id, r.RunAt, JsonSerializer.Deserialize<EvalRunConfig>(r.Config, json)!,
            JsonSerializer.Deserialize<EvalRunMetrics>(r.Metrics, json)!, JsonSerializer.Deserialize<List<EvalQuestionResult>>(r.Results, json)!)).ToList(),
            await db.EvalRuns.CountAsync(ct));
    }

    public EvalBaselineOut Baseline()
    {
        var file = settings.EvalDir is null ? null : Path.Combine(settings.EvalDir, "baseline.json");
        if (file is null || !File.Exists(file)) return new EvalBaselineOut(false, null, null, null);
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var track = doc.RootElement.GetProperty("tracks").GetProperty("retrieval");
        var metrics = doc.RootElement.GetProperty("metrics");
        static double? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : null;
        return new EvalBaselineOut(track.GetProperty("recorded").GetBoolean(),
            track.GetProperty("recorded_at") is { ValueKind: JsonValueKind.String } at ? at.GetDateTime() : null,
            Number(metrics.GetProperty("retrieval_recall_at_10")), Number(metrics.GetProperty("retrieval_mrr")));
    }
}

public sealed class SearchModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => SearchSettings.Load(sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton<AskSlots>();
        services.AddSingleton<RateLimiter>();
        services.AddScoped<SearchLogic>();
        services.AddScoped<AskLogic>();
        services.AddScoped<SearchIndex>();
        services.AddScoped<Proposals.IProposalIndex>(sp => sp.GetRequiredService<SearchIndex>());
        services.AddScoped<EvalLogic>();
        services.AddScoped<IOutboxHandler, IndexHandler>();
        services.AddScoped<IScheduledJob, EmbedSweep>();
    }

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var group = api.MapGroup("").WithTags("Search");

        group.MapPost("/search", (SearchRequest body, Caller caller, SearchLogic logic, CancellationToken ct) => logic.Search(caller, body, ct))
            .Ungated(UngatedReason.InLogic)
            .WithName("search")
            .WithSummary("Find an obligation, a provision or a change in the shared library")
            .WithDescription("One ranked page of library records, best first, found by their words and by meaning, as they stood on `asOf`. A person needs `search.use`, a machine the `search:read` scope; an agent access entry finds only what its footprint and entry scope admit. The regulatory scope and every filter apply before ranking. With AI features off the query reaches no model and every hit is a keyword match. `q` at most SEARCH_QUERY_MAX_CHARS (500), `limit` 1 to 100 (20 by default); at most SEARCH_RATE_PER_USER_PER_MINUTE (60) a minute. A read: no audit row. Errors: `rate_limited` (429), `unknown_key` (422) for a language or term that is not one, `validation_error` (422), `unknown_filter` (422) when an agent access credential lifts the scope, `permission_denied` or `scope_missing` (403).");

        group.MapPost("/search/similar", (SimilarRequest body, Caller caller, SearchLogic logic, CancellationToken ct) => logic.Similar(caller, body, ct))
            .RequireScope(Permissions.Scopes.SearchRead)
            .WithName("findSimilar")
            .WithSummary("Find the library records nearest a piece of text")
            .WithDescription("The agents' read: the shared library records nearest the text, read in every content language at today, with no organisation scope and nothing of the organisation's own. A machine with `search:read` only. `text` at most SEARCH_SIMILAR_MAX_CHARS (8000), untrusted and never stored; `limit` 1 to 100. Errors: `rate_limited` (429), `validation_error` (422), `unauthenticated` (401), `scope_missing` (403).");

        group.MapPost("/ask", (AskRequest body, Caller caller, AskLogic logic, CancellationToken ct) => logic.Ask(caller, body, ct))
            .RequirePermission(Permissions.SearchUse)
            .Produces<AskStartEvent>(200, "text/event-stream")
            .AddOpenApiOperationTransformer(async (operation, context, ct) =>
            {
                // The stream sends four kinds of event and the contract names each, with the answer's parts as components of their own.
                async Task<OpenApiSchema> Add(Type type)
                {
                    var schema = await context.GetOrCreateSchemaAsync(type, null, ct);
                    context.Document!.AddComponent(type.Name, schema);
                    return schema;
                }
                IOpenApiSchema Ref<T>() => new OpenApiSchemaReference(typeof(T).Name, context.Document);
                var answer = await Add(typeof(Answer));
                await Add(typeof(AnswerStatement));
                await Add(typeof(AnswerCitation));
                ((OpenApiSchema)answer.Properties!["statements"]).Items = Ref<AnswerStatement>();
                ((OpenApiSchema)answer.Properties!["citations"]).Items = Ref<AnswerCitation>();
                (await Add(typeof(AskStatementEvent))).Properties!["statement"] = Ref<AnswerStatement>();
                (await Add(typeof(AskAnswerEvent))).Properties!["answer"] = Ref<Answer>();
                await Add(typeof(AskStartEvent));
                await Add(typeof(AskProblemEvent));
                operation.Responses!["200"].Content!["text/event-stream"] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchema { OneOf = [Ref<AskStartEvent>(), Ref<AskStatementEvent>(), Ref<AskAnswerEvent>(), Ref<AskProblemEvent>()] },
                };
            })
            .WithName("ask")
            .WithSummary("Ask a question and get an answer cited to the shared library")
            .WithDescription("Streams server-sent events, one `data:` line of JSON each: `start` with the answer's id before the model is asked, a `statement` per sentence that cites a passage, then `answer` (labelled AI-generated) or `problem` (`model_unavailable`). Only obligations inside the regulatory scope are cited, never one under a standard; a question no passage answers gets `noAnswer` without a model call. Every model call is logged. `question` at most ASK_QUESTION_MAX_CHARS (2000). Errors before the stream opens: `feature_off` (403) with AI features off, `rate_limited` (429) past ASK_RATE_PER_USER_PER_MINUTE (10) or ASK_STREAMS_PER_USER (2) open streams, `unknown_key` (422) for a language, `validation_error` (422), `permission_denied` (403).");

        group.MapPost("/answers/{answer_id:guid}/feedback", async ([FromRoute(Name = "answer_id")] Guid answerId, AnswerFeedbackBody body, Caller caller, AskLogic logic, CancellationToken ct) =>
            {
                await logic.Rate(caller, answerId, body, ct);
                return TypedResults.NoContent();
            })
            .RequirePermission(Permissions.SearchUse)
            .WithName("rateAnswer")
            .WithSummary("Say whether an answer helped")
            .WithDescription("Marks the caller's own answer helpful or wrong, with an optional note of at most SEARCH_FEEDBACK_NOTE_MAX_CHARS (2000) that stays on the answer and never reaches the audit trail. The same verdict again writes nothing. Errors: `not_found` (404) for an answer the caller was not given, `validation_error` (422), `permission_denied` or `read_only_credential` (403).");

        group.MapGet("/eval/questions", (int? limit, int? offset, EvalLogic logic, Settings settings, CancellationToken ct) => logic.Questions(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.EvalManage)
            .WithName("listEvalQuestions")
            .WithSummary("List the search evaluation set")
            .WithDescription("One page of the evaluation questions by key, retired ones included, each saying whether the gate that built this deployment scores it. `limit` 20 by default and 100 at most. Errors: `permission_denied` (403), `validation_error` (422).");

        group.MapPost("/eval/questions", async (EvalQuestionInput body, EvalLogic logic, CancellationToken ct) => TypedResults.Created((string?)null, await logic.Create(body, ct)))
            .RequirePermission(Permissions.EvalManage)
            .WithName("createEvalQuestion")
            .WithSummary("Add a question to the search evaluation set")
            .WithDescription("Adds one labelled question and its audit row. The gate scores it once it is in the shipped question file. Errors: `duplicate_key` (409) for a key already used, `unknown_key` (422) for a language that is not one, `validation_error` (422), `permission_denied` (403).");

        group.MapGet("/eval/runs", (int? limit, int? offset, EvalLogic logic, Settings settings, CancellationToken ct) => logic.Runs(Paging.Validate(settings, limit, offset), ct))
            .RequirePermission(Permissions.EvalManage)
            .WithName("listEvalRuns")
            .WithSummary("List recorded evaluation runs")
            .WithDescription("One page of recorded runs, newest first, with their scores overall, per language, per match kind and per question. `limit` 20 by default and 100 at most. Errors: `permission_denied` (403), `validation_error` (422).");

        group.MapGet("/eval/baseline", (EvalLogic logic) => logic.Baseline())
            .RequirePermission(Permissions.EvalManage)
            .WithName("getEvalBaseline")
            .WithSummary("Read the retrieval baseline")
            .WithDescription("The retrieval track of the gate's baseline in this build: recall at 10 and MRR, null while nobody recorded them, never zero. Errors: `permission_denied` (403).");
    }
}
