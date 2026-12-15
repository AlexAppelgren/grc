using System.Text.Json;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// Turns a supervisor's own wording in its public register into scope terms (D-121), from
/// the mapping the Taxonomy module carries (register_terms.json), read once and checked: a mapping that is not the
/// shape read here refuses to load rather than map part of a register.
/// </summary>
public static partial class RegisterTerms
{
    private sealed record Mapping(Dictionary<string, (string, string)[]> Categories, (string Phrase, (string, string)[] Terms, bool Exact)[] Licences);

    /// <summary>What a supervisor's register says about one company, the parts read here.</summary>
    public sealed record Facts(bool Listed, string MainBusiness, IReadOnlyList<string> OtherBusinesses, IReadOnlyList<string> Licences);

    [GeneratedRegex("^([a-z][a-z0-9_]*):([a-z0-9][a-z0-9_]*)$")]
    private static partial Regex Term();

    private static readonly Lazy<Dictionary<string, Mapping>> Mappings = new(Load);

    private static (string, string)[] Terms(JsonElement terms, string where) =>
        terms.ValueKind != JsonValueKind.Array ? throw new InvalidOperationException($"register_terms.json: {where} needs a list of terms")
        : [.. terms.EnumerateArray().Select(t => Term().Match(t.GetString() ?? "") is { Success: true } m
            ? (m.Groups[1].Value, m.Groups[2].Value)
            : throw new InvalidOperationException($"register_terms.json: {where} holds a term that is not dimension:key"))];

    private static Dictionary<string, Mapping> Load()
    {
        using var raw = JsonDocument.Parse(Taxonomy.RegisterTermsJson.Text);
        var mappings = new Dictionary<string, Mapping>();
        foreach (var authority in raw.RootElement.EnumerateObject().Where(p => p.Name != "about"))
        {
            if (!authority.Value.TryGetProperty("categories", out var categories) || categories.ValueKind != JsonValueKind.Object
                || !authority.Value.TryGetProperty("licences", out var licences) || licences.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException($"register_terms.json: {authority.Name} must hold `categories` and `licences`");
            var rules = licences.EnumerateArray().Select(rule =>
            {
                var exact = rule.TryGetProperty("equals", out var code);
                var phrase = exact ? code.GetString() : rule.TryGetProperty("contains", out var part) ? part.GetString() : null;
                if (string.IsNullOrWhiteSpace(phrase))
                    throw new InvalidOperationException($"register_terms.json: every licence rule of {authority.Name} needs a phrase in `contains` or a code in `equals`");
                return (phrase.Trim().ToLowerInvariant(), Terms(rule.GetProperty("terms"), $"{authority.Name} licence {phrase}"), exact);
            }).ToArray();
            mappings[authority.Name] = new Mapping(
                categories.EnumerateObject().ToDictionary(c => c.Name, c => Terms(c.Value, $"{authority.Name} category {c.Name}")), rules);
        }
        return mappings;
    }

    /// <summary>The facts stored on a register entry, camelCase JSON.</summary>
    public static Facts Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        IEnumerable<JsonElement> List(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
        return new Facts(root.TryGetProperty("listed", out var listed) && listed.ValueKind == JsonValueKind.True, Text(root, "mainBusiness"),
            [.. List("otherBusinesses").Select(e => e.GetString() ?? "")], [.. List("licences").Select(e => Text(e, "text"))]);
    }

    private static (string, string)[]? LicenceTerms(Mapping mapping, string text)
    {
        var line = text.Trim().ToLowerInvariant();
        var hits = mapping.Licences.Where(r => r.Exact ? r.Phrase == line : line.Contains(r.Phrase, StringComparison.Ordinal)).ToList();
        return hits.Count == 0 ? null : [.. hits.SelectMany(h => h.Terms)];
    }

    /// <summary>
    /// Every business name and licence line with the (dimension, key) pairs it gives, each once,
    /// in the register's order; null for wording the mapping does not know, none for a company
    /// the register no longer lists.
    /// </summary>
    public static List<(string Line, (string Dimension, string Key)[]? Terms)> LineTerms(string authority, Facts facts)
    {
        var mapping = Mappings.Value.GetValueOrDefault(authority) ?? new Mapping([], []);
        var lines = facts.OtherBusinesses.Prepend(facts.MainBusiness).Where(n => n.Length > 0)
            .Select(name => (name, mapping.Categories.GetValueOrDefault(name)))
            .Concat(facts.Licences.Select(text => (text, LicenceTerms(mapping, text))));
        return [.. lines.Select(l => (l.Item1, l.Item2 is null ? null : facts.Listed ? l.Item2.Distinct().ToArray() : Array.Empty<(string, string)>()))];
    }

    /// <summary>(dimension key, term key) to the register lines that give the term, in the register's order; empty for a company no longer listed.</summary>
    public static Dictionary<(string Dimension, string Key), List<string>> Sources(string authority, Facts facts)
    {
        var sources = new Dictionary<(string, string), List<string>>();
        if (!facts.Listed) return sources;
        var mapping = Mappings.Value.GetValueOrDefault(authority) ?? new Mapping([], []);
        foreach (var name in facts.OtherBusinesses.Prepend(facts.MainBusiness))
            foreach (var term in mapping.Categories.GetValueOrDefault(name) ?? [])
                (sources.TryGetValue(term, out var lines) ? lines : sources[term] = []).Add(name);
        foreach (var licence in facts.Licences)
            foreach (var term in LicenceTerms(mapping, licence) ?? [])
                (sources.TryGetValue(term, out var lines) ? lines : sources[term] = []).Add(licence);
        return sources;
    }
}
