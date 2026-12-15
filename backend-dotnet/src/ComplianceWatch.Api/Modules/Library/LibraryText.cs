using System.Globalization;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Library;

/// <summary>
/// The library's thresholds (Django's LIBRARY_* settings), read from the same environment
/// variables with the same defaults and bounds. A value out of bounds stops the boot.
/// </summary>
public sealed record LibrarySettings(int DiffMaxSentences, int TextMaxChars, int TermFilterMax, int ShortNameMaxWords, int ReportTextMaxChars)
{
    public static LibrarySettings Load(IConfiguration config)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }

        return new LibrarySettings(
            Int("LIBRARY_DIFF_MAX_SENTENCES", 50, 1, 200),
            Int("LIBRARY_TEXT_MAX_CHARS", 20000, 1, 1_000_000),
            Int("LIBRARY_TERM_FILTER_MAX", 20, 1, 100),
            Int("INSTRUMENT_SHORT_NAME_MAX_WORDS", 3, 1, 20),
            Int("LIBRARY_REPORT_TEXT_MAX_CHARS", 4000, 1, 100_000));
    }
}

/// <summary>One language's text of a record: a title, a summary or a provision's words.</summary>
public sealed record TextRow(string Language, string Text, bool IsOriginal, bool IsMachine);

/// <summary>A version of an obligation or a provision, as "as of" reads it.</summary>
public interface IVersioned
{
    int VersionNumber { get; }
    DateOnly? EffectiveFrom { get; }
}

/// <summary>The pure rules of the library reads: "as of", the law's own words, the diff and the shown short name.</summary>
public static partial class LibraryText
{
    /// <summary>
    /// The version in force on <paramref name="on"/> (AC-INV1): the latest effective date on or
    /// before it, a null meaning since always; on a tie the later version number is the
    /// correction and wins. Null when every version starts later.
    /// </summary>
    public static T? InForce<T>(IEnumerable<T> versions, DateOnly on) where T : class, IVersioned =>
        versions.Where(v => v.EffectiveFrom is null || v.EffectiveFrom <= on)
            .OrderByDescending(v => v.EffectiveFrom ?? DateOnly.MinValue).ThenByDescending(v => v.VersionNumber)
            .FirstOrDefault();

    /// <summary>The next version to take effect after <paramref name="on"/>.</summary>
    public static T? Upcoming<T>(IEnumerable<T> versions, DateOnly on) where T : class, IVersioned =>
        versions.Where(v => v.EffectiveFrom is { } from && from > on)
            .OrderBy(v => v.EffectiveFrom).ThenBy(v => v.VersionNumber).FirstOrDefault();

    /// <summary>
    /// The text in the first language of <paramref name="order"/> that has one, then the
    /// original, then any (INV-05). Null when there is none.
    /// </summary>
    public static LocalizedText? Localized(IEnumerable<TextRow> rows, IReadOnlyList<string> order)
    {
        var byLanguage = new Dictionary<string, TextRow>(StringComparer.Ordinal);
        foreach (var row in rows) byLanguage[row.Language] = row;
        var chosen = order.Where(byLanguage.ContainsKey).Select(code => byLanguage[code]).FirstOrDefault()
                     ?? byLanguage.Values.FirstOrDefault(r => r.IsOriginal)
                     ?? byLanguage.Values.FirstOrDefault();
        return chosen is null ? null : Of(chosen);
    }

    public static LocalizedText Of(TextRow row) => new(row.Text, row.Language, row.IsOriginal, row.IsMachine);

    /// <summary>The one label resolver: the reader's languages, then the original, then any label, then the key.</summary>
    public static string LabelOf(IReadOnlyDictionary<string, string> labels, IReadOnlyList<string> order, string? original, string key)
    {
        foreach (var code in order)
            if (labels.TryGetValue(code, out var text) && text.Length > 0) return text;
        if (original is not null && labels.TryGetValue(original, out var originalText) && originalText.Length > 0) return originalText;
        return labels.Values.FirstOrDefault(t => t.Length > 0) ?? key;
    }

    // The languages an authority itself publishes its law in beside the original (D-142).
    private static readonly Dictionary<string, string[]> OfficialBeside = new(StringComparer.Ordinal) { ["fi"] = ["sv"] };

    /// <summary>
    /// A provision version's texts as they are read (INV-05, D-142): the original is the
    /// language the authority published in, a language it also publishes in is official
    /// (neither original nor machine) unless marked machine-made, and every other language is
    /// a machine translation whatever was stored. Without an original row the flags stay as stored.
    /// </summary>
    public static List<TextRow> LawRead(IEnumerable<TextRow> rows)
    {
        var held = rows.ToList();
        var original = held.FirstOrDefault(r => r.IsOriginal)?.Language;
        if (original is null) return held;
        return held.Select(r => r.Language == original
            ? r with { IsOriginal = true, IsMachine = false }
            : r with { IsOriginal = false, IsMachine = r.IsMachine || !OfficialBeside.GetValueOrDefault(original, []).Contains(r.Language) }).ToList();
    }

