using System.Globalization;
using System.Text.RegularExpressions;
using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// RFC 5545 recurrence rules at the granularity of a day, as the library stores them on a
/// recurring duty (REG-07): the grammar library/recurrence.py admits, the defaults python-dateutil
/// takes from the start date, and the cap RECURRENCE_MAX_OCCURRENCES over a ten-year horizon.
/// A duty falls due on a day, so there is no time of day and no time zone in here.
/// </summary>
public static partial class Recurrence
{
    public const int RuleMaxChars = 500;
    public static readonly string[] Frequencies = ["DAILY", "WEEKLY", "MONTHLY", "YEARLY"];
    private static readonly string[] Parts = ["BYDAY", "BYMONTH", "BYMONTHDAY", "BYSETPOS", "BYWEEKNO", "BYYEARDAY", "COUNT", "FREQ", "INTERVAL", "UNTIL", "WKST"];
    private static readonly string[] Days = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];

    [GeneratedRegex("^[A-Z0-9=;,+\\-]+$")]
    private static partial Regex Characters();

    [GeneratedRegex("^[1-9][0-9]{0,3}$")]
    private static partial Regex Positive();

    [GeneratedRegex("^([+-]?[0-9]{1,2})?(MO|TU|WE|TH|FR|SA|SU)$")]
    private static partial Regex Weekday();

    [GeneratedRegex("^([0-9]{4})([0-9]{2})([0-9]{2})(T[0-9]{6}Z?)?$")]
    private static partial Regex Until();

    private static ProblemException Refused(string why) => Problems.Of("invalid_recurrence", $"That is not a recurrence rule: {why}");

    /// <summary>One RRULE line, upper-cased, checked against the grammar.</summary>
    public static Dictionary<string, string> Parse(string rule)
    {
        var text = rule.Trim().ToUpperInvariant();
        if (text.StartsWith("RRULE:", StringComparison.Ordinal)) text = text[6..];
        if (text.Length == 0 || text.Length > RuleMaxChars || !Characters().IsMatch(text))
            throw Refused($"write one RRULE line of at most {RuleMaxChars} characters, such as FREQ=YEARLY;BYMONTH=3;BYMONTHDAY=31.");
        var parts = new Dictionary<string, string>();
        foreach (var part in text.Split(';'))
        {
            var cut = part.IndexOf('=', StringComparison.Ordinal);
            var name = cut < 0 ? part : part[..cut];
            var value = cut < 0 ? "" : part[(cut + 1)..];
            if (!Parts.Contains(name) || value.Length == 0 || !parts.TryAdd(name, value))
                throw Refused($"use each of {string.Join(", ", Parts)} at most once, each with a value.");
        }
        if (!Frequencies.Contains(parts.GetValueOrDefault("FREQ")))
            throw Refused($"FREQ is one of {string.Join(", ", Frequencies.Order(StringComparer.Ordinal))}; a duty falls due on a day.");
        if (new[] { "INTERVAL", "COUNT" }.Any(n => parts.TryGetValue(n, out var v) && !Positive().IsMatch(v)))
            throw Refused("INTERVAL and COUNT are whole numbers from 1 to 9999.");
        if (parts.ContainsKey("COUNT") && parts.ContainsKey("UNTIL")) throw Refused("give COUNT or UNTIL, not both.");
        return parts;
    }

    private static int[] Numbers(Dictionary<string, string> parts, string name, int min, int max)
    {
        if (!parts.TryGetValue(name, out var raw)) return [];
        var values = new List<int>();
        foreach (var item in raw.Split(','))
        {
            if (!int.TryParse(item, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) || n == 0 || Math.Abs(n) > max || (min > 0 && n < min))
                throw Refused("check each part's value against RFC 5545.");
            values.Add(n);
        }
        return [.. values];
    }

    private static int IsoDay(DateOnly day) => ((int)day.DayOfWeek + 6) % 7; // Monday 0

    /// <summary>The due days of the rule from start (counted from it) to end, both inclusive.</summary>
    public static List<DateOnly> Expand(string rule, DateOnly start, DateOnly end, int cap)
    {
        var parts = Parse(rule);
        var freq = parts["FREQ"];
        var interval = parts.TryGetValue("INTERVAL", out var i) ? int.Parse(i, CultureInfo.InvariantCulture) : 1;
        int? count = parts.TryGetValue("COUNT", out var c) ? int.Parse(c, CultureInfo.InvariantCulture) : null;
        var last = end;
        if (parts.TryGetValue("UNTIL", out var until))
        {
            var m = Until().Match(until);
            if (!m.Success || !DateOnly.TryParseExact(until[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var untilDay))
                throw Refused("check each part's value against RFC 5545.");
            if (untilDay < last) last = untilDay;
        }
        var wkst = parts.TryGetValue("WKST", out var w) ? Array.IndexOf(Days, w) : 0;
        if (wkst < 0) throw Refused("check each part's value against RFC 5545.");
        var byMonth = Numbers(parts, "BYMONTH", 1, 12);
        var byMonthDay = Numbers(parts, "BYMONTHDAY", 0, 31);
        var byYearDay = Numbers(parts, "BYYEARDAY", 0, 366);
        var byWeekNo = Numbers(parts, "BYWEEKNO", 0, 53);
        var bySetPos = Numbers(parts, "BYSETPOS", 0, 366);
        var byDay = new List<(int Ordinal, int Day)>();
        if (parts.TryGetValue("BYDAY", out var days))
        {
            foreach (var item in days.Split(','))
            {
                var m = Weekday().Match(item);
                var ordinal = m.Success && m.Groups[1].Success ? int.Parse(m.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0;
                if (!m.Success || Math.Abs(ordinal) > 53 || (m.Groups[1].Success && ordinal == 0)) throw Refused("check each part's value against RFC 5545.");
                byDay.Add((freq is "MONTHLY" or "YEARLY" ? ordinal : 0, Array.IndexOf(Days, m.Groups[2].Value)));
            }
        }
        // python-dateutil's defaults: a rule that names no day takes it from the start date.
        if (byWeekNo.Length == 0 && byYearDay.Length == 0 && byMonthDay.Length == 0 && byDay.Count == 0)
        {
            if (freq == "YEARLY")
            {
                if (byMonth.Length == 0) byMonth = [start.Month];
                byMonthDay = [start.Day];
            }
            else if (freq == "MONTHLY") byMonthDay = [start.Day];
            else if (freq == "WEEKLY") byDay.Add((0, IsoDay(start)));
        }
        if (last < start) return [];

        var found = new List<DateOnly>();
        var emitted = 0;
        for (var k = 0; ; k++)
        {
            var (from, to) = Period(freq, start, wkst, k * interval);
            if (from > last) break;
            var candidates = new List<DateOnly>();
            for (var day = from; day <= to; day = day.AddDays(1))
                if (Matches(day, freq, byMonth, byMonthDay, byYearDay, byWeekNo, byDay, wkst)) candidates.Add(day);
            if (bySetPos.Length > 0)
                candidates = [.. bySetPos.Select(p => p > 0 ? p - 1 : candidates.Count + p).Where(x => x >= 0 && x < candidates.Count).Distinct().Order().Select(x => candidates[x])];
            foreach (var day in candidates)
            {
                if (day < start) continue;
                if (day > last || (count is { } n && emitted >= n)) return found;
                emitted++;
                if (found.Count == cap)
                    throw Problems.Of("invalid_recurrence", $"That rule falls due more than {cap} times in ten years: a duty recurs at most that often.");
                found.Add(day);
            }
            if (count is { } total && emitted >= total) break;
        }
        return found;
    }

    /// <summary>The first due day on or after (or after) start within ten years, or null; a refused rule gives null.</summary>
    public static DateOnly? NextDue(string rule, DateOnly start, bool inclusive, int cap)
    {
        try
        {
            return Expand(rule, start, start.AddYears(10), cap).Where(d => inclusive || d > start).Select(d => (DateOnly?)d).FirstOrDefault();
        }
        catch (ProblemException)
        {
            return null;
        }
    }

    private static (DateOnly From, DateOnly To) Period(string freq, DateOnly start, int wkst, int step) => freq switch
    {
        "YEARLY" => (new DateOnly(start.Year + step, 1, 1), new DateOnly(start.Year + step, 12, 31)),
        "MONTHLY" => (new DateOnly(start.Year, start.Month, 1).AddMonths(step), new DateOnly(start.Year, start.Month, 1).AddMonths(step + 1).AddDays(-1)),
        "WEEKLY" => (start.AddDays(-((IsoDay(start) - wkst + 7) % 7) + 7 * step), start.AddDays(-((IsoDay(start) - wkst + 7) % 7) + 7 * step + 6)),
        _ => (start.AddDays(step), start.AddDays(step)),
    };

    private static bool Matches(DateOnly day, string freq, int[] byMonth, int[] byMonthDay, int[] byYearDay, int[] byWeekNo, List<(int Ordinal, int Day)> byDay, int wkst)
    {
        if (byMonth.Length > 0 && !byMonth.Contains(day.Month)) return false;
        var monthDays = DateTime.DaysInMonth(day.Year, day.Month);
        if (byMonthDay.Length > 0 && !byMonthDay.Any(d => d > 0 ? d == day.Day : monthDays + d + 1 == day.Day)) return false;
        var yearDays = DateTime.IsLeapYear(day.Year) ? 366 : 365;
        if (byYearDay.Length > 0 && !byYearDay.Any(d => d > 0 ? d == day.DayOfYear : yearDays + d + 1 == day.DayOfYear)) return false;
        if (byWeekNo.Length > 0 && freq == "YEARLY" && !WeekMatches(day, byWeekNo, wkst)) return false;
        if (byDay.Count > 0)
        {
            var weekday = IsoDay(day);
            var inMonth = freq == "MONTHLY" || byMonth.Length > 0;
            var ok = byDay.Any(b =>
            {
                if (b.Day != weekday) return false;
                if (b.Ordinal == 0) return true;
                var (index, total) = inMonth ? ((day.Day - 1) / 7 + 1, (day.Day - 1) / 7 + 1 + (monthDays - day.Day) / 7)
                                             : ((day.DayOfYear - 1) / 7 + 1, (day.DayOfYear - 1) / 7 + 1 + (yearDays - day.DayOfYear) / 7);
                return b.Ordinal > 0 ? index == b.Ordinal : total + b.Ordinal + 1 == index;
            });
            if (!ok) return false;
        }
        return true;
    }

    private static DateOnly WeekOneStart(int year, int wkst)
    {
        var jan1 = new DateOnly(year, 1, 1);
        var offset = (IsoDay(jan1) - wkst + 7) % 7;
        return offset <= 3 ? jan1.AddDays(-offset) : jan1.AddDays(7 - offset);
    }

    private static bool WeekMatches(DateOnly day, int[] byWeekNo, int wkst)
    {
        var first = WeekOneStart(day.Year, wkst);
        var next = WeekOneStart(day.Year + 1, wkst);
        if (day >= next) return byWeekNo.Contains(1);
        if (day < first) return false;
        var weeks = (next.DayNumber - first.DayNumber) / 7;
        var number = (day.DayNumber - first.DayNumber) / 7 + 1;
        return byWeekNo.Any(n => n > 0 ? n == number : weeks + n + 1 == number);
    }
}
