using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Agents;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>What one model call asks about a record: the languages its title and its summary lack.</summary>
internal sealed record TranslationAsk(RecordTexts Record, IReadOnlyList<string> Titles, IReadOnlyList<string> Summaries)
{
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The originals and the languages wanted, as one JSON document, so no text can pose as an
    /// instruction outside its own string.</summary>
    public string Prompt
    {
        get
        {
            var asked = new JsonObject();
            if (Titles.Count > 0) asked["title"] = Part(Record.TitleOriginal, Record.Titles[Record.TitleOriginal], Titles);
            if (Summaries.Count > 0) asked["summary"] = Part(Record.SummaryOriginal, Record.Summaries[Record.SummaryOriginal], Summaries);
            return asked.ToJsonString(Written);
        }
    }

    private static JsonObject Part(string language, string text, IReadOnlyList<string> into) =>
        new() { ["language"] = language, ["text"] = text, ["translateInto"] = new JsonArray([.. into.Select(l => (JsonNode)l)]) };

    /// <summary>The call's content hash, as the AI output log stores it. Also the retry key.</summary>
    public string Hash(string system) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{system}\n\n{Prompt}")));
}

/// <summary>
/// The library's machine translations, filed through the proposal door (INV-05, I18N-01, D-129).
///
/// A model is asked, once per record, for a shared instrument's or obligation's title and summary
/// in every live content language it lacks. The answer is filed as one `new_translations`
/// proposal of the platform agent `library-translator`. A person approves it, and the rows stay
/// machine-made, the original authoritative.
///
/// The answer is untrusted: one JSON object, exactly the languages asked, no blank text, at most
/// LIBRARY_TRANSLATION_TEXT_MAX_CHARS, or nothing is filed. Then the proposal door checks it, the
/// injection screen included.
///
/// A record is asked once in the same words: skipped while a proposal is open or a call with the
/// same prompt hash was made. A failed call is retried until LIBRARY_TRANSLATION_MAX_FAILURES.
/// A per-record advisory lock keeps two runs apart. Every call is logged in ai_generation, the
/// failed ones too. It opens its own transactions and must be called outside one.
/// </summary>
internal sealed class LibraryTranslator(
    AppDb db, ProposalChecks checks, ProposalLogic logic, AgentsCore core, RunReports reports, ILlm llm,
    ProposalsSettings settings, AgentsSettings agents, Settings platform, TimeProvider clock, ILogger<LibraryTranslator> log)
{
    public const string AgentKey = "library-translator";
    public const string Purpose = "translation";
    public const string Filed = "filed", Refused = "refused", Failed = "failed", Skipped = "skipped";
    public const string NotAnswered = "The model did not answer; the record is asked again on a later run, up to the failure limit.";

    /// <summary>The model name the mock adapter reports (Platform/Adapters).</summary>
    private const string MockModel = "mock-llm";

    /// <summary>Who opens the runs: the schedule.</summary>
    public static readonly Actor RunActor = Actor.System("library_translator");

    private sealed record Asking(Agent Agent, AgentsCore.Pinned Pinned, string Template, string System);

    /// <summary>The agent, the version a run would open with and that version's own prompt file. 409 when every version is retired.</summary>
    private async Task<Asking> Agent(CancellationToken ct)
    {
        var agent = await db.Agents.SingleAsync(a => a.Key == AgentKey && a.Scope == "platform", ct);
        var pinned = await core.Pin(agent, ct);
        var system = await File.ReadAllTextAsync(Path.Combine(agents.DefinitionsDir, AgentKey, $"v{pinned.VersionNo}", "prompt.md"), Encoding.UTF8, ct);
        return new Asking(agent, pinned, $"{AgentKey}/v{pinned.VersionNo}", system);
    }

    /// <summary>What `record` lacks among the `live` content languages, or null when nothing: a text with
    /// no original has nothing to be translated from.</summary>
    public static TranslationAsk? Asked(RecordTexts record, IReadOnlySet<string> live)
    {
        string[] Missing(Dictionary<string, string> held, string original) =>
            original.Length == 0 ? [] : [.. live.Where(l => !held.ContainsKey(l)).Order(StringComparer.Ordinal)];
        var (titles, summaries) = (Missing(record.Titles, record.TitleOriginal), Missing(record.Summaries, record.SummaryOriginal));
        return titles.Length > 0 || summaries.Length > 0 ? new TranslationAsk(record, titles, summaries) : null;
    }

    private sealed class OpenRow
    {
        public string? Target { get; set; }
        public string? Key { get; set; }
    }

    private sealed record Settled(HashSet<(string, string)> Open, HashSet<(Guid?, string)> Made)
    {
        public bool Due(TranslationAsk? ask, string system) =>
            ask is not null && !Open.Contains((ask.Record.Target, ask.Record.Key)) && !Made.Contains((ask.Record.Id, ask.Hash(system)));
    }

    /// <summary>The records a translation proposal is open for, and each record's settled calls of this prompt
    /// by content hash. An answered call settles its question. A failed one only once the failure limit share
    /// it, so a failing question is not asked forever. The mock's answers settle nothing once a real model is
    /// configured, so a library asked about without one is asked again when one arrives. A call settles the
    /// record it was about: another record in the same words is still asked about.</summary>
    private async Task<Settled> WhatIsSettled(string template, CancellationToken ct)
    {
        var open = await db.Database.SqlQuery<OpenRow>($"""
            SELECT payload ->> 'target' AS "Target", payload ->> 'key' AS "Key"
            FROM proposal WHERE status = 'open' AND kind = {Kinds.NewTranslations}
            """).ToListAsync(ct);
        var calls = db.AiGenerations.Where(g => g.Purpose == Purpose && g.PromptTemplate == template);
        if (!platform.MockAdapters) calls = calls.Where(g => g.Model != MockModel);
        var answered = await calls.Where(g => g.StopReason != "failed").Select(g => new { g.SubjectId, g.PromptHash }).Distinct().ToListAsync(ct);
        var givenUp = await calls.Where(g => g.StopReason == "failed").GroupBy(g => new { g.SubjectId, g.PromptHash })
            .Where(g => g.Count() >= settings.TranslationMaxFailures).Select(g => g.Key).ToListAsync(ct);
        return new Settled([.. open.Select(r => (r.Target ?? "", r.Key ?? ""))], [.. answered.Concat(givenUp).Select(g => (g.SubjectId, g.PromptHash))]);
    }

    /// <summary>The records, at most `limit`, that lack a live content language, have no translation proposal
    /// open and were never asked about in the same words, instruments first.</summary>
    public async Task<List<(string Target, Guid Id)>> Due(int limit, CancellationToken ct)
    {
        Asking asking;
        try { asking = await Agent(ct); }
        catch (ProblemException) { return []; }
        var live = await checks.KnownLanguages(ct);
        var settled = await WhatIsSettled(asking.Template, ct);
        return [.. (await checks.TranslatableRecords(null, null, null, ct))
            .Where(record => settled.Due(Asked(record, live), asking.System)).Take(limit).Select(record => (record.Target, record.Id))];
    }

    /// <summary>The model's answer as the translated titles and summaries, read strictly: one JSON object
    /// holding `titles` and `summaries` and nothing else, or 422 `invalid_answer`.</summary>
    public (Dictionary<string, string> Titles, Dictionary<string, string> Summaries) Parsed(string text, TranslationAsk ask)
    {
        JsonDocument answer;
        try { answer = JsonDocument.Parse(text); }
        catch (JsonException) { throw Problems.Of("invalid_answer", "The answer is not one JSON object."); }
        using (answer)
        {
            var root = answer.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2
                || !root.TryGetProperty("titles", out var titles) || !root.TryGetProperty("summaries", out var summaries))
                throw Problems.Of("invalid_answer", "The answer holds something other than titles and summaries.");
            return (Exact(titles, ask.Titles, "titles"), Exact(summaries, ask.Summaries, "summaries"));
        }
    }

    /// <summary>One part of the answer: exactly the languages asked, each a text that is not blank and not longer than the cap.</summary>
    private Dictionary<string, string> Exact(JsonElement part, IReadOnlyList<string> languages, string what)
    {
        if (part.ValueKind != JsonValueKind.Object) throw Problems.Of("invalid_answer", $"The answer's {what} are not exactly the languages asked for.");
        var given = part.EnumerateObject().ToList();
        if (given.Count != languages.Count || given.Any(p => !languages.Contains(p.Name) || p.Value.ValueKind != JsonValueKind.String)
            || given.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != given.Count)
            throw Problems.Of("invalid_answer", $"The answer's {what} are not exactly the languages asked for.");
        var cleaned = given.ToDictionary(p => p.Name, p => p.Value.GetString()!.Trim());
        if (cleaned.Values.Any(t => t.Length == 0 || t.Length > settings.TranslationTextMaxChars))
            throw Problems.Of("invalid_answer", $"An answer's {what} is blank or too long.");
        return cleaned;
    }

    /// <summary>
    /// Ask for one record's missing translations and file them, and say what happened: `filed`,
    /// `refused` (the answer was not usable, or the door refused it), `failed` (the model did not
    /// answer), or `skipped` (another run holds the record, it is not a shared record in force,
    /// it is not due, or the agent has spent its monthly budget).
    /// </summary>
    public async Task<string> Translate(string target, Guid id, CancellationToken ct)
    {
        // A session lock, so it is held across the transactions below: the connection stays open until it is released.
        var name = $"library-translation:{target}:{id}";
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock(hashtext({name})) AS \"Value\"").SingleAsync(ct)) return Skipped;
            try { return await Held(target, id, ct); }
            finally { await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock(hashtext({name}))", CancellationToken.None); }
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private async Task<string> Held(string target, Guid id, CancellationToken ct)
    {
        if (await checks.FindRecordTexts(target, null, id, ct) is not { } record) return Skipped;
        Asking asking;
        try { asking = await Agent(ct); }
        catch (ProblemException) { return Skipped; }
        var ask = Asked(record, await checks.KnownLanguages(ct));
        if (ask is null || !(await WhatIsSettled(asking.Template, ct)).Due(ask, asking.System)) return Skipped;
        var agent = asking.Agent;
        AgentRun run;
        try
        {
            run = await db.InTransaction(async () =>
            {
                await core.RefuseOverBudget(agent, ct);
                return await core.Open(new AgentsCore.OpenRequest(asking.Pinned, "manual", RunActor, HandOver: false), ct);
            }, ct);
        }
        catch (ProblemException) { return Skipped; }

        var prompt = ask.Prompt;
        var model = core.ModelOf(agent);
        var call = new AiGeneration
        {
            Id = Guid.CreateVersion7(), Purpose = Purpose, SubjectType = record.Target, SubjectId = record.Id, AgentRunId = run.Id,
            PromptTemplate = asking.Template, PromptHash = ask.Hash(asking.System),
            Citations = JsonSerializer.Serialize(new[] { new { label = record.ShortName, url = record.SourceUrl } }),
            Status = "draft", Feedback = "", FeedbackNote = "", Output = "", Model = "", ModelVersion = "", StopReason = "",
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        LlmResult? result = null;
        try
        {
            // A time limit of its own: the scheduler runs its jobs one after another, so a call that hangs would hold every later one.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(settings.TranslationTimeoutMs);
            result = await llm.Generate(new LlmRequest(Purpose, asking.System, prompt, model.Length > 0 ? model : null), deadline.Token).WaitAsync(deadline.Token);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // Only ids and the kind of failure: an error's text may carry what was sent.
            log.LogWarning("Library translation not answered for record {RecordId} in run {RunId}: {Error}", record.Id, run.Id, e.GetType().Name);
        }
        if (result is null)
        {
            // A call that was sent is never logged as free: its input is estimated at four characters a token.
            call.Model = call.ModelVersion = model.Length > 0 ? model : "unknown";
            call.StopReason = "failed";
            call.CostMinor = Cost((asking.System.Length + prompt.Length + 3) / 4, 0);
        }
        else
        {
            call.Model = call.ModelVersion = result.Model;
            call.Output = result.Text.Length > settings.AiOutputMaxChars ? result.Text[..settings.AiOutputMaxChars] : result.Text;
            (call.InputTokens, call.OutputTokens, call.CostMinor) = (result.InputTokens, result.OutputTokens, Cost(result.InputTokens, result.OutputTokens));
        }
        db.AiGenerations.Add(call);
        await db.SaveChangesAsync(ct);
        if (result is null)
        {
            await db.InTransaction(() => reports.Failed(run.Id, NotAnswered, ct), ct);
            return Failed;
        }

        var refusal = "";
        try
        {
            var (titles, summaries) = Parsed(result.Text, ask);
            await db.InTransaction(() => logic.Create(Proposal(ask, titles, summaries, run.Id, result.Model), Proposer(agent), $"translation:{record.Target}:{record.Key}:{call.PromptHash[..32]}", false, ct), ct);
        }
        catch (ProblemException refused)
        {
            // A refused proposal's rows must not reach the next save.
            db.ChangeTracker.Clear();
            refusal = refused.Code;
            log.LogInformation("Library translation refused for record {RecordId} in run {RunId}: {Code}", record.Id, run.Id, refusal);
        }
        var closed = JsonSerializer.SerializeToElement(new
        {
            runId = run.Id.ToString(), status = "succeeded",
            counters = new { modelCalls = 1, proposalsSubmitted = refusal.Length == 0 ? 1 : 0 },
            error = refusal.Length == 0 ? "" : $"The model's answer was not filed: {refusal}.",
        });
        await db.InTransaction(() => reports.Apply(run.Id, closed, ct), ct);
        return refusal.Length == 0 ? Filed : Refused;
    }

    private static Proposer Proposer(Agent agent) => new(new Actor(ActorType.Agent, agent.Id, AgentKey), null, null, agent.Id);

    private static ProposalCreateBody Proposal(TranslationAsk ask, Dictionary<string, string> titles, Dictionary<string, string> summaries, Guid runId, string model)
    {
        var record = ask.Record;
        static JsonObject Texts(Dictionary<string, string> texts) => new(texts.Select(t => KeyValuePair.Create(t.Key, (JsonNode?)t.Value)));
        var payload = new JsonObject { ["target"] = record.Target, ["key"] = record.Key, ["titles"] = Texts(titles), ["summaries"] = Texts(summaries) };
        if (titles.Count > 0) payload["titlesFrom"] = record.TitleOriginal;
        if (summaries.Count > 0)
        {
            payload["summariesFrom"] = record.SummaryOriginal;
            if (record.Version is { } version) payload["version"] = version;
        }
        var named = record.Target == "instrument" ? record.ShortName : $"{record.Key} ({record.ShortName})";
        var languages = titles.Keys.Concat(summaries.Keys).Distinct().Order(StringComparer.Ordinal);
        var sources = titles.Keys.Select(l => $"titles.{l}").Concat(summaries.Keys.Select(l => $"summaries.{l}")).ToDictionary(field => field, _ => record.SourceUrl);
        return new ProposalCreateBody(Kinds.NewTranslations, $"Translate {named} into {string.Join(", ", languages)}", payload,
            AgentRunId: runId, Model: model, FieldSources: sources, SourceLabel: record.ShortName, SourceUrl: record.SourceUrl);
    }

    private int Cost(int input, int output) =>
        (int)Math.Ceiling(((long)input * agents.PriceInputPerMtok + (long)output * agents.PriceOutputPerMtok) / 1_000_000d);
}

/// <summary>
/// The translator's schedule, every LIBRARY_TRANSLATION_MINUTES (0 switches it off): asks about at
/// most LIBRARY_TRANSLATION_RUN_MAX records that lack a content language (D-129), and no further one
/// once LIBRARY_TRANSLATION_RUN_MAX_S have passed, so the worker's other jobs are not held; the next
/// run asks the rest. Each record is asked in a scope of its own, so one record's failure or slow
/// answer costs no other its work and nothing here waits inside the scheduler's transaction.
/// </summary>
internal sealed class LibraryTranslations(IServiceScopeFactory scopes, ProposalsSettings settings, TimeProvider clock) : IScheduledJob
{
    public string Name => "proposals.library_translations";
    public TimeSpan Every => TimeSpan.FromMinutes(Math.Max(settings.TranslationMinutes, 1));

    public async Task Run(CancellationToken ct)
    {
        if (settings.TranslationMinutes == 0) return;
        List<(string Target, Guid Id)> due;
        await using (var scope = scopes.CreateAsyncScope())
            due = await scope.ServiceProvider.GetRequiredService<LibraryTranslator>().Due(settings.TranslationRunMax, ct);
        var until = clock.GetUtcNow().AddSeconds(settings.TranslationRunMaxSeconds);
        foreach (var (target, id) in due)
        {
            if (clock.GetUtcNow() >= until) return;
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<LibraryTranslator>().Translate(target, id, ct);
        }
    }
}
