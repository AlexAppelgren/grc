using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

// The library lists a proposal may change (VOC-07, apps/taxonomy/registry.py), written through raw
// SQL against this fixed set of tables and columns: no table or column name ever comes from a
// request. Each list's rows carry key, kind, usage_note, sort_order, active, is_system, is_default,
// created, version and the confirmation stamp; labels live in `<list>_label`.

/// <summary>The text of a raw statement whose table and column names are filled in from the registry
/// below and the apply's constants. Every filled-in piece is checked before it reaches the statement: no
/// quote, semicolon or comment can pass, so a name can never carry a value or a second statement.
/// Values always stay parameters (`{0}`).</summary>
internal static partial class ListSql
{
    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z0-9_ ,.(){}=:]*$")]
    private static partial System.Text.RegularExpressions.Regex Piece();

    public static string Of(FormattableString statement)
    {
        foreach (var argument in statement.GetArguments())
            if (argument is not int && (argument is not string text || !Piece().IsMatch(text)))
                throw new InvalidOperationException("A raw statement was given a piece that is not a plain name.");
        return statement.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A statement that opens with a constant of the code, which may carry quoted column
    /// aliases; what follows it is checked as above.</summary>
    public static string Of([System.Diagnostics.CodeAnalysis.ConstantExpected] string opening, FormattableString statement) => opening + Of(statement);
}

/// <summary>A list's own column, exposed to a proposal as `extra`: its column, its camelCase name and its type.</summary>
internal sealed record ExtraColumn(string Column, string Camel, string Type);

/// <summary>A column of a library or watch table that holds a value of a list, which a merge moves.
/// `UniqueWith` names the other columns of its unique constraint: a twin already holding the target is dropped.</summary>
internal sealed record ListLink(string Table, string Column, string[] UniqueWith, bool Watch);

internal sealed record VocabularyList(
    string Name, string? KindName, string[] Kinds, bool KindRequired, IReadOnlyList<ExtraColumn> Extra, IReadOnlyList<ListLink> Links,
    bool FixedKeys = false, string? UsageSql = null)
{
    public string LabelTable => Name + "_label";

    public void CheckKind(string? kind)
    {
        if (Kinds.Length == 0) return;
        if (string.IsNullOrEmpty(kind))
        {
            if (KindRequired) throw Problems.Of("unknown_key", $"Choose a {KindName}. Valid values: {string.Join(", ", Kinds)}.");
            return;
        }
        if (!Kinds.Contains(kind)) throw Problems.Of("unknown_key", $"'{kind}' is not a {KindName}. Valid values: {string.Join(", ", Kinds)}.");
    }
}

/// <summary>One list row as the apply reads it, locked.</summary>
internal sealed record VocabRow(Guid Id, string Key, string? Kind, bool Active, bool IsSystem, string VerifiedOrigin, string UsageNote, int SortOrder, int Version);

internal sealed record LabelRow(Guid Id, string Language, string Text, bool IsOriginal, bool IsMachine);

/// <summary>The ids a merge moved and dropped in one table (H23): ids only, never a record's content.</summary>
internal sealed record Moved(List<string> MovedIds, List<string> Dropped);

internal static class VocabularyLists
{
    private static readonly string[] Tones = ["information", "notice", "positive", "warning", "negative", "brand"];

