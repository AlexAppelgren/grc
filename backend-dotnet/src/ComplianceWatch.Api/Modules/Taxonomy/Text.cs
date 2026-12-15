using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>Keys made from labels, and the edit similarity that tells a typo from a different value.</summary>
internal static partial class Text
{
    public const int KeyMaxChars = 80;

    [GeneratedRegex(@"[^\w\s-]")]
    private static partial Regex NotSlug();

    [GeneratedRegex(@"[-\s]+")]
    private static partial Regex Separators();

    /// <summary>A key as Django's slugify made it, with underscores: ASCII, lower case, words joined by `_`.</summary>
    public static string Slug(string value)
    {
        var ascii = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormKD))
            if (c < 128) ascii.Append(c);
        var cleaned = NotSlug().Replace(ascii.ToString().ToLowerInvariant(), "");
        return Separators().Replace(cleaned, "-").Trim('-', '_').Replace('-', '_');
    }

    /// <summary>
    /// The immutable key (playbook 4.3): given, or made from the English label, else the first
    /// label, cut to 80 characters. A key given longer than that is refused rather than cut.
    /// </summary>
    public static string KeyFor(IReadOnlyDictionary<string, string> labels, string? key)
    {
        string candidate;
        if (!string.IsNullOrEmpty(key))
        {
            candidate = Slug(key);
            if (candidate.Length > KeyMaxChars)
                throw Platform.Http.Problems.Invalid("key", "too_long", $"key: a key is at most {KeyMaxChars} characters; shorten it.");
        }
        else
        {
            var source = labels.TryGetValue("en", out var en) ? en : labels.Values.First();
            var slug = Slug(source);
            candidate = (slug.Length > KeyMaxChars ? slug[..KeyMaxChars] : slug).TrimEnd('_');
        }
        if (candidate.Length == 0)
            throw Platform.Http.Problems.Invalid("key", "required", "That label makes no key; give the value a key.");
        return candidate;
    }

    /// <summary>difflib's SequenceMatcher(None, a, b).ratio(): twice the matched characters over both lengths.</summary>
    public static double Ratio(string a, string b)
    {
        if (a.Length + b.Length == 0) return 1.0;
        return 2.0 * Matched(a, 0, a.Length, b, 0, b.Length) / (a.Length + b.Length);
    }

    private static int Matched(string a, int alo, int ahi, string b, int blo, int bhi)
    {
        if (alo >= ahi || blo >= bhi) return 0;
        int besti = alo, bestj = blo, best = 0;
        var previous = new int[bhi - blo + 1];
        for (var i = alo; i < ahi; i++)
        {
            var current = new int[bhi - blo + 1];
            for (var j = blo; j < bhi; j++)
            {
                if (a[i] != b[j]) continue;
                var k = current[j - blo + 1] = previous[j - blo] + 1;
                if (k > best) (besti, bestj, best) = (i - k + 1, j - k + 1, k);
            }
            previous = current;
        }
        if (best == 0) return 0;
        return best + Matched(a, alo, besti, b, blo, bestj) + Matched(a, besti + best, ahi, b, bestj + best, bhi);
    }

    public static string Fold(string text) => text.Trim().ToLower(CultureInfo.InvariantCulture);
}
