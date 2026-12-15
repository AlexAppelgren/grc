using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// Small text rules the proposals app shares with the library in Django (apps/library/logic.py,
/// recurrence.py, short_names.py, django's slugify). They live here until the library port owns
/// them; dedupe then.
/// </summary>
internal static partial class TextRules
{
    // --- Links ---
    /// <summary>An https link, the one shape a source of a new record takes (Django's URLValidator, https only).</summary>
    public static bool IsLink(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 2048 && !value.Any(char.IsWhiteSpace)
        && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Length > 0 && (uri.Host.Contains('.', StringComparison.Ordinal) || uri.Host == "localhost");

    // --- Keys ---
    /// <summary>Django's slugify: ASCII, lowercase, words joined by hyphens.</summary>
    public static string Slugify(string value)
    {
        var ascii = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormKD))
            if (c < 128) ascii.Append(c);
        var cleaned = NotWord().Replace(ascii.ToString().ToLowerInvariant(), "");
        return Dashes().Replace(cleaned, "-").Trim('-', '_');
    }

    /// <summary>A key is its own slug, with underscores, at most 80 characters (`key_for`).</summary>
    public static bool IsOwnKey(string key) => key.Length is > 0 and <= 80 && Slugify(key).Replace('-', '_') == key;

    [GeneratedRegex(@"[^\w\s-]")]
    private static partial Regex NotWord();

    [GeneratedRegex(@"[-\s]+")]
    private static partial Regex Dashes();

    // --- Law text (apps/library/logic.py) ---
    /// <summary>The languages an authority itself publishes beside the original (D-142).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> OfficialBeside = new Dictionary<string, string[]> { ["fi"] = ["sv"] };

    public static (bool IsOriginal, bool IsMachine) LawTextMarks(string language, string original, bool markedMachine)
    {
        if (language == original) return (true, false);
        return (false, markedMachine || !OfficialBeside.GetValueOrDefault(original, []).Contains(language));
    }

    // --- Sentence diff ---
    private static readonly HashSet<string> Abbreviations = ["kap.", "art.", "p.", "nr.", "t.ex.", "bl.a.", "m.m.", "jfr.", "e.g.", "i.e."];

    [GeneratedRegex(@"(?<!\S)(\S*?[.!?])\s+")]
    private static partial Regex SentenceEnd();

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

    /// <summary>Sentence by sentence, as difflib's SequenceMatcher pairs them; whole texts past the caps.</summary>
    public static List<(string Op, string Text)> SentenceDiff(string old, string @new, ProposalsSettings settings)
    {
        if (Math.Max(old.Length, @new.Length) > settings.LibraryTextMaxChars) return WholeText(old, @new);
        var before = SplitSentences(old);
        var after = SplitSentences(@new);
        if (before.SequenceEqual(after)) return before.Select(s => ("equal", s)).ToList();
        if (Math.Max(before.Count, after.Count) > settings.DiffMaxSentences) return WholeText(old, @new);
        var segments = new List<(string, string)>();
        int i = 0, j = 0;
        foreach (var (a, b, size) in MatchingBlocks(before, 0, before.Count, after, 0, after.Count).Append((before.Count, after.Count, 0)))
        {
            segments.AddRange(before[i..a].Select(s => ("delete", s)));
            segments.AddRange(after[j..b].Select(s => ("insert", s)));
            segments.AddRange(before[a..(a + size)].Select(s => ("equal", s)));
            i = a + size;
            j = b + size;
        }
        return segments;
    }

    private static IEnumerable<(int A, int B, int Size)> MatchingBlocks(List<string> a, int alo, int ahi, List<string> b, int blo, int bhi)
    {
        int bestI = alo, bestJ = blo, best = 0;
        for (var i = alo; i < ahi; i++)
            for (var j = blo; j < bhi; j++)
            {
                var k = 0;
                while (i + k < ahi && j + k < bhi && a[i + k] == b[j + k]) k++;
                if (k > best) (bestI, bestJ, best) = (i, j, k);
            }
        if (best == 0) yield break;
        foreach (var block in MatchingBlocks(a, alo, bestI, b, blo, bestJ)) yield return block;
        yield return (bestI, bestJ, best);
        foreach (var block in MatchingBlocks(a, bestI + best, ahi, b, bestJ + best, bhi)) yield return block;
    }

    private static List<(string, string)> WholeText(string old, string @new)
    {
        var (before, after) = (old.Trim(), @new.Trim());
        if (before == after) return before.Length > 0 ? [("equal", before)] : [];
        return new List<(string, string)> { ("delete", before), ("insert", after) }.Where(s => s.Item2.Length > 0).ToList();
    }

    // --- Short names (apps/library/short_names.py, D-133) ---
    [GeneratedRegex(@"^(?<kind>[A-ZÆØÅ]{2,4}) nr\.? (?<number>\d+) af \d{1,2}/\d{1,2}/(?<year>\d{4})$")]
    private static partial Regex Danish();

    [GeneratedRegex(@"\((?<union>EU|EC|EEC)\)(?: No)? (?<number>\d+/\d+)$")]
    private static partial Regex UnionAct();

    [GeneratedRegex(@"Directive (?<number>\d{4}/\d+)/(?<union>EU|EC|EEC)$")]
    private static partial Regex UnionDirective();

    [GeneratedRegex(@"^CELEX 3(?<year>\d{4})[RLD](?<number>\d{4})$")]
    private static partial Regex Celex();

    public static string ShownShortName(string shortName, string officialRef, int maxWords)
    {
        static int Words(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        if (Words(shortName) <= maxWords) return shortName;
        var reference = officialRef.Trim();
        if (Danish().Match(reference) is { Success: true } d) return $"{d.Groups["kind"].Value} {d.Groups["number"].Value}/{d.Groups["year"].Value}";
        if ((UnionAct().Match(reference) is { Success: true } u ? u : UnionDirective().Match(reference)) is { Success: true } union)
            return $"{union.Groups["union"].Value} {union.Groups["number"].Value}";
        if (Celex().Match(reference) is { Success: true } c)
            return $"EU {c.Groups["year"].Value}/{int.Parse(c.Groups["number"].Value, CultureInfo.InvariantCulture)}";
        if (reference.Length > 0 && Words(reference) <= maxWords) return reference;
        return shortName;
    }
}