    public static readonly IReadOnlyList<VocabularyList> All =
    [
        new("term_dimension", "term_dimension_kind", ["scope", "classification", "opt_in"], true,
            [new("restricts_footprint", "restrictsFootprint", "bool")], [], UsageSql: "SELECT count(*)::int AS \"Value\" FROM taxonomy_term WHERE dimension_id = {0}"),
        new("instrument_level", "instrument_level_kind", ["standard"], false,
            [new("binding_default", "bindingDefault", "bool"), new("rank", "rank", "int")], [new("instrument", "level_id", [], false)]),
        new("provision_kind", "provision_structural_kind", ["division", "unit", "annex"], true,
            [new("jurisdiction_id", "jurisdiction", "jurisdiction")], [new("provision", "kind_id", [], false)]),
        new("change_type", "change_lifecycle_kind", ["pre_adoption", "adopted", "in_force", "supervisory", "recurring"], true,
            [], [new("regulatory_change", "change_type_id", [], true)]),
        new("duty_type", null, [], false, [], [new("obligation", "duty_type_id", [], false)]),
        new("relation_type", null, [], false, [],
            [new("instrument_relation", "relation_type_id", ["from_instrument_id", "to_instrument_id"], false), new("obligation_relation", "relation_type_id", [], false)]),
        new("source_kind", null, [], false, [], [new("source", "kind_id", [], true)]),
        new("urgency", "pill_tone", Tones, true, [new("ordinal", "ordinal", "int"), new("sla_days", "slaDays", "int?")],
            [new("regulatory_change", "suggested_urgency_id", [], true)]),
        new("library_tag", null, [], false, [], [new("obligation_tag", "tag_id", ["obligation_id"], false)]),
        new("flag", null, [], false, [], [new("change_term", "flag_id", ["change_id"], true)]),
        new("rejection_reason", null, [], false, [], []),
        new("jurisdiction", "jurisdiction_kind", ["supranational", "country", "international"], true, [], [], FixedKeys: true,
            UsageSql: "SELECT ((SELECT count(*) FROM instrument WHERE jurisdiction_id = {0}) + (SELECT count(*) FROM authority WHERE jurisdiction_id = {0}))::int AS \"Value\""),
    ];

    // A constant of this file, which opens a statement as it stands: its quoted column aliases are
    // not a piece ListSql checks, which refuses any quote.
    private const string RowColumns = "id AS \"Id\", key AS \"Key\", kind AS \"Kind\", active AS \"Active\", is_system AS \"IsSystem\", " +
        "verified_origin AS \"VerifiedOrigin\", usage_note AS \"UsageNote\", sort_order AS \"SortOrder\", version AS \"Version\"";

    public static VocabularyList? Find(string name) => All.FirstOrDefault(l => l.Name == name);

    /// <summary>Tell the database which door the writes in this block come through (H16, ADR 0058), as
    /// Django's `library_door()` does: the old value is read, the door set for the transaction, the
    /// writes flushed inside it, and the old value put back, so doors nest. A raising block rolls the
    /// transaction back, and the setting with it.</summary>
    public static async Task Door(AppDb db, string door, Func<Task> work, CancellationToken ct)
    {
        var old = (await db.Database.SqlQueryRaw<string>("SELECT coalesce(current_setting('cw.library_door', true), '') AS \"Value\"").ToListAsync(ct))[0];
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', {0}, true)", [door], ct);
        await work();
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', {0}, true)", [old], ct);
    }

    /// <summary>The row `key` names, locked (H34), or null.</summary>
    public static async Task<VocabRow?> Row(AppDb db, VocabularyList list, string key, CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<VocabRow>(
            ListSql.Of("SELECT " + RowColumns, $" FROM {list.Name} WHERE key = {{0}} ORDER BY sort_order, key LIMIT 1 FOR UPDATE"), key).ToListAsync(ct)).FirstOrDefault();

    public static async Task<bool> KeyTaken(AppDb db, VocabularyList list, string key, CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<int>(ListSql.Of($"SELECT count(*)::int AS \"Value\" FROM {list.Name} WHERE lower(key) = lower({{0}})"), key).ToListAsync(ct))[0] > 0;

    public static async Task<int?> HighestSortOrder(AppDb db, VocabularyList list, CancellationToken ct) =>
        (await db.Database.SqlQueryRaw<int?>(ListSql.Of($"SELECT max(sort_order) AS \"Value\" FROM {list.Name}")).ToListAsync(ct))[0];

