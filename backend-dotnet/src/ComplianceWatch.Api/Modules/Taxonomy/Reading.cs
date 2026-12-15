using ComplianceWatch.Data;
using ComplianceWatch.Platform.Auth;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>One label row: a translation of a value or term into one content language (D-12).</summary>
internal sealed record LabelRow(string Language, string Text, bool IsOriginal, bool IsMachine);

/// <summary>Every label of some rows of one list, grouped by the row it belongs to (I18N-01).</summary>
internal sealed class Labels(Dictionary<Guid, List<LabelRow>> byRow)
{
    public Dictionary<string, string> Texts(Guid id) =>
        byRow.TryGetValue(id, out var rows) ? rows.ToDictionary(r => r.Language, r => r.Text) : [];

    public string? Original(Guid id) => byRow.GetValueOrDefault(id)?.FirstOrDefault(r => r.IsOriginal)?.Language;

    public List<string> Machine(Guid id) => byRow.GetValueOrDefault(id)?.Where(r => r.IsMachine).Select(r => r.Language).ToList() ?? [];

    /// <summary>`{table}_label` rows for <paramref name="ids"/>, joined on <paramref name="owner"/> (`vocabulary_id`, or `term_id` for terms).</summary>
    public static async Task<Labels> For(AppDb db, string table, IEnumerable<Guid> ids, CancellationToken ct, string owner = "vocabulary_id")
    {
        var wanted = ids.Distinct().ToArray();
        var byRow = new Dictionary<Guid, List<LabelRow>>();
        if (wanted.Length == 0) return new Labels(byRow);
        var rows = await db.Rows($"SELECT {owner}, language, text, is_original, is_machine FROM {table}_label WHERE {owner} = ANY($1) ORDER BY language",
            [wanted], r => (Id: r.GetGuid(0), Row: new LabelRow(r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetBoolean(4))), ct);
        foreach (var (id, row) in rows)
        {
            if (!byRow.TryGetValue(id, out var list)) byRow[id] = list = [];
            list.Add(row);
        }
        return new Labels(byRow);
    }
}

internal static class Reading
{
    public const string Fallback = "en";

    /// <summary>
    /// The one label resolver: the first language of <paramref name="order"/> with a label,
    /// then the original, then any label, then the key itself (never an empty string).
    /// </summary>
    public static string LabelOf(IReadOnlyDictionary<string, string> labels, IReadOnlyList<string> order, string? original, string key)
    {
        foreach (var code in order)
            if (labels.TryGetValue(code, out var text) && text.Length > 0) return text;
        if (original is not null && labels.TryGetValue(original, out var first) && first.Length > 0) return first;
        return labels.Values.FirstOrDefault(t => t.Length > 0) ?? key;
    }

    /// <summary>The caller's language order: their own locale, the organisation's default language, then English.</summary>
    public static async Task<List<string>> LanguageOrder(AppDb db, Caller caller, CancellationToken ct)
    {
        var order = new List<string>();
        if (caller.UserId is Guid userId)
        {
            order.AddRange(await db.Rows("SELECT l.key FROM app_user u JOIN language l ON l.id = u.locale_id WHERE u.id = $1",
                [userId], r => r.GetString(0), ct));
        }
        order.AddRange(await db.Rows("SELECT l.key FROM organisation o JOIN language l ON l.id = o.default_language_id ORDER BY o.created LIMIT 1",
            [], r => r.GetString(0), ct));
        if (!order.Contains(Fallback)) order.Add(Fallback);
        return order.Distinct().ToList();
    }

    public static string Camel(string snake)
    {
        var parts = snake.Split('_');
        return parts[0] + string.Concat(parts.Skip(1).Select(p => p.Length == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));
    }
}