/// <summary>
/// Recurrence rules (REG-07, apps/library/recurrence.py): one RRULE line of FREQ and the BY
/// parts, stored in one spelling, accepted only when it falls due at least once and at most
/// RECURRENCE_MAX_OCCURRENCES times in the ten years from today. Expanded the way dateutil
/// expands it, period by period.
/// </summary>
internal static partial class Recurrence
{
    private const int RuleMaxChars = 500;
    private static readonly string[] Frequencies = ["DAILY", "MONTHLY", "WEEKLY", "YEARLY"];
    private static readonly string[] Parts = ["BYDAY", "BYMONTH", "BYMONTHDAY", "BYSETPOS", "BYWEEKNO", "BYYEARDAY", "COUNT", "FREQ", "INTERVAL", "UNTIL", "WKST"];
    private static readonly string[] Days = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];

    [GeneratedRegex(@"^[A-Z0-9=;,+\-]+$")]
    private static partial Regex Characters();

    [GeneratedRegex(@"^[1-9][0-9]{0,3}$")]
    private static partial Regex Positive();

    [GeneratedRegex(@"^([+-]?)(\d{1,2})?(MO|TU|WE|TH|FR|SA|SU)$")]
    private static partial Regex WeekDay();

    [GeneratedRegex(@"^(\d{8})(T\d{6}Z?)?$")]
    private static partial Regex Until();

    private static ProblemException Refused(string rule, string why) =>
        Problems.Of("invalid_recurrence", $"'{rule}' is not a recurrence rule: {why}");

    public static string Normalised(string rule, out Dictionary<string, string> parts)
    {
        var text = rule.Trim().ToUpperInvariant();
        if (text.StartsWith("RRULE:", StringComparison.Ordinal)) text = text[6..];
        if (text.Length == 0 || text.Length > RuleMaxChars || !Characters().IsMatch(text))
            throw Refused(rule, $"write one RRULE line of at most {RuleMaxChars} characters, such as FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=31.");
        parts = new Dictionary<string, string>();
        foreach (var part in text.Split(';'))
        {
            var cut = part.IndexOf('=', StringComparison.Ordinal);
            var (name, value) = cut < 0 ? (part, "") : (part[..cut], part[(cut + 1)..]);
            if (!Parts.Contains(name) || value.Length == 0 || !parts.TryAdd(name, value))
                throw Refused(rule, $"use each of {string.Join(", ", Parts)} at most once, each with a value.");
        }
        if (!Frequencies.Contains(parts.GetValueOrDefault("FREQ")))
            throw Refused(rule, $"FREQ is one of {string.Join(", ", Frequencies)}; a duty falls due on a day.");
        foreach (var name in new[] { "INTERVAL", "COUNT" })
            if (parts.TryGetValue(name, out var n) && !Positive().IsMatch(n))
                throw Refused(rule, "INTERVAL and COUNT are whole numbers from 1 to 9999.");
        if (parts.ContainsKey("COUNT") && parts.ContainsKey("UNTIL")) throw Refused(rule, "give COUNT or UNTIL, not both.");
        return text;
    }

    /// <summary>The rule in its one spelling, or 422 `invalid_recurrence`.</summary>
    public static string Validated(string rule, DateOnly start, int cap)
    {
        if (Expand(rule, start, start.AddYears(10).AddDays(-1), cap).Count == 0)
            throw Problems.Of("invalid_recurrence", $"'{rule}' never falls due in the next ten years.");
        return Normalised(rule, out _);
    }

    public static List<DateOnly> Expand(string rule, DateOnly start, DateOnly end, int cap)
    {
        Normalised(rule, out var parts);
        var bad = Refused(rule, "check each part's value against RFC 5545.");
        List<int> Ints(string name, int max, bool signed)
        {
            if (!parts.TryGetValue(name, out var raw)) return [];
            var values = new List<int>();
            foreach (var item in raw.Split(','))
            {
                if (!int.TryParse(item, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) || v == 0 || Math.Abs(v) > max || (!signed && v < 0))
                    throw bad;
                values.Add(v);
            }
            return values;
        }
        var freq = parts["FREQ"];
        var interval = parts.TryGetValue("INTERVAL", out var iv) ? int.Parse(iv, CultureInfo.InvariantCulture) : 1;
        int? count = parts.TryGetValue("COUNT", out var cv) ? int.Parse(cv, CultureInfo.InvariantCulture) : null;
        var last = end;
        if (parts.TryGetValue("UNTIL", out var until))
        {
            var m = Until().Match(until);
            if (!m.Success || !DateOnly.TryParseExact(m.Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var u)) throw bad;
            if (u < last) last = u;
        }
        var wkst = parts.TryGetValue("WKST", out var ws) ? Array.IndexOf(Days, ws) : 0;
        if (wkst < 0) throw bad;
        var byMonth = Ints("BYMONTH", 12, false);
        var byMonthDay = Ints("BYMONTHDAY", 31, true);
        var byYearDay = Ints("BYYEARDAY", 366, true);
        var byWeekNo = Ints("BYWEEKNO", 53, true);
        var bySetPos = Ints("BYSETPOS", 366, true);
        var byDay = new List<(int N, int Day)>();
        if (parts.TryGetValue("BYDAY", out var bd))
            foreach (var item in bd.Split(','))
            {
                var m = WeekDay().Match(item);
                if (!m.Success) throw bad;
                var n = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
                if (m.Groups[2].Success && (n == 0 || n > 53)) throw bad;
                if (m.Groups[1].Value == "-") n = -n;
                byDay.Add((freq is "MONTHLY" or "YEARLY" ? n : 0, Array.IndexOf(Days, m.Groups[3].Value)));
            }
        if (byWeekNo.Count == 0 && byYearDay.Count == 0 && byMonthDay.Count == 0 && byDay.Count == 0)
        {
            switch (freq)
            {
                case "YEARLY":
                    if (byMonth.Count == 0) byMonth.Add(start.Month);
                    byMonthDay.Add(start.Day);
                    break;
                case "MONTHLY":
                    byMonthDay.Add(start.Day);
                    break;
                case "WEEKLY":
                    byDay.Add((0, Weekday(start)));
                    break;
            }
        }

        var days = new List<DateOnly>();
        if (last < start) return days;
        var filed = 0;
        for (var k = 0; ; k++)
        {
            var (from, to) = freq switch
            {
                "DAILY" => (start.AddDays(k * interval), start.AddDays(k * interval)),
                "WEEKLY" => WeekOf(start.AddDays(-((Weekday(start) - wkst + 7) % 7)).AddDays(7 * k * interval)),
                "MONTHLY" => MonthOf(new DateOnly(start.Year, start.Month, 1).AddMonths(k * interval)),
                _ => (new DateOnly(start.Year + k * interval, 1, 1), new DateOnly(start.Year + k * interval, 12, 31)),
            };
            if (from > last || from.Year > 9000) break;
            var set = new List<DateOnly>();
            for (var d = from; d <= to; d = d.AddDays(1))
                if (Matches(d, freq, byMonth, byMonthDay, byYearDay, byWeekNo, byDay, wkst)) set.Add(d);
            if (bySetPos.Count > 0)
                set = bySetPos.Select(p => p > 0 ? p - 1 : set.Count + p).Where(p => p >= 0 && p < set.Count).Distinct().Order().Select(p => set[p]).ToList();
            foreach (var d in set)
            {
                if (d < start) continue;
                if (d > last || (count is not null && filed >= count)) return days;
                filed++;
                if (days.Count == cap)
                    throw Problems.Of("invalid_recurrence", $"'{rule}' falls due more than {cap} times in ten years: a duty recurs at most that often.");
                days.Add(d);
            }
        }
        return days;
    }

    private static (DateOnly, DateOnly) WeekOf(DateOnly first) => (first, first.AddDays(6));

    private static (DateOnly, DateOnly) MonthOf(DateOnly first) => (first, first.AddMonths(1).AddDays(-1));

    private static int Weekday(DateOnly d) => ((int)d.DayOfWeek + 6) % 7;

    private static bool Matches(DateOnly d, string freq, List<int> byMonth, List<int> byMonthDay, List<int> byYearDay, List<int> byWeekNo, List<(int N, int Day)> byDay, int wkst)
    {
        if (byMonth.Count > 0 && !byMonth.Contains(d.Month)) return false;
        var monthDays = DateTime.DaysInMonth(d.Year, d.Month);
        if (byMonthDay.Count > 0 && !byMonthDay.Any(n => n > 0 ? d.Day == n : d.Day == monthDays + 1 + n)) return false;
        var yearDays = DateTime.IsLeapYear(d.Year) ? 366 : 365;
        if (byYearDay.Count > 0 && !byYearDay.Any(n => n > 0 ? d.DayOfYear == n : d.DayOfYear == yearDays + 1 + n)) return false;
        if (byWeekNo.Count > 0)
        {
            var (week, weeks) = WeekNumber(d, wkst);
            if (week == 0 || !byWeekNo.Any(n => n > 0 ? week == n : week == weeks + 1 + n)) return false;
        }
        if (byDay.Count == 0) return true;
        var weekday = Weekday(d);
        foreach (var (n, day) in byDay)
        {
            if (day != weekday) continue;
            if (n == 0) return true;
            var inMonth = freq == "MONTHLY" || byMonth.Count > 0;
            var (index, total) = inMonth ? (((d.Day - 1) / 7) + 1, ((monthDays - d.Day) / 7) + ((d.Day - 1) / 7) + 1)
                                         : (((d.DayOfYear - 1) / 7) + 1, ((yearDays - d.DayOfYear) / 7) + ((d.DayOfYear - 1) / 7) + 1);
            if (n > 0 ? index == n : total + 1 + n == index) return true;
        }
        return false;
    }

    private static (int Week, int Weeks) WeekNumber(DateOnly d, int wkst)
    {
        DateOnly FirstWeek(int year)
        {
            var jan1 = new DateOnly(year, 1, 1);
            var offset = (Weekday(jan1) - wkst + 7) % 7;
            return offset <= 3 ? jan1.AddDays(-offset) : jan1.AddDays(7 - offset);
        }
        var first = FirstWeek(d.Year);
        if (d < first) return (0, 0);
        var weeks = (FirstWeek(d.Year + 1).DayNumber - first.DayNumber) / 7;
        var week = ((d.DayNumber - first.DayNumber) / 7) + 1;
        return week > weeks ? (0, 0) : (week, weeks);
    }
}