    public static async Task<List<LabelRow>> Labels(AppDb db, VocabularyList list, Guid rowId, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<LabelRow>(
            ListSql.Of($"SELECT id AS \"Id\", language AS \"Language\", text AS \"Text\", is_original AS \"IsOriginal\", is_machine AS \"IsMachine\" FROM {list.LabelTable} WHERE vocabulary_id = {{0}} ORDER BY language"), rowId).ToListAsync(ct);

    /// <summary>Write labels onto one row (D-12): the first labels a row gets name its original, English
    /// when among them, else the first; `isMachine` set by an agent's approval and cleared by a person's.</summary>
    public static async Task WriteLabels(AppDb db, VocabularyList list, Guid rowId, Dictionary<string, string> labels, bool isMachine, CancellationToken ct)
    {
        var existing = (await Labels(db, list, rowId, ct)).ToDictionary(l => l.Language);
        string? original = null;
        if (!existing.Values.Any(l => l.IsOriginal)) original = labels.ContainsKey("en") ? "en" : labels.Keys.FirstOrDefault();
        foreach (var (language, text) in labels)
        {
            if (existing.TryGetValue(language, out var label))
                await db.Database.ExecuteSqlRawAsync(ListSql.Of($"UPDATE {list.LabelTable} SET text = {{0}}, is_machine = {{1}} WHERE id = {{2}}"), [text, isMachine, label.Id], ct);
            else
                await db.Database.ExecuteSqlRawAsync(
                    ListSql.Of($"INSERT INTO {list.LabelTable} (id, language, text, is_original, is_machine, vocabulary_id) VALUES ({{0}}, {{1}}, {{2}}, {{3}}, {{4}}, {{5}})"),
                    [Guid.CreateVersion7(), language, text, language == original, isMachine, rowId], ct);
        }
    }

    /// <summary>The list's own columns from `extra`, by column name or camelCase; any other key is dropped.
    /// Each value is cleaned by its type, and a reference becomes the id of the live row it names.</summary>
    public static async Task<Dictionary<ExtraColumn, (object? Stored, JsonNode? Shown)>> ExtraColumns(
        AppDb db, VocabularyList list, Dictionary<string, JsonNode?>? extra, CancellationToken ct)
    {
        var columns = new Dictionary<ExtraColumn, (object?, JsonNode?)>();
        foreach (var (name, value) in extra ?? [])
        {
            var column = list.Extra.FirstOrDefault(e => e.Camel == name || e.Column == name);
            if (column is null) continue;
            columns[column] = column.Type switch
            {
                "bool" => value is JsonValue b && b.TryGetValue<bool>(out var flag) ? (flag, JsonValue.Create(flag))
                    : throw Problems.Of("validation_error", $"{column.Camel}: “{value?.ToJsonString()}” value must be either True or False."),
                "int" => Count(column, value) is { } count ? (count, JsonValue.Create(count))
                    : throw Problems.Of("validation_error", $"{column.Camel}: This field cannot be null."),
                "int?" => Count(column, value) is { } optional ? (optional, JsonValue.Create(optional)) : (null, null),
                _ => value is null ? (null, null) : await Jurisdiction(db, value, ct),
            };
        }
        return columns;
    }

    private static int? Count(ExtraColumn column, JsonNode? value)
    {
        if (value is null) return null;
        if (value is JsonValue v && v.TryGetValue<int>(out var number) && number >= 0) return number;
        throw Problems.Of("validation_error", $"{column.Camel}: Ensure this value is greater than or equal to 0.");
    }

    private static async Task<(object?, JsonNode?)> Jurisdiction(AppDb db, JsonNode value, CancellationToken ct)
    {
        var key = value is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;
        var row = key is null ? null : await db.Jurisdictions.Where(j => j.Key == key && j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            var valid = await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).Select(j => j.Key).ToListAsync(ct);
            throw Problems.Of("unknown_key", $"'{key ?? value.ToJsonString()}' is not a jurisdiction. Valid values: {string.Join(", ", valid)}.");
        }
        return (row.Id, JsonValue.Create(row.Key));
    }

    /// <summary>The value an extra column holds now, as a proposal shows it.</summary>
    public static async Task<JsonNode?> CurrentExtra(AppDb db, VocabularyList list, ExtraColumn column, Guid rowId, CancellationToken ct)
    {
        if (column.Type == "jurisdiction")
        {
            var key = (await db.Database.SqlQueryRaw<string?>(
                ListSql.Of($"SELECT j.key AS \"Value\" FROM {list.Name} r LEFT JOIN jurisdiction j ON j.id = r.{column.Column} WHERE r.id = {{0}}"), rowId).ToListAsync(ct))[0];
            return key is null ? null : JsonValue.Create(key);
        }
        if (column.Type == "bool")
            return JsonValue.Create((await db.Database.SqlQueryRaw<bool>(ListSql.Of($"SELECT {column.Column} AS \"Value\" FROM {list.Name} WHERE id = {{0}}"), rowId).ToListAsync(ct))[0]);
        var number = (await db.Database.SqlQueryRaw<int?>(ListSql.Of($"SELECT {column.Column} AS \"Value\" FROM {list.Name} WHERE id = {{0}}"), rowId).ToListAsync(ct))[0];
        return number is null ? null : JsonValue.Create(number.Value);
    }

