using System.Globalization;
using ComplianceWatch.Data;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Collab;

/// <summary>
/// Raw SQL with named parameters, for the reads EF cannot express (labels in a language
/// order, full-text, pgvector). Columns are aliased to the record's property names. Input is
/// always a parameter, never concatenated.
/// </summary>
public static class CollabSql
{
    public static IQueryable<T> Query<T>(this AppDb db, string sql, params (string Name, object? Value)[] args) =>
        db.Database.SqlQueryRaw<T>(Escape(sql), Params(args));

    public static Task<int> Execute(this AppDb db, string sql, CancellationToken ct, params (string Name, object? Value)[] args) =>
        db.Database.ExecuteSqlRawAsync(Escape(sql), Params(args), ct);

    // EF reads {n} in raw SQL as a positional parameter; these statements name theirs, so a brace is literal ('{}' arrays and JSON).
    private static string Escape(string sql) => sql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    private static object[] Params((string Name, object? Value)[] args) =>
        args.Select(a => (object)new NpgsqlParameter(a.Name, a.Value ?? DBNull.Value)).ToArray();

    /// <summary>
    /// The label of the vocabulary row <paramref name="alias"/> of <paramref name="table"/> in the
    /// first language of @order that has one, then the original, then any, then the key
    /// (shared/vocabulary.py label_of). The table name is a constant of the caller, never input.
    /// </summary>
    public static string Label(string table, string alias, string key = "vocabulary_id") =>
        $"COALESCE((SELECT l.text FROM {table}_label l WHERE l.{key} = {alias}.id AND l.text <> '' " +
        $"ORDER BY array_position(@order::text[], l.language::text) NULLS LAST, l.is_original DESC, l.id LIMIT 1), {alias}.key)";

    /// <summary>An obligation's title in the reader's language order, then the original, then any, then its stable key.</summary>
    public static string ObligationTitle(string alias) =>
        $"COALESCE((SELECT t.text FROM obligation_title t WHERE t.obligation_id = {alias}.id " +
        $"ORDER BY array_position(@order::text[], t.language_id::text) NULLS LAST, t.is_original DESC, t.id LIMIT 1), {alias}.stable_key)";
}

/// <summary>The organisation's clock and languages: the bank-local "today" every date rule reads.</summary>
public static class Org
{
    public static readonly Guid Id = Guid.Parse("5eb00000-0000-4000-8000-000000000001");

    public static async Task<TimeZoneInfo> Zone(AppDb db, CancellationToken ct) =>
        TimeZoneInfo.FindSystemTimeZoneById(await db.Organisations.Select(o => o.Timezone).SingleAsync(ct));

