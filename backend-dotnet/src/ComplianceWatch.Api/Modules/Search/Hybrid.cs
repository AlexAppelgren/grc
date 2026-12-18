using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace ComplianceWatch.Modules.Search;

public sealed record SearchSettings(
    int QueryMaxChars, int SimilarMaxChars, int QuestionMaxChars, int FeedbackNoteMaxChars, int EmbedBatchSize, int EmbedSweepSeconds,
    int RrfK, int RetrievalDepth, double ConceptScoreFloor, int SnippetChars, int SearchRatePerMinute, int AskRatePerMinute,
    int AskStreamsPerUser, int AskRetrievalDepth, int AskMaxTokens, int RerankerTopK, int OutputMaxChars, string? EvalDir,
    int EmbedDeadlineMs, int VectorScanWidth, int EmbedSweepMaxSeconds, int ExactMaxChunks)
{
    public static SearchSettings Load(IConfiguration c) => new(
        CollabEnv.Int(c, "SEARCH_QUERY_MAX_CHARS", 500, 1, 10_000),
        CollabEnv.Int(c, "SEARCH_SIMILAR_MAX_CHARS", 8000, 1, 100_000),
        CollabEnv.Int(c, "ASK_QUESTION_MAX_CHARS", 2000, 1, 20_000),
        CollabEnv.Int(c, "SEARCH_FEEDBACK_NOTE_MAX_CHARS", 2000, 1, 20_000),
        CollabEnv.Int(c, "SEARCH_EMBED_BATCH_SIZE", 64, 1, 2048),
        CollabEnv.Int(c, "SEARCH_EMBED_SWEEP_INTERVAL_S", 60, 1, 86_400),
        CollabEnv.Int(c, "SEARCH_RRF_K", 60, 1, 1000),
        CollabEnv.Int(c, "SEARCH_RETRIEVAL_DEPTH", 50, 1, 1000),
        CollabEnv.Double(c, "SEARCH_CONCEPT_SCORE_FLOOR", 0.5, 0, 1),
        CollabEnv.Int(c, "SEARCH_SNIPPET_CHARS", 240, 1, 10_000),
        CollabEnv.Int(c, "SEARCH_RATE_PER_USER_PER_MINUTE", 60, 1, 10_000),
        CollabEnv.Int(c, "ASK_RATE_PER_USER_PER_MINUTE", 10, 1, 1000),
        CollabEnv.Int(c, "ASK_STREAMS_PER_USER", 2, 1, 100),
        CollabEnv.Int(c, "ASK_RETRIEVAL_DEPTH", 6, 1, 20),
        CollabEnv.Int(c, "ASK_MAX_TOKENS", 1024, 1, 100_000),
        CollabEnv.Int(c, "RERANKER_TOP_K", 50, 1, 1000),
        CollabEnv.Int(c, "AI_GENERATION_OUTPUT_MAX_CHARS", 20_000, 1, 1_000_000),
        c["SEARCH_EVAL_DIR"] is { Length: > 0 } dir ? dir : null,
        // The query's embedding has this long, its share of the 800 ms a search may take; after it the search reads by keyword.
        CollabEnv.Int(c, "SEARCH_EMBED_DEADLINE_MS", 400, 1, 60_000),
        // How many nearest chunks the vector index hands over before the filters are applied (pgvector's hnsw.ef_search).
        CollabEnv.Int(c, "SEARCH_VECTOR_SCAN_WIDTH", 400, 10, 1000),
        // How long one run of the embedding sweep may go on asking: the worker's other jobs wait while it runs.
        CollabEnv.Int(c, "SEARCH_EMBED_SWEEP_MAX_S", 120, 1, 86_400),
        // The most chunks the inventory's obligation search ranks by their true distance when no filter narrows it
        // (INV-S25): at or below it every match is found; above it the vector index answers, faster and perhaps not whole.
        CollabEnv.Int(c, "SEARCH_EXACT_MAX_CHUNKS", SearchLogic.ExactMaxChunksDefault, 0, 1_000_000));
}

