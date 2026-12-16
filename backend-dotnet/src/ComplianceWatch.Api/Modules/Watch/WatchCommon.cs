using System.Text.Json;
using System.Text.RegularExpressions;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Agents;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Watch;

/// <summary>
/// The watch door (PRO-01, ADR 0058): the seven watch tables (regulatory_change, change_term,
/// change_obligation, change_event, change_document, source, source_check) accept a write only
/// while cw.library_door is 'watch', and every other library table refuses that door, so the
/// database itself keeps the watch write inside its zone. Opened for one write, inside its
/// transaction, and closed again when the write is done.
/// </summary>
internal sealed class WatchDoor : IAsyncDisposable
{
    private readonly AppDb db;

    private WatchDoor(AppDb db) => this.db = db;

    public static async Task<WatchDoor> Open(AppDb db, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("The watch door opens inside a transaction only");
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', 'watch', true)", ct);
        return new WatchDoor(db);
    }

    /// <summary>Closes the door. The write saves before it ends (its audit row does), so nothing is saved here.</summary>
    public async ValueTask DisposeAsync() =>
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', '', true)");
}

internal sealed class LabelRow
{
    public Guid RowId { get; set; }
    public string Language { get; set; } = "";
    public string Text { get; set; } = "";
    public bool IsOriginal { get; set; }
}

internal sealed class VocabRow
{
    public Guid Id { get; set; }
    public string Key { get; set; } = "";
    public string? Kind { get; set; }
}

/// <summary>Reads shared by the watch and home logic: the reader's language order and labelled references.</summary>
internal static partial class WatchRead
{
    public const string ChangeType = "change_type";
    public const string Flag = "flag";
    public const string Urgency = "urgency";
    public const string SourceKind = "source_kind";
    public const string Term = "taxonomy_term";
    public static readonly string[] Precisions = ["day", "month", "quarter", "year"];

    // Table names are never input: only these reach the SQL text below.
    private static readonly HashSet<string> VocabularyTables =
        [ChangeType, Flag, Urgency, SourceKind, Term, "case_sub_status", "team", "dismissal_reason", "close_reason", "effort_size"];
    private static readonly HashSet<string> LabelTables =
        [.. VocabularyTables.Where(t => t != Term).Select(t => t + "_label"), "taxonomy_term_label", "obligation_title"];

    /// <summary>The reader's content languages: their locale, the organisation's default language, then en (INV-05).</summary>
    public static Task<IReadOnlyList<string>> LanguageOrder(AppDb db, Caller caller, CancellationToken ct) =>
        LanguageOrder(db, caller.IsPerson ? caller.UserId : null, ct);

    /// <summary>The same order for a person named by id, where there is no signed-in caller (the calendar feed, the briefing mail).</summary>
    public static async Task<IReadOnlyList<string>> LanguageOrder(AppDb db, Guid? userId, CancellationToken ct)
    {
        var order = new List<string>();
        if (userId is { } uid
            && await db.AppUsers.Where(u => u.Id == uid && u.Locale != null).Select(u => u.Locale!.Key).FirstOrDefaultAsync(ct) is { } locale)
            order.Add(locale);
        var orgLanguage = await db.Organisations.Where(o => o.DefaultLanguageId != null)
            .Join(db.Languages, o => o.DefaultLanguageId, l => l.Id, (_, l) => l.Key).SingleOrDefaultAsync(ct);
        if (orgLanguage is not null) order.Add(orgLanguage);
        order.Add("en");
        return order;
    }