    public static DateOnly Today(TimeZoneInfo zone, TimeProvider clock) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);

    public static async Task<DateOnly> Today(AppDb db, TimeProvider clock, CancellationToken ct) => Today(await Zone(db, ct), clock);

    /// <summary>The UTC instant of a local date and hour in the organisation's zone.</summary>
    public static DateTime At(DateOnly day, int hour, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, 0)), zone);

    /// <summary>The reader's language order: their locale, the organisation's default language, then English (roles_logic.language_order).</summary>
    public static async Task<string[]> LanguageOrder(AppDb db, Guid? userId, CancellationToken ct)
    {
        var order = new List<string>();
        if (userId is not null)
        {
            var locale = await db.AppUsers.Where(u => u.Id == userId).Select(u => u.Locale == null ? null : u.Locale.Key).FirstOrDefaultAsync(ct);
            if (locale is not null) order.Add(locale);
        }
        var orgLanguage = await db.Organisations.Select(o => o.DefaultLanguage == null ? null : o.DefaultLanguage.Key).FirstOrDefaultAsync(ct);
        if (orgLanguage is not null) order.Add(orgLanguage);
        order.Add("en");
        return order.ToArray();
    }

    public static string IsoDate(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>The refusals the logic raises itself, where one route gate cannot say it.</summary>
public static class Refuse
{
    public static ProblemException Permission(string permission) =>
        new(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = permission };

    public static void Unless(Caller caller, string permission)
    {
        if (!caller.Has(permission)) throw Permission(permission);
    }

    /// <summary>A person's token reads but never writes (ACC-03 as amended).</summary>
    public static void ReadOnly(Caller caller)
    {
        if (caller.IsReadOnlyCredential) throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
    }
}

/// <summary>Reads a module setting from the environment with the Django name, default and bounds; a value out of bounds stops the boot.</summary>
public static class CollabEnv
{
    public static int Int(IConfiguration config, string key, int fallback, int min, int max)
    {
        if (config[key] is not { Length: > 0 } raw) return fallback;
        var value = int.Parse(raw, CultureInfo.InvariantCulture);
        if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
        return value;
    }

    public static double Double(IConfiguration config, string key, double fallback, double min, double max)
    {
        if (config[key] is not { Length: > 0 } raw) return fallback;
        var value = double.Parse(raw, CultureInfo.InvariantCulture);
        if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
        return value;
    }

    public static string Str(IConfiguration config, string key, string fallback) => config[key] is { Length: > 0 } v ? v : fallback;
}

public sealed record CollabSettings(
    int CommentMaxChars, int CommentEditMinutes, int MaxParticipantsPerRecord, int ReminderSendHour,
    int DigestSendHour, int DigestMaxItems, string ProductName)
{
    public static CollabSettings Load(IConfiguration c) => new(
        CollabEnv.Int(c, "COMMENT_MAX_CHARS", 4000, 1, 100_000),
        CollabEnv.Int(c, "COMMENT_EDIT_MINUTES", 15, 0, 1440),
        CollabEnv.Int(c, "MAX_PARTICIPANTS_PER_RECORD", 50, 1, 1000),
        CollabEnv.Int(c, "REMINDER_SEND_HOUR", 7, 0, 23),
        CollabEnv.Int(c, "DIGEST_SEND_HOUR", 7, 0, 23),
        CollabEnv.Int(c, "DIGEST_MAX_ITEMS", 20, 1, 100),
        CollabEnv.Str(c, "PRODUCT_NAME", "Compliance Watch"));
}

/// <summary>
/// The name an instrument goes by on screen, at most INSTRUMENT_SHORT_NAME_MAX_WORDS words
/// (library/short_names.py, D-133): the short name, else a compact form of the official
/// reference, else the short name. Nothing is stored.
/// </summary>
public static partial class ShortNames
{
    private static readonly int Limit = int.TryParse(Environment.GetEnvironmentVariable("INSTRUMENT_SHORT_NAME_MAX_WORDS"), out var v) && v is >= 1 and <= 20 ? v : 3;

    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<kind>[A-ZÆØÅ]{2,4}) nr\.? (?<number>\d+) af \d{1,2}/\d{1,2}/(?<year>\d{4})$")]
    private static partial System.Text.RegularExpressions.Regex Danish();
    [System.Text.RegularExpressions.GeneratedRegex(@"\((?<union>EU|EC|EEC)\)(?: No)? (?<number>\d+/\d+)$")]
    private static partial System.Text.RegularExpressions.Regex UnionAct();
    [System.Text.RegularExpressions.GeneratedRegex(@"Directive (?<number>\d{4}/\d+)/(?<union>EU|EC|EEC)$")]
    private static partial System.Text.RegularExpressions.Regex UnionDirective();
    [System.Text.RegularExpressions.GeneratedRegex(@"^CELEX 3(?<year>\d{4})[RLD](?<number>\d{4})$")]
    private static partial System.Text.RegularExpressions.Regex Celex();

    private static int Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static string Shown(string shortName, string officialRef)
    {
        if (Words(shortName) <= Limit) return shortName;
        var reference = officialRef.Trim();
        if (Danish().Match(reference) is { Success: true } d) return $"{d.Groups["kind"].Value} {d.Groups["number"].Value}/{d.Groups["year"].Value}";
        var union = UnionAct().Match(reference);
        if (!union.Success) union = UnionDirective().Match(reference);
        if (union.Success) return $"{union.Groups["union"].Value} {union.Groups["number"].Value}";
        if (Celex().Match(reference) is { Success: true } c)
            return $"EU {c.Groups["year"].Value}/{int.Parse(c.Groups["number"].Value, CultureInfo.InvariantCulture)}";
        if (reference.Length > 0 && Words(reference) <= Limit) return reference;
        return shortName;
    }
}

/// <summary>`{key, kind, label}` of vocabulary rows by id, labels in the reader's order, one query (library/reading vocabulary_refs).</summary>
public static class Vocab
{
    private sealed record Row(Guid Id, string Key, string? Kind, string Label);

    /// <summary>
    /// <paramref name="table"/> is a constant of the caller, never input. <paramref name="withKind"/>
    /// false sends kind null, as urgency_refs does: an urgency's kind is its pill tone, nobody's to send.
    /// </summary>
    public static async Task<Dictionary<Guid, VocabRef>> Refs(AppDb db, string table, IEnumerable<Guid> ids, string[] order, CancellationToken ct, bool withKind = true)
    {
        var wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0) return [];
        var kind = withKind && table != "taxonomy_term" ? "v.kind" : "NULL::text";
        var rows = await db.Query<Row>(
            $"""SELECT v.id AS "Id", v.key AS "Key", {kind} AS "Kind", {CollabSql.Label(table, "v", table == "taxonomy_term" ? "term_id" : "vocabulary_id")} AS "Label" FROM {table} v WHERE v.id = ANY(@ids)""",
            ("ids", wanted), ("order", order)).ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => new VocabRef(r.Key, r.Kind, r.Label));
    }
}