/// <summary>
/// Hybrid search (search/hybrid.py; SRC-01, SRC-02): one SQL statement over the chunk table.
/// Each leg takes its own best SEARCH_RETRIEVAL_DEPTH records, a record's best chunk standing for
/// all of its versions and languages, and the two are fused by reciprocal rank per record. The keyword leg reads the text index and ranks the chunks whose words match. The vector
/// leg reads the nearest chunks from the vector index; when the caller narrows by a filter of its
/// own it ranks every chunk the filter picks instead, because the index hands over the nearest
/// chunks before any filter and a narrow filter could leave none. The regulatory scope is checked
/// last, down each leg's order, since it costs a lookup per chunk. Shared chunks only
/// (private = false). Ties break on stable key, kind, language and start date, never a uuid
/// (SRC-05). One hit per record. The query is the organisation's own text: it reaches text search
/// and the embedder only, never a log. With AI features off it reaches no model (D-07), and when
/// the embedder fails or is slow the search answers by keyword. There is no reranker in this
/// edition, so the fused order stands (the order Django gives with RERANKER_PROVIDER=none).
/// </summary>
public sealed partial class SearchLogic(AppDb db, IEmbedder embedder, RateLimiter limiter, SearchSettings settings, TimeProvider clock, ILogger<SearchLogic> log)
{
    public static readonly IReadOnlyDictionary<string, string> Configs = new Dictionary<string, string>
    {
        ["en"] = "english", ["sv"] = "swedish", ["da"] = "danish", ["nb"] = "norwegian", ["fi"] = "finnish",
        ["et"] = "simple", ["lv"] = "simple", ["lt"] = "lithuanian", ["de"] = "german", ["nl"] = "dutch",
    };

    public static readonly IReadOnlyDictionary<string, string> SourceOfHit = new Dictionary<string, string>
    {
        ["obligation"] = "obligation_version", ["provision"] = "provision_version", ["change"] = "change",
    };

    [GeneratedRegex(@"\w+")]
    private static partial Regex Words();

    public sealed record Row(Guid Id, string SourceType, string Body, DateOnly? ValidFrom, DateOnly? ValidTo, string Metadata, Guid RecordId,
        string Heading, int? VersionNo, string? InstrumentShortName, string? InstrumentOfficialRef, bool ByKeyword, bool ByConcept, double Fused,
        long KeywordFound, long ConceptFound);

    /// <summary>The obligations a search found, best first, and whether they are every match there is.</summary>
    public sealed record ObligationMatches(IReadOnlyList<Guid> Obligations, bool Complete);

    /// <summary>
    /// ExactWhenSmall: with no filter of the caller's own, the vector leg still ranks every chunk by its true distance
    /// when there are at most SEARCH_EXACT_MAX_CHUNKS of them, so a search over few chunks misses none.
    /// </summary>
    private sealed record Options(string[] Configurations, IReadOnlyList<string> Types, SearchFilters Filters, bool Scoped, DateOnly AsOf, int Limit,
        bool Models, bool Standards = true, Guid? EntryId = null, bool ExactWhenSmall = false);

    /// <summary>
    /// What a search found, and how: Exact when the vector leg ranked every chunk the filters pick rather than read the
    /// index's nearest; VectorMissing when the model was asked for the query's vector and gave none in time.
    /// </summary>
    private sealed record Found(List<Row> Rows, bool Exact, bool VectorMissing);

    /// <summary>The most obligations the inventory's search answers with, the routes' page maximum.</summary>
    public const int MatchesMax = 100;

    /// <summary>
    /// The default of SEARCH_EXACT_MAX_CHUNKS. Measured on 2026-12-18 on the development container's PostgreSQL 16 with
    /// pgvector and 1024-dimension vectors, ranking every chunk exactly took 80 ms over 10,664 chunks, 114 ms over 15,664
    /// and 150 ms over 20,664 (7.4 ms a thousand), and 900 ms over 100,664. At 15,000 the exact leg stays near 115 ms,
    /// which leaves the 800 ms of a search room for the query's embedding (SEARCH_EMBED_DEADLINE_MS, 400) and the page.
    /// </summary>
    public const int ExactMaxChunksDefault = 15_000;

    private void Spend(Caller caller) =>
        limiter.Enforce("search", (caller.UserId ?? caller.AgentAccessId ?? caller.AgentId ?? caller.MachineId)?.ToString() ?? "", settings.SearchRatePerMinute, 60,
            "You have searched a lot in the last minute. Wait a moment and search again.");