    /// <summary>The two rows a merge joins, checked against the list as it is now (VOC-02, D-36): a value
    /// merges only into another active value of the same kind. `lock` is the apply's (H34).</summary>
    public static async Task<(VocabRow Source, VocabRow Target)> MergePair(AppDb db, VocabularyList list, string key, string into, bool lockRows, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<VocabRow>(
            ListSql.Of("SELECT " + RowColumns, $" FROM {list.Name} WHERE key IN ({{0}}, {{1}}) ORDER BY id{(lockRows ? " FOR UPDATE" : "")}"), key, into).ToListAsync(ct);
        VocabRow Of(string value) => rows.FirstOrDefault(r => r.Key == value) ?? throw Problems.Of("not_found", $"'{value}' is not a row of '{list.Name}'.");
        var (source, target) = (Of(key), Of(into));
        if (source.Id == target.Id) throw Problems.Of("validation_error", "Choose a different value to merge into.");
        if (!target.Active) throw Problems.Of("invalid_transition", $"{into} is retired: restore it before merging into it.");
        if ((source.Kind ?? "") != (target.Kind ?? ""))
            throw Problems.Of("invalid_transition", $"{key} and {into} are values of different kinds, so the records carrying {key} cannot take {into}.");
        if (list.Links.Count == 0 && list.UsageSql is not null
            && (await db.Database.SqlQueryRaw<int>(list.UsageSql, source.Id).ToListAsync(ct))[0] > 0)
            throw Problems.Of("invalid_transition",
                $"{key} is in use and a merge on '{list.Name}' moves none of what uses it: move or retire those first.");
        return (source, target);
    }

    /// <summary>Re-point every link of a list from `source` to `target`, each table through the door that may
    /// write it; a row whose twin already holds the target is dropped. Answers the ids moved and dropped per table.</summary>
    public static async Task<Dictionary<string, Moved>> Repoint(AppDb db, VocabularyList list, Guid source, Guid target, CancellationToken ct)
    {
        var moves = new Dictionary<string, Moved>();
        foreach (var link in list.Links)
        {
            var sameAs = string.Join(" AND ", link.UniqueWith.Select(c => $"t.{c} IS NOT DISTINCT FROM r.{c}"));
            var twinTest = link.UniqueWith.Length == 0 ? "false" : $"EXISTS (SELECT 1 FROM {link.Table} t WHERE t.{link.Column} = {{1}} AND {sameAs})";
            var held = await db.Database.SqlQueryRaw<TwinRow>(
                ListSql.Of($"SELECT r.id AS \"Id\", {twinTest} AS \"Twin\" FROM {link.Table} r WHERE r.{link.Column} = {{0}} ORDER BY r.id FOR UPDATE OF r"),
                source, target).ToListAsync(ct);
            var moving = held.Where(r => !r.Twin).Select(r => r.Id).ToList();
            var twins = held.Where(r => r.Twin).Select(r => r.Id).ToList();
            async Task Write()
            {
                if (twins.Count > 0) await db.Database.ExecuteSqlRawAsync(ListSql.Of($"DELETE FROM {link.Table} WHERE id = ANY({{0}})"), [twins.ToArray()], ct);
                if (moving.Count > 0)
                    await db.Database.ExecuteSqlRawAsync(ListSql.Of($"UPDATE {link.Table} SET {link.Column} = {{0}} WHERE id = ANY({{1}})"), [target, moving.ToArray()], ct);
            }
            if (link.Watch) await Door(db, "watch", Write, ct);
            else await Write();
            moves[link.Table] = new Moved([.. moving.Select(id => id.ToString())], [.. twins.Select(id => id.ToString())]);
        }
        return moves;
    }

    private sealed record TwinRow(Guid Id, bool Twin);
}