/// <summary>
/// The scope of a library record as SQL, the twin of library/reading.py scope_term_ids and
/// in_view: an obligation's own terms plus its instrument's regime and, with reach, the terms
/// mirroring the jurisdiction its rules reach and every one whose parent it is (D-28, D-29).
/// The alias is a constant of the caller.
/// </summary>
public static class Scope
{
    private static string Reaching(string jurisdiction) =>
        $"(t.jurisdiction_id = {jurisdiction} OR t.jurisdiction_id IN (SELECT j.id FROM jurisdiction j WHERE j.parent_id = {jurisdiction}))";

    public static string OfObligation(string o, bool reach = true) =>
        $"array_cat(ARRAY(SELECT ot.term_id FROM obligation_term ot JOIN taxonomy_term t ON t.id = ot.term_id WHERE ot.obligation_id = {o}.id{(reach ? "" : " AND t.jurisdiction_id IS NULL")}), " +
        $"ARRAY(SELECT t.id FROM taxonomy_term t, instrument i WHERE i.id = {o}.instrument_id AND (t.id = i.regime_id{(reach ? " OR " + Reaching("i.jurisdiction_id") : "")})))";

    /// <summary>An instrument's own scope: its regime and, with reach, the terms its jurisdiction reaches.</summary>
    public static string OfInstrument(string i, bool reach = true) =>
        $"ARRAY(SELECT t.id FROM taxonomy_term t WHERE t.id = {i}.regime_id{(reach ? " OR " + Reaching($"{i}.jurisdiction_id") : "")})";

    /// <summary>The terms reaching an instrument's jurisdiction that mirror a watched market exist (FP-04).</summary>
    public static string ReachesWatched(string jurisdiction) =>
        $"EXISTS (SELECT 1 FROM taxonomy_term t WHERE {Reaching(jurisdiction)} AND t.jurisdiction_id IN (SELECT w.jurisdiction_id FROM watched_market w))";

    /// <summary>A change's scope: its own terms and the terms its authority's jurisdiction reaches.</summary>
    public static string OfChange(string c, bool reach = true) =>
        $"array_cat(ARRAY(SELECT ct.term_id FROM change_term ct WHERE ct.change_id = {c}.id AND ct.term_id IS NOT NULL), " +
        (reach ? $"ARRAY(SELECT t.id FROM taxonomy_term t, authority a WHERE a.id = {c}.authority_id AND {Reaching("a.jurisdiction_id")}))" : "'{}'::uuid[])");

    /// <summary>The footprint filter: in, all or watched (what the watched markets add).</summary>
    public static string Filter(string footprint, string o) => footprint switch
    {
        "all" => "TRUE",
        "in" => $"taxonomy_in_footprint({OfObligation(o)})",
        _ => $"(NOT taxonomy_in_footprint({OfObligation(o)}) AND taxonomy_in_footprint({OfObligation(o, false)}) AND EXISTS (SELECT 1 FROM taxonomy_term t, instrument i " +
             $"WHERE i.id = {o}.instrument_id AND {Reaching("i.jurisdiction_id")} AND t.jurisdiction_id IN (SELECT w.jurisdiction_id FROM watched_market w)))",
    };
}

/// <summary>
/// Fixed-window counters per key, in this process (shared/rate_limit.py without Redis): the
/// SEB edition runs one API process, so a counter here is the whole count. Keys are hashed
/// before they are kept, so a bucket never names a credential or a person.
/// </summary>
public sealed class RateLimiter(TimeProvider clock)
{
    private readonly Dictionary<string, (long Window, int Count)> buckets = [];
    private readonly Lock gate = new();

    /// <summary>Counts one hit; 429 rate_limited once the window holds <paramref name="limit"/>.</summary>
    public void Enforce(string scope, string key, int limit, int windowSeconds, string detail)
    {
        var bucket = scope + ":" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));
        var window = clock.GetUtcNow().ToUnixTimeSeconds() / windowSeconds;
        lock (gate)
        {
            if (buckets.Count > 100_000) buckets.Clear();
            var (w, count) = buckets.GetValueOrDefault(bucket);
            count = w == window ? count : 0;
            if (count >= limit) throw Problems.Of("rate_limited", detail);
            buckets[bucket] = (window, count + 1);
        }
    }
}