    private static IReadOnlyList<string> CheckTypes(IReadOnlyList<string>? types)
    {
        foreach (var t in types ?? []) if (!SourceOfHit.ContainsKey(t)) throw Problems.Invalid("types", "validation_error", "A type is obligation, provision or change.");
        return types ?? [];
    }

    private static void CheckLimit(int limit)
    {
        if (limit is < 1 or > 100) throw Problems.Invalid("limit", "validation_error", "limit is 1 to 100.");
    }

    /// <summary>The text search configuration: the asked language, else the organisation's default, else English.</summary>
    public async Task<string> Configuration(string? lang, CancellationToken ct)
    {
        if (lang is not null && !Configs.ContainsKey(lang))
            throw Problems.Of("unknown_key", $"'{lang}' is not a language of the library. GET /languages lists them.");
        lang ??= await db.Organisations.Select(o => o.DefaultLanguage == null ? null : o.DefaultLanguage.Key).SingleOrDefaultAsync(ct);
        return Configs.GetValueOrDefault(lang ?? "", "english");
    }

    /// <summary>Who may search: a person with search.use or a machine with search:read.</summary>
    private static void Authorize(Caller caller)
    {
        if (caller.Kind == CallerKind.Machine)
        {
            if (!caller.HasScope(Permissions.Scopes.SearchRead))
                throw new ProblemException(403, "scope_missing", "This credential does not hold the scope search:read.") { RequiredPermission = Permissions.Scopes.SearchRead };
        }
        else Refuse.Unless(caller, Permissions.SearchUse);
    }