    /// <summary>
    /// `{key, kind, label}` for each row of one vocabulary table, in two queries however many
    /// rows. `table` is one of the constants above, never input. An urgency's and a term's
    /// kind is null: an urgency's kind is its pill tone, which nobody sends (NFR-03).
    /// </summary>
    public static async Task<Dictionary<Guid, VocabRef>> Refs(AppDb db, string table, IEnumerable<Guid> ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0) return [];
        if (!VocabularyTables.Contains(table)) throw new ArgumentOutOfRangeException(nameof(table));
        var withKind = table is not (Urgency or Term);
        var sql = $"SELECT id AS \"Id\", key AS \"Key\", {(withKind ? "kind" : "NULL::varchar")} AS \"Kind\" FROM {table} WHERE id = ANY(@ids)";
        var rows = await db.Database.SqlQueryRaw<VocabRow>(sql, new NpgsqlParameter("ids", wanted)).ToListAsync(ct);
        var labels = await Labels(db, table == Term ? "taxonomy_term_label" : $"{table}_label", table == Term ? "term_id" : "vocabulary_id", "language", wanted, ct);
        return rows.ToDictionary(r => r.Id, r => new VocabRef(r.Key, r.Kind, LabelOf(labels[r.Id], order, r.Key)));
    }

    /// <summary>
    /// The active rows of one vocabulary that these keys name, in the order sent. 422
    /// unknown_key naming every key that failed and listing the valid ones, so an agent that
    /// typed a wrong key learns the vocabulary (AC-WAT2). A retired row is not a valid key.
    /// </summary>
    public static async Task<List<VocabRow>> ResolveKeys(AppDb db, string table, IReadOnlyList<string> keys, CancellationToken ct)
    {
        if (table is not (ChangeType or Flag or Urgency)) throw new ArgumentOutOfRangeException(nameof(table));
        var wanted = keys.Distinct().ToArray();
        if (wanted.Length == 0) return [];
        var sql = $"SELECT id AS \"Id\", key AS \"Key\", kind AS \"Kind\" FROM {table} WHERE active AND key = ANY(@keys)";
        var found = (await db.Database.SqlQueryRaw<VocabRow>(sql, new NpgsqlParameter("keys", wanted)).ToListAsync(ct)).ToDictionary(r => r.Key);
        var unknown = wanted.Where(k => !found.ContainsKey(k)).ToList();
        if (unknown.Count > 0)
        {
            var validSql = $"SELECT key AS \"Value\" FROM {table} WHERE active ORDER BY sort_order, key";
            var valid = await db.Database.SqlQueryRaw<string>(validSql).ToListAsync(ct);
            throw Problems.Of("unknown_key", $"Not a {table} key: {string.Join(", ", unknown)}. Valid keys: {string.Join(", ", valid)}.");
        }
        return keys.Select(k => found[k]).ToList();
    }

    /// <summary>Every label of these rows, grouped by row.</summary>
    public static async Task<ILookup<Guid, LabelRow>> Labels(AppDb db, string table, string fk, string language, Guid[] ids, CancellationToken ct)
    {
        if (!LabelTables.Contains(table) || fk is not ("vocabulary_id" or "term_id" or "obligation_id") || language is not ("language" or "language_id"))
            throw new ArgumentOutOfRangeException(nameof(table));
        var sql = $"SELECT {fk} AS \"RowId\", {language} AS \"Language\", text AS \"Text\", is_original AS \"IsOriginal\" FROM {table} WHERE {fk} = ANY(@ids) ORDER BY {language}";
        var rows = await db.Database.SqlQueryRaw<LabelRow>(sql, new NpgsqlParameter("ids", ids)).ToListAsync(ct);
        return rows.ToLookup(r => r.RowId);
    }

    /// <summary>The one label resolver: the first language of the order, then the original, then any, then the key.</summary>
    public static string LabelOf(IEnumerable<LabelRow> labels, IReadOnlyList<string> order, string key) =>
        TextOf(labels, order) ?? key;

    public static string? TextOf(IEnumerable<LabelRow> labels, IReadOnlyList<string> order)
    {
        var list = labels.Where(l => l.Text.Length > 0).ToList();
        foreach (var code in order)
            if (list.FirstOrDefault(l => l.Language == code) is { } hit) return hit.Text;
        return list.FirstOrDefault(l => l.IsOriginal)?.Text ?? list.FirstOrDefault()?.Text;
    }

    /// <summary>The agent definitions behind suggestions and confirmations, by id.</summary>
    public static async Task<Dictionary<Guid, AgentRef>> Agents(AppDb db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        if (wanted.Count == 0) return [];
        return await db.Agents.Where(a => wanted.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => new AgentRef(a.Id, a.Key), ct);
    }

    public static AgentRef? Agent(Dictionary<Guid, AgentRef> agents, Guid? id) => id is { } v && agents.TryGetValue(v, out var a) ? a : null;

    /// <summary>agent or user once confirmed, read off the confirming agent's column, so a machine confirmation never reads as a person's.</summary>
    public static string? ConfirmedOrigin(DateTime? confirmedAt, Guid? confirmedByAgent) =>
        confirmedAt is null ? null : confirmedByAgent is null ? "user" : "agent";

    public static string? Blank(string value) => value.Length == 0 ? null : value;

    /// <summary>The name an instrument goes by on screen, one to three words (D-133): the short name, else a compact official reference.</summary>
    public static string ShownShortName(string shortName, string officialRef, int maxWords)
    {
        if (shortName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length <= maxWords) return shortName;
        var reference = officialRef.Trim();
        if (Danish().Match(reference) is { Success: true } d) return $"{d.Groups["kind"].Value} {d.Groups["number"].Value}/{d.Groups["year"].Value}";
        var union = UnionAct().Match(reference);
        if (!union.Success) union = UnionDirective().Match(reference);
        if (union.Success) return $"{union.Groups["union"].Value} {union.Groups["number"].Value}";
        if (Celex().Match(reference) is { Success: true } c) return $"EU {c.Groups["year"].Value}/{int.Parse(c.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture)}";
        if (reference.Length > 0 && reference.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length <= maxWords) return reference;
        return shortName;
    }

    [GeneratedRegex(@"^(?<kind>[A-ZÆØÅ]{2,4}) nr\.? (?<number>\d+) af \d{1,2}/\d{1,2}/(?<year>\d{4})$")]
    private static partial Regex Danish();
    [GeneratedRegex(@"\((?<union>EU|EC|EEC)\)(?: No)? (?<number>\d+/\d+)$")]
    private static partial Regex UnionAct();
    [GeneratedRegex(@"Directive (?<number>\d{4}/\d+)/(?<union>EU|EC|EEC)$")]
    private static partial Regex UnionDirective();
    [GeneratedRegex(@"^CELEX 3(?<year>\d{4})[RLD](?<number>\d{4})$")]
    private static partial Regex Celex();
}