    /// <summary>Every language of a provision version's words, the original first, then by language key.</summary>
    public static List<LocalizedText> LawTexts(IEnumerable<TextRow> rows) =>
        LawRead(rows).OrderBy(r => r.IsOriginal ? 0 : 1).ThenBy(r => r.Language, StringComparer.Ordinal).Select(Of).ToList();

    // --- "Show what changed" (INV-04): sentence level, pure, never logged ---

    private static readonly HashSet<string> Abbreviations = new(StringComparer.Ordinal) { "kap.", "art.", "p.", "nr.", "t.ex.", "bl.a.", "m.m.", "jfr.", "e.g.", "i.e." };

    [GeneratedRegex(@"(?<!\S)(\S*?[.!?])\s+")]
    private static partial Regex SentenceEnd();

    /// <summary>
    /// A sentence ends at ".", "!" or "?" followed by white space and an upper-case letter, so
    /// never before a digit or "§", inside a Danish date, or after a legal abbreviation.
    /// </summary>
    public static List<string> SplitSentences(string text)
    {
        var sentences = new List<string>();
        var start = 0;
        foreach (Match end in SentenceEnd().Matches(text))
        {
            var word = end.Groups[1].Value.TrimStart('(').ToLowerInvariant();
            var after = end.Index + end.Length;
            if (after < text.Length && char.IsUpper(text[after]) && !Abbreviations.Contains(word))
            {
                sentences.Add(text[start..(end.Groups[1].Index + end.Groups[1].Length)].Trim());
                start = after;
            }
        }
        var rest = text[start..].Trim();
        if (rest.Length > 0) sentences.Add(rest);
        return sentences;
    }

    /// <summary>
    /// The two texts sentence by sentence: a changed sentence is a delete then an insert. Above
    /// LIBRARY_TEXT_MAX_CHARS or LIBRARY_DIFF_MAX_SENTENCES the whole old text is one delete and
    /// the new one one insert, so hostile input stays cheap.
    /// </summary>
    public static List<DiffSegment> SentenceDiff(string old, string @new, LibrarySettings limits)
    {
        if (Math.Max(old.Length, @new.Length) > limits.TextMaxChars) return WholeText(old, @new);
        var before = SplitSentences(old);
        var after = SplitSentences(@new);
        if (before.SequenceEqual(after, StringComparer.Ordinal)) return before.Select(s => new DiffSegment("equal", s)).ToList();
        if (Math.Max(before.Count, after.Count) > limits.DiffMaxSentences) return WholeText(old, @new);
        var segments = new List<DiffSegment>();
        int i = 0, j = 0;
        foreach (var (a, b, size) in MatchingBlocks(before, after))
        {
            segments.AddRange(before.Skip(i).Take(a - i).Select(s => new DiffSegment("delete", s)));
            segments.AddRange(after.Skip(j).Take(b - j).Select(s => new DiffSegment("insert", s)));
            segments.AddRange(before.Skip(a).Take(size).Select(s => new DiffSegment("equal", s)));
            i = a + size;
            j = b + size;
        }
        return segments;
    }

    private static List<DiffSegment> WholeText(string old, string @new)
    {
        var (before, after) = (old.Trim(), @new.Trim());
        if (before == after) return before.Length > 0 ? [new DiffSegment("equal", before)] : [];
        return new[] { new DiffSegment("delete", before), new DiffSegment("insert", after) }.Where(s => s.Text.Length > 0).ToList();
    }