    private void CheckQuery(string? q)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length > settings.QueryMaxChars)
            throw Problems.Invalid("q", "validation_error", $"The query is 1 to {settings.QueryMaxChars} characters.");
    }

    /// <summary>POST /search: a person with search.use or a machine with search:read; an agent access entry stays inside the footprint and its entry's scope.</summary>
    public async Task<SearchResponse> Search(Caller caller, SearchRequest body, CancellationToken ct)
    {
        Authorize(caller);
        CheckQuery(body.Q);
        CheckLimit(body.Limit);
        var filters = body.Filters ?? new SearchFilters();
        if (filters.Footprint is not ("in" or "all" or "watched")) throw Problems.Invalid("filters.footprint", "validation_error", "footprint is in, all or watched.");
        if (filters.Term is { Count: > 20 }) throw Problems.Invalid("filters.term", "validation_error", "At most 20 terms.");
        Spend(caller);
        if (caller.AgentAccessId is not null && filters.Footprint != "in")
            throw Problems.Of("unknown_filter", "An agent access credential searches inside the regulatory scope only, so footprint is in.");
        var org = await db.Organisations.Select(o => new { o.AiEnabled }).SingleAsync(ct);
        var asOf = body.AsOf ?? await Org.Today(db, clock, ct);
        var rows = (await Candidates(body.Q, new Options([await Configuration(body.Lang, ct)], CheckTypes(body.Types), filters, true, asOf, body.Limit,
            org.AiEnabled, EntryId: caller.AgentAccessId), ct)).Rows;
        return new SearchResponse(Best(rows).Take(body.Limit).Select(r => Hit(r, body.Q)).ToList(), asOf);
    }

    /// <summary>POST /search/similar: the agents' nearest-neighbour read, in every language configuration, at today (UTC), with no scope.</summary>
    public async Task<SearchResponse> Similar(Caller caller, SimilarRequest body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.Text) || body.Text.Length > settings.SimilarMaxChars)
            throw Problems.Invalid("text", "validation_error", $"The text is 1 to {settings.SimilarMaxChars} characters.");
        CheckLimit(body.Limit);
        Spend(caller);
        var asOf = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var models = await db.Organisations.Select(o => o.AiEnabled).SingleAsync(ct);
        var rows = (await Candidates(body.Text, new Options(Configs.Values.Distinct().ToArray(), CheckTypes(body.Types), new SearchFilters(Footprint: "all"), false,
            asOf, body.Limit, models), ct)).Rows;
        return new SearchResponse(Best(rows).Take(body.Limit).Select(r => Hit(r, body.Text)).ToList(), asOf);
    }

    /// <summary>
    /// The obligations behind the inventory's search (INV-S25): POST /search over obligations alone, with the same
    /// gate, rate, scope and filters, read as of the date in the organisation's language, at most MatchesMax, best
    /// first. Complete only when nothing can have been left out: the query's vector was there whenever models are on,
    /// the vector leg ranked exactly, neither leg reached SEARCH_RETRIEVAL_DEPTH records, the statement's own row cap
    /// was not reached, and no more than MatchesMax obligations were found. The caller checks its filters first, so a
    /// refused request spends no search and no model call.
    /// </summary>
    public async Task<ObligationMatches> Obligations(Caller caller, string? q, SearchFilters filters, DateOnly asOf, CancellationToken ct)
    {
        Authorize(caller);
        CheckQuery(q);
        Spend(caller);
        var models = await db.Organisations.Select(o => o.AiEnabled).SingleAsync(ct);
        var found = await Candidates(q!, new Options([await Configuration(null, ct)], ["obligation"], filters, true, asOf, MatchesMax, models,
            EntryId: caller.AgentAccessId, ExactWhenSmall: true), ct);
        var best = Best(found.Rows);
        var depth = settings.RetrievalDepth;
        var legsShort = found.Rows.Count == 0 || (found.Rows[0].KeywordFound < depth && found.Rows[0].ConceptFound < depth);
        var complete = !found.VectorMissing && (!models || found.Exact) && legsShort && found.Rows.Count < Wanted(MatchesMax) && best.Count <= MatchesMax;
        return new ObligationMatches(best.Take(MatchesMax).Select(r => r.RecordId).ToList(), complete);
    }

    /// <summary>What Ask may ground an answer in: obligations only, never under a standard (D-81), the reader's own scope, one row each.</summary>
    public async Task<List<Row>> Passages(string question, string configuration, DateOnly asOf, CancellationToken ct) =>
        Best((await Candidates(question, new Options([configuration], ["obligation"], new SearchFilters(), true, asOf, settings.AskRetrievalDepth, true, Standards: false), ct)).Rows)
            .Take(settings.AskRetrievalDepth).ToList();

    private static List<Row> Best(List<Row> rows) => rows.DistinctBy(r => r.RecordId).ToList();

    private const string Metadata = "c.metadata";

    private static string RecordScope =>
        $"COALESCE((SELECT {Scope.OfObligation("o")} FROM obligation o WHERE o.id = ({Metadata}->>'obligation_id')::uuid), " +
        $"(SELECT {Scope.OfInstrument("i")} FROM instrument i WHERE i.id = ({Metadata}->>'instrument_id')::uuid), " +
        $"(SELECT {Scope.OfChange("r")} FROM regulatory_change r WHERE r.id = c.source_id), '{{}}'::uuid[])";

    private sealed record TermKey(Guid Id, string Ref);

    /// <summary>The statement's row cap: every language's chunk of the most hits a reranker or the caller could want.</summary>
    private long Wanted(int limit) => (long)Math.Max(settings.RerankerTopK, limit) * Configs.Count;

    private async Task<Found> Candidates(string text, Options o, CancellationToken ct)
    {
        var args = new List<(string, object?)> { ("q", text), ("asof", o.AsOf), ("depth", (long)settings.RetrievalDepth), ("floor", settings.ConceptScoreFloor), ("k", (double)settings.RrfK) };
        var where = new List<string> { "NOT c.private", "(c.valid_from IS NULL OR c.valid_from <= @asof)", "(c.valid_to IS NULL OR c.valid_to >= @asof)" };
        if (o.Types.Count > 0)
        {
            where.Add("c.source_type = ANY(@types)");
            args.Add(("types", o.Types.Select(t => SourceOfHit[t]).ToArray()));
        }
        var f = o.Filters;
        if (f.Instrument is not null)
        {
            where.Add($"EXISTS (SELECT 1 FROM instrument i WHERE i.id = ({Metadata}->>'instrument_id')::uuid AND i.stable_key = @instrument)");
            args.Add(("instrument", f.Instrument));
        }
        if (f.Jurisdiction is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } j)
        {
            string[] keys = j.ValueKind switch
            {
                JsonValueKind.String => [j.GetString()!],
                JsonValueKind.Array when j.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String) => j.EnumerateArray().Select(e => e.GetString()!).ToArray(),
                _ => throw Problems.Invalid("filters.jurisdiction", "validation_error", "jurisdiction is a key or a list of keys."),
            };
            where.Add($"{Metadata}->>'jurisdiction' = ANY(@jurisdictions)");
            args.Add(("jurisdictions", keys));
        }
        if (f.DutyType is not null)
        {
            where.Add($"{Metadata}->>'duty_type' = @dutytype");
            args.Add(("dutytype", f.DutyType));
        }
        if (f.Binding is { } binding)
        {
            where.Add($"{Metadata}->'binding' = to_jsonb(@binding)");
            args.Add(("binding", binding));
        }
        if (f.Term is { Count: > 0 } terms) where.Add(await TermFilter(terms, args, ct));
        if (!o.Standards)
            where.Add($"NOT EXISTS (SELECT 1 FROM instrument i JOIN instrument_level l ON l.id = i.level_id WHERE i.id = ({Metadata}->>'instrument_id')::uuid AND l.kind = 'standard')");
        // The scope checks cost a lookup per chunk, so each leg runs them last, down its own order, and stops at its depth.
        var scope = new List<string> { "TRUE" };
        if (o.Scoped && f.Footprint == "in")
        {
            scope.Add($"taxonomy_in_footprint({RecordScope})");
            if (o.EntryId is { } entry)
            {
                scope.Add($"taxonomy_entry_admits(@entry, {RecordScope})");
                args.Add(("entry", entry));
            }
        }
        else if (o.Scoped && f.Footprint == "watched")
            scope.Add($"""
                ((c.source_type = 'obligation_version' AND EXISTS (SELECT 1 FROM obligation o WHERE o.id = ({Metadata}->>'obligation_id')::uuid AND {Scope.Filter("watched", "o")}))
                 OR (c.source_type = 'provision_version' AND EXISTS (SELECT 1 FROM instrument i WHERE i.id = ({Metadata}->>'instrument_id')::uuid
                     AND NOT taxonomy_in_footprint({Scope.OfInstrument("i")}) AND taxonomy_in_footprint({Scope.OfInstrument("i", false)}) AND {Scope.ReachesWatched("i.jurisdiction_id")})))
                """);
        var filtered = string.Join(" AND ", where);
        var scoped = string.Join(" AND ", scope);
        // A leg's best @depth records, ranked. The plain filters pick the chunks and order all of them by `value`; a
        // record's best chunk stands for its other versions and languages, so the depth counts records, not chunks. A
        // record's chunks share its scope, so the scope is still checked last, down the order, one record at a time.
        string Leg(string value, string from, string order) => $"""
            SELECT s.id, s.record_key, s.source_type, s.value, row_number() OVER (ORDER BY {order}) AS rank
            FROM (
              SELECT c.id, c.value, c.record_key, c.source_type, c.lang, c.valid_from
              FROM (
                SELECT d.* FROM (
                  SELECT d.*, row_number() OVER (PARTITION BY COALESCE(d.record_key, d.id::text), d.source_type ORDER BY {order}) AS nth
                  FROM (
                    SELECT c.id, c.source_id, c.metadata, {value} AS value, {RecordKey} AS record_key, c.source_type, c.lang, c.valid_from
                    FROM {from}
                  ) d
                ) d
                WHERE d.nth = 1
                ORDER BY {order}
                OFFSET 0
              ) c
              WHERE {scoped}
              ORDER BY {order}
              LIMIT @depth
            ) s
            """;
        const string ties = "record_key, source_type, lang, valid_from";
        // The configurations are this class's constants, never input. Whether the words matched is `@@`, not the
        // rank: `ts_rank` is above nothing for a miss too.
        var query = string.Join(" || ", o.Configurations.Select(cfg => $"websearch_to_tsquery('{cfg}', @q)"));
        var keyword = Leg("ts_rank(c.tsv, q.query)", $"search_chunk c, (SELECT {query} AS query) q WHERE {filtered} AND c.tsv @@ q.query", $"value DESC, {ties}");
        var concept = "SELECT NULL::uuid AS id, NULL::text AS record_key, NULL::text AS source_type, NULL::bigint AS rank WHERE FALSE";
        var exact = false;
        var vector = o.Models ? await QueryVector(text, ct) : null;
        if (vector is not null)
        {
            args.Add(("vec", vector));
            // Ordered by distance alone, the nearest chunks come from the vector index, and every filter is applied
            // to what it hands over. A caller's own filter may leave none of those, so then every chunk it picks is ranked,
            // and so are all of them when there are few enough and the caller asked for that.
            exact = f.Instrument is not null || f.Jurisdiction is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } || f.DutyType is not null
                    || f.Binding is not null || f.Term is { Count: > 0 }
                    || (o.ExactWhenSmall && await db.Query<long>(
                        $"SELECT count(*) AS \"Value\" FROM (SELECT 1 FROM search_chunk c WHERE {filtered} AND c.embedding IS NOT NULL LIMIT @exactmax + 1) n",
                        [.. args, ("exactmax", (long)settings.ExactMaxChunks)]).SingleAsync(ct) <= settings.ExactMaxChunks);
            var nearest = exact
                ? Leg("c.embedding <=> @vec", $"search_chunk c WHERE {filtered} AND c.embedding IS NOT NULL", $"value, {ties}")
                : $"""
                   SELECT s.id, s.record_key, s.source_type, s.value, row_number() OVER (ORDER BY s.value, {ties}) AS rank
                   FROM (
                     SELECT DISTINCT ON (COALESCE(n.record_key, n.id::text), n.source_type) n.*
                     FROM (
                       SELECT c.id, c.embedding <=> @vec AS value, {RecordKey} AS record_key, c.source_type, c.lang, c.valid_from
                       FROM search_chunk c
                       WHERE {filtered} AND {scoped} AND c.embedding IS NOT NULL
                       ORDER BY c.embedding <=> @vec
                       LIMIT @depth
                     ) n
                     ORDER BY COALESCE(n.record_key, n.id::text), n.source_type, n.value, n.lang, n.valid_from
                   ) s
                   """;
            concept = $"SELECT v.id, v.record_key, v.source_type, v.rank FROM ({nearest}) v WHERE 1 - v.value >= @floor";
        }
        args.Add(("wanted", Wanted(o.Limit)));
        var sql = $"""
            WITH keyword AS (
              {keyword}
            ), concept AS (
              {concept}
            ), found AS (
              SELECT COALESCE(k.id, v.id) AS id, k.rank AS keyword_rank, v.rank AS concept_rank
              FROM keyword k FULL JOIN concept v ON v.record_key = k.record_key AND v.source_type = k.source_type
            )
            SELECT c.id AS "Id", c.source_type AS "SourceType", c.body AS "Body", c.valid_from AS "ValidFrom", c.valid_to AS "ValidTo", c.metadata::text AS "Metadata",
                   CASE c.source_type WHEN 'obligation_version' THEN (c.metadata->>'obligation_id')::uuid
                     WHEN 'provision_version' THEN (SELECT pv.provision_id FROM provision_version pv WHERE pv.id = c.source_id) ELSE c.source_id END AS "RecordId",
                   COALESCE((SELECT t.text FROM obligation_title t WHERE t.obligation_id = (c.metadata->>'obligation_id')::uuid AND t.language_id = c.lang LIMIT 1),
                            (SELECT t.text FROM obligation_title t WHERE t.obligation_id = (c.metadata->>'obligation_id')::uuid AND t.is_original LIMIT 1),
                            NULLIF((SELECT p.heading FROM provision p JOIN provision_version pv ON pv.provision_id = p.id WHERE pv.id = c.source_id), ''),
                            c.title) AS "Heading",
                   (SELECT v.version_number FROM obligation_version v WHERE v.id = c.source_id) AS "VersionNo",
                   (SELECT i.short_name FROM instrument i WHERE i.id = (c.metadata->>'instrument_id')::uuid) AS "InstrumentShortName",
                   (SELECT i.official_ref FROM instrument i WHERE i.id = (c.metadata->>'instrument_id')::uuid) AS "InstrumentOfficialRef",
                   f.keyword_rank IS NOT NULL AS "ByKeyword", f.concept_rank IS NOT NULL AS "ByConcept",
                   (COALESCE(1.0 / (@k + f.keyword_rank), 0) + COALESCE(1.0 / (@k + f.concept_rank), 0))::float8 AS "Fused",
                   (SELECT count(*) FROM keyword) AS "KeywordFound", (SELECT count(*) FROM concept) AS "ConceptFound"
            FROM found f JOIN search_chunk c ON c.id = f.id
            ORDER BY "Fused" DESC, {RecordKey}, c.source_type, c.lang, c.valid_from
            LIMIT @wanted
            """;
        // The index's scan width is set for this statement's transaction only.
        var rows = await db.InTransaction(async () =>
        {
            await db.Execute("SELECT set_config('hnsw.ef_search', @width, true)", ct, ("width", Math.Max(settings.VectorScanWidth, settings.RetrievalDepth).ToString(CultureInfo.InvariantCulture)));
            return await db.Query<Row>(sql, args.ToArray()).ToListAsync(ct);
        }, ct);
        return new Found(rows, exact, o.Models && vector is null);
    }

    /// <summary>The record's stable key, the first tie-break (SRC-05).</summary>
    private const string RecordKey = $"""
        (CASE c.source_type
           WHEN 'obligation_version' THEN (SELECT o.stable_key FROM obligation o WHERE o.id = ({Metadata}->>'obligation_id')::uuid)
           WHEN 'provision_version' THEN (SELECT p.stable_key FROM provision p JOIN provision_version pv ON pv.provision_id = p.id WHERE pv.id = c.source_id)
           WHEN 'change' THEN (SELECT r.stable_key FROM regulatory_change r WHERE r.id = c.source_id) END)
        """;

    /// <summary>The query as a vector, or null when the model fails or does not answer inside SEARCH_EMBED_DEADLINE_MS:
    /// the search then answers by keyword instead of failing. Only the kind of failure is logged, never the query.</summary>
    private async Task<Vector?> QueryVector(string text, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(settings.EmbedDeadlineMs);
        try
        {
            return new Vector((await embedder.Embed([text], "RETRIEVAL_QUERY", deadline.Token))[0]);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("search query not embedded, answered by keyword only: {Error}", e.GetType().Name);
            return null;
        }
    }

    /// <summary>The active terms dimension:key, every one required on the record's scope; 422 for a malformed or unknown one.</summary>
    private async Task<string> TermFilter(IReadOnlyList<string> refs, List<(string, object?)> args, CancellationToken ct)
    {
        foreach (var r in refs)
            if (!r.Contains(':')) throw Problems.Invalid("filters.term", "validation_error", $"'{r}' is not a term. Write it as dimension:key, for example service_type:advice.");
        var found = await db.Query<TermKey>(
            """
            SELECT t.id AS "Id", d.key || ':' || t.key AS "Ref" FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id
            WHERE t.active AND d.active AND d.key || ':' || t.key = ANY(@refs)
            """, ("refs", refs.ToArray())).ToListAsync(ct);
        var unknown = refs.Where(r => found.All(f => f.Ref != r)).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Not a term: {string.Join(", ", unknown)}. GET /taxonomy/terms lists the terms of every dimension.");
        args.Add(("terms", found.Select(f => f.Id).ToArray()));
        return $"{RecordScope} @> @terms";
    }

    public static string? InstrumentName(Row r) => r.InstrumentShortName is null ? null : ShortNames.Shown(r.InstrumentShortName, r.InstrumentOfficialRef ?? "");

    private SearchHit Hit(Row r, string query)
    {
        bool? binding = null;
        using (var meta = JsonDocument.Parse(r.Metadata))
            if (meta.RootElement.TryGetProperty("binding", out var b) && b.ValueKind is JsonValueKind.True or JsonValueKind.False) binding = b.GetBoolean();
        return new SearchHit(SourceOfHit.First(p => p.Value == r.SourceType).Key, r.RecordId, r.Heading, Snippet(r.Body, query),
            r.ByKeyword && r.ByConcept ? "both" : r.ByConcept ? "concept" : "keyword", r.Fused, r.VersionNo, InstrumentName(r), binding, r.ValidFrom, r.ValidTo, null);
    }

    /// <summary>The text around the first query word, capped by SEARCH_SNIPPET_CHARS; a concept hit shows the opening.</summary>
    public string Snippet(string body, string query)
    {
        var cap = settings.SnippetChars;
        if (body.Length <= cap) return body;
        var folded = body.ToLowerInvariant();
        var positions = Words().Matches(query.ToLowerInvariant()).Select(m => folded.IndexOf(m.Value, StringComparison.Ordinal)).Where(p => p >= 0).ToList();
        var start = Math.Max((positions.Count > 0 ? positions.Min() : 0) - cap / 4, 0);
        var cut = body.Substring(start, Math.Min(cap, body.Length - start)).Trim();
        return $"{(start > 0 ? "…" : "")}{cut}{(start + cap < body.Length ? "…" : "")}";
    }
}