/// <summary>Validation at the trust boundary: what an agent or a person sent, checked as the contract states it.</summary>
internal static partial class Check
{
    public static string Text(string field, string? value, int min, int max)
    {
        var v = value ?? "";
        if (v.Length < min || v.Length > max)
            throw Problems.Invalid(field, "length", min == 0 ? $"{field} is at most {max} characters." : $"{field} is {min} to {max} characters.");
        return v;
    }

    public static string? Optional(string field, string? value, int max) => value is null ? null : Text(field, value, 0, max);

    public static string Url(string field, string? value, int max = 2000)
    {
        var v = Text(field, value, 1, max);
        if (!Uri.TryCreate(v, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0)
            throw Problems.Invalid(field, "url", $"{field} is an http or https address.");
        return v;
    }

    public static string? OptionalUrl(string field, string? value) => value is null ? null : Url(field, value);

    public static string OneOf(string field, string? value, IReadOnlyCollection<string> allowed)
    {
        if (value is null || !allowed.Contains(value))
            throw Problems.Invalid(field, "enum", $"{field} is one of {string.Join(", ", allowed)}.");
        return value;
    }

    public static string Precision(string field, string? value) => value is null ? "day" : OneOf(field, value, WatchRead.Precisions);

    public static IReadOnlyList<T> Items<T>(string field, IReadOnlyList<T>? value, int max)
    {
        var list = value ?? [];
        if (list.Count > max) throw Problems.Invalid(field, "max_items", $"{field} holds at most {max} items.");
        return list;
    }

    public static decimal? Confidence(string field, double? value)
    {
        if (value is null) return null;
        if (value < 0 || value > 1 || double.IsNaN(value.Value)) throw Problems.Invalid(field, "out_of_range", $"{field} is between 0 and 1.");
        return Math.Round((decimal)value.Value, 3);
    }

    public static void Citations(string field, IReadOnlyList<AiCitation>? citations)
    {
        foreach (var c in Items(field, citations, 20))
        {
            Text($"{field}.label", c.Label, 1, 500);
            Url($"{field}.url", c.Url);
        }
    }

    public static void SoWhat(WatchSoWhatInput? s)
    {
        if (s is null) return;
        Text("soWhat.text", s.Text, 1, 4000);
        Text("soWhat.model", s.Model, 1, 120);
        Text("soWhat.modelVersion", s.ModelVersion, 1, 120);
        Optional("soWhat.promptTemplate", s.PromptTemplate, 200);
        Optional("soWhat.promptHash", s.PromptHash, 128);
        Citations("soWhat.citations", s.Citations);
    }

    public static void Event(WatchChangeEventInput e)
    {
        Text("label", e.Label, 1, 200);
        Precision("datePrecision", e.DatePrecision);
        if (e.SortOrder < 0) throw Problems.Invalid("sortOrder", "out_of_range", "sortOrder is 0 or more.");
        OptionalUrl("sourceUrl", e.SourceUrl);
    }

    public static void Document(WatchChangeDocumentInput d)
    {
        Url("url", d.Url);
        Optional("title", d.Title, 500);
        Optional("publisher", d.Publisher, 200);
        Optional("contentHash", d.ContentHash, 128);
        foreach (var flag in Items("riskFlags", d.RiskFlags, 50)) Text("riskFlags", flag, 1, 40);
    }

    [GeneratedRegex("^[-a-zA-Z0-9_]+$")]
    public static partial Regex StableKey();
}

/// <summary>Agent runs as the watch writes see them: an open run of the caller's own principal, and its budget (H36, H41).</summary>
internal static class Runs
{
    /// <summary>
    /// The open run this principal named, locked until the write's transaction ends so a close
    /// counts the filing in flight. No run, or a closed one, is 422 run_not_open; a run that is
    /// not this principal's (AgentsCore.Owns), or any run named by a person, is 404.
    /// </summary>
    public static async Task<AgentRun> RequireOpen(AppDb db, Caller caller, Guid? runId, CancellationToken ct)
    {
        if (runId is null)
            throw Problems.Of("run_not_open", "Name the open run this is filed under in agentRunId. Open one with POST /agent-runs first.");
        var run = (await db.AgentRuns.FromSql($"SELECT * FROM agent_run WHERE id = {runId} FOR UPDATE").ToListAsync(ct)).FirstOrDefault();
        if (run is null || caller.MachineId is not { } machine || !AgentsCore.Owns(run, machine, caller.AgentId)) throw Problems.NotFound();
        if (run.Status != "running")
            throw Problems.Of("run_not_open", "That run is closed. Open a run before filing anything against it.");
        return run;
    }