    /// <summary>
    /// Ratcliff and Obershelp's matching blocks (Python's SequenceMatcher without junk): the
    /// longest common run, then the same on each side of it, ending with the (len, len, 0) sentinel.
    /// </summary>
    private static List<(int A, int B, int Size)> MatchingBlocks(List<string> a, List<string> b)
    {
        var positions = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var k = 0; k < b.Count; k++)
        {
            if (!positions.TryGetValue(b[k], out var list)) positions[b[k]] = list = [];
            list.Add(k);
        }
        var blocks = new List<(int, int, int)>();
        var queue = new Stack<(int, int, int, int)>();
        queue.Push((0, a.Count, 0, b.Count));
        while (queue.Count > 0)
        {
            var (alo, ahi, blo, bhi) = queue.Pop();
            int besti = alo, bestj = blo, best = 0;
            var lengths = new Dictionary<int, int>();
            for (var x = alo; x < ahi; x++)
            {
                var next = new Dictionary<int, int>();
                foreach (var y in positions.GetValueOrDefault(a[x], []))
                {
                    if (y < blo) continue;
                    if (y >= bhi) break;
                    var size = next[y] = lengths.GetValueOrDefault(y - 1) + 1;
                    if (size > best) (besti, bestj, best) = (x - size + 1, y - size + 1, size);
                }
                lengths = next;
            }
            if (best == 0) continue;
            blocks.Add((besti, bestj, best));
            if (alo < besti && blo < bestj) queue.Push((alo, besti, blo, bestj));
            if (besti + best < ahi && bestj + best < bhi) queue.Push((besti + best, ahi, bestj + best, bhi));
        }
        blocks.Sort();
        var merged = new List<(int A, int B, int Size)>();
        foreach (var (x, y, size) in blocks)
        {
            if (merged.Count > 0 && merged[^1].A + merged[^1].Size == x && merged[^1].B + merged[^1].Size == y)
                merged[^1] = (merged[^1].A, merged[^1].B, merged[^1].Size + size);
            else merged.Add((x, y, size));
        }
        merged.Add((a.Count, b.Count, 0));
        return merged;
    }

    /// <summary>
    /// The diff in the first language both versions hold: <paramref name="lang"/>, then the
    /// reader's order, then an original before a translation, then by key. Machine translated
    /// when either side is. Null when the versions share no language.
    /// </summary>
    public static (string Language, bool IsMachine, List<DiffSegment> Segments)? VersionDiff(
        IEnumerable<TextRow> fromTexts, IEnumerable<TextRow> toTexts, IReadOnlyList<string> order, string? lang, LibrarySettings limits)
    {
        var before = new Dictionary<string, TextRow>(StringComparer.Ordinal);
        foreach (var t in fromTexts) before[t.Language] = t;
        var after = new Dictionary<string, TextRow>(StringComparer.Ordinal);
        foreach (var t in toTexts) after[t.Language] = t;
        var shared = before.Keys.Intersect(after.Keys).ToHashSet(StringComparer.Ordinal);
        var fallback = shared.OrderBy(k => before[k].IsOriginal || after[k].IsOriginal ? 0 : 1).ThenBy(k => k, StringComparer.Ordinal);
        var language = new[] { lang }.Concat(order).Concat(fallback).FirstOrDefault(k => k is not null && shared.Contains(k));
        if (language is null) return null;
        var (old, @new) = (before[language], after[language]);
        return (language, old.IsMachine || @new.IsMachine, SentenceDiff(old.Text, @new.Text, limits));
    }

    // --- The name an instrument goes by on screen: one to three words (D-133) ---

    [GeneratedRegex(@"^(?<kind>[A-ZÆØÅ]{2,4}) nr\.? (?<number>\d+) af \d{1,2}/\d{1,2}/(?<year>\d{4})$")]
    private static partial Regex Danish();

    [GeneratedRegex(@"\((?<union>EU|EC|EEC)\)(?: No)? (?<number>\d+/\d+)$")]
    private static partial Regex UnionAct();

    [GeneratedRegex(@"Directive (?<number>\d{4}/\d+)/(?<union>EU|EC|EEC)$")]
    private static partial Regex UnionDirective();

    [GeneratedRegex(@"^CELEX 3(?<year>\d{4})[RLD](?<number>\d{4})$")]
    private static partial Regex Celex();

    /// <summary>
    /// The short name when it is at most INSTRUMENT_SHORT_NAME_MAX_WORDS words, else a compact
    /// form of the official reference (BEK 330/2016, EU 2016/167), else the short name. Nothing is stored.
    /// </summary>
    public static string ShownShortName(string shortName, string officialRef, int maxWords)
    {
        if (Words(shortName) <= maxWords) return shortName;
        var reference = officialRef.Trim();
        if (Danish().Match(reference) is { Success: true } danish)
            return $"{danish.Groups["kind"].Value} {danish.Groups["number"].Value}/{danish.Groups["year"].Value}";
        var union = UnionAct().Match(reference);
        if (!union.Success) union = UnionDirective().Match(reference);
        if (union.Success) return $"{union.Groups["union"].Value} {union.Groups["number"].Value}";
        if (Celex().Match(reference) is { Success: true } celex)
            return $"EU {celex.Groups["year"].Value}/{int.Parse(celex.Groups["number"].Value, CultureInfo.InvariantCulture)}";
        if (reference.Length > 0 && Words(reference) <= maxWords) return reference;
        return shortName;
    }

    private static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    // An official number as references write it (2014/59, 575/2013), bounded so 2014/5 never matches 2014/59.
    [GeneratedRegex(@"(?<![\d/])(\d{1,4}/\d{1,4})(?![\d])")]
    private static partial Regex OfficialNumber();

    public static HashSet<string> Numbers(string text) =>
        OfficialNumber().Matches(text).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
}
