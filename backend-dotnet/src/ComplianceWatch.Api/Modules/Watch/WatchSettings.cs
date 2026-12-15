using System.Globalization;

namespace ComplianceWatch.Modules.Watch;

/// <summary>
/// The thresholds the watch and home rules read, from the environment variables the Django
/// settings used, with the same defaults and bounds. A value out of bounds stops the boot.
/// </summary>
public sealed record WatchSettings
{
    public int SourceStaleAfterChecks { get; init; } = 1;
    public int SourceStaleGraceHours { get; init; } = 24;
    public IReadOnlyList<string> StandardsPublisherHosts { get; init; } = [];
    public int WatchRunMaxChanges { get; init; } = 50;
    public int WatchRunMaxRechecks { get; init; } = 100;
    public int AiGenerationOutputMaxChars { get; init; } = 20000;
    public int InstrumentShortNameMaxWords { get; init; } = 3;
    public int HomeComingUpItems { get; init; } = 5;
    public int BriefingSendWeekday { get; init; }
    public int BriefingSendHour { get; init; } = 7;
    public int BriefingMaxItems { get; init; } = 10;
    public int CalendarFeedsPerUser { get; init; } = 5;
    public int CalendarFeedIdleDays { get; init; } = 30;
    public int CalendarFeedRevokedShown { get; init; } = 5;
    public int CalendarFeedRatePerMinute { get; init; } = 20;
    public int CalendarFeedLastUsedThrottleSeconds { get; init; } = 300;
    public string ProductName { get; init; } = "Compliance Watch";

    private const string DefaultPublisherHosts =
        "iso.org,iec.ch,sis.se,ds.dk,standard.no,sfs.fi,evs.ee,lvs.lv,lasa.lrv.lt,din.de,dinmedia.de,bsigroup.com,nen.nl,austrian-standards.at,snv.ch,pcisecuritystandards.org";

    public static WatchSettings Load(IConfiguration config)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }

        var hosts = config["STANDARDS_PUBLISHER_HOSTS"] is { Length: > 0 } listed ? listed : DefaultPublisherHosts;
        return new WatchSettings
        {
            SourceStaleAfterChecks = Int("SOURCE_STALE_AFTER_CHECKS", 1, 1, 100),
            SourceStaleGraceHours = Int("SOURCE_STALE_GRACE_HOURS", 24, 0, 8760),
            StandardsPublisherHosts = hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(h => h.ToLowerInvariant().TrimEnd('.')).ToList(),
            WatchRunMaxChanges = Int("WATCH_RUN_MAX_CHANGES", 50, 1, 10000),
            WatchRunMaxRechecks = Int("WATCH_RUN_MAX_RECHECKS", 100, 1, 10000),
            AiGenerationOutputMaxChars = Int("AI_GENERATION_OUTPUT_MAX_CHARS", 20000, 1, 1_000_000),
            InstrumentShortNameMaxWords = Int("INSTRUMENT_SHORT_NAME_MAX_WORDS", 3, 1, 20),
            HomeComingUpItems = Int("HOME_COMING_UP_ITEMS", 5, 1, 50),
            BriefingSendWeekday = Int("BRIEFING_SEND_WEEKDAY", 0, 0, 6),
            BriefingSendHour = Int("BRIEFING_SEND_HOUR", 7, 0, 23),
            BriefingMaxItems = Int("BRIEFING_MAX_ITEMS", 10, 1, 100),
            CalendarFeedsPerUser = Int("CALENDAR_FEEDS_PER_USER", 5, 1, 100),
            CalendarFeedIdleDays = Int("CALENDAR_FEED_IDLE_DAYS", 30, 1, 3650),
            CalendarFeedRevokedShown = Int("CALENDAR_FEED_REVOKED_SHOWN", 5, 0, 100),
            CalendarFeedRatePerMinute = Int("CALENDAR_FEED_RATE_PER_MINUTE", 20, 1, 1000),
            CalendarFeedLastUsedThrottleSeconds = Int("CALENDAR_FEED_LAST_USED_THROTTLE_SECONDS", 300, 0, 86400),
            ProductName = config["PRODUCT_NAME"] is { Length: > 0 } name ? name : "Compliance Watch",
        };
    }
}