    /// <summary>Refuses one more write under the run once <paramref name="filed"/> reaches <paramref name="limit"/>: 422 run_budget_exhausted.</summary>
    public static async Task Spend(AppDb db, Guid runId, Func<Task<int>> filed, int limit, string one, string many, CancellationToken ct)
    {
        var status = (await db.Database.SqlQuery<string>($"SELECT status AS \"Value\" FROM agent_run WHERE id = {runId} FOR UPDATE").ToListAsync(ct)).FirstOrDefault();
        if (status != "running")
            throw Problems.Of("run_not_open", "That run is closed. Open a run before filing anything against it.");
        if (await filed() >= limit)
            throw Problems.Of("run_budget_exhausted", $"This run has filed its {limit} {(limit == 1 ? one : many)}, the most one run may file. Close it, and a new run files the rest.");
    }
}

/// <summary>The AI log (AUD-02): one row per model call, in the transaction of the write it belongs to, labelled draft until a person reviews it.</summary>
internal static class AiLog
{
    public static AiGeneration Add(AppDb db, WatchSettings settings, TimeProvider clock, string purpose, string model, string modelVersion,
        string output, IEnumerable<AiCitation> citations, Guid? agentRunId, string subjectType, Guid? subjectId,
        string promptTemplate = "", string promptHash = "")
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("The AI log is written in the transaction of the call it records");
        if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(modelVersion))
            throw Problems.Of("validation_error", "A model call is logged with the model and the model version behind it.");
        var row = new AiGeneration
        {
            Id = Guid.CreateVersion7(),
            Purpose = purpose,
            SubjectType = subjectType,
            SubjectId = subjectId,
            Model = model,
            ModelVersion = modelVersion,
            ModelMetadataReportedByAgent = true,
            PromptTemplate = promptTemplate,
            PromptHash = promptHash,
            Output = output.Length > settings.AiGenerationOutputMaxChars ? output[..settings.AiGenerationOutputMaxChars] : output,
            Citations = JsonSerializer.Serialize(citations.Select(c => new { label = c.Label, url = c.Url })),
            Status = "draft",
            InputTokens = 0,
            OutputTokens = 0,
            StopReason = "",
            CostMinor = 0,
            Feedback = "",
            FeedbackNote = "",
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            AgentRunId = agentRunId,
        };
        db.AiGenerations.Add(row);
        return row;
    }
}
