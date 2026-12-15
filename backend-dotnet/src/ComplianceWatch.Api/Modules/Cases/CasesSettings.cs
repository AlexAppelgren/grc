using System.Globalization;

namespace ComplianceWatch.Modules.Cases;

/// <summary>
/// The Django settings the cases rules read, under the same environment variable names, with
/// the same defaults and bounds. A value outside its bounds stops the boot.
/// </summary>
public sealed class CasesSettings
{
    /// <summary>CASE_ACTIONS_MAX: live actions one case may hold.</summary>
    public int ActionsMax { get; init; } = 200;
    /// <summary>CASE_EVIDENCE_MAX: live pieces of evidence one case may hold.</summary>
    public int EvidenceMax { get; init; } = 200;
    /// <summary>
    /// EVIDENCE_MAX_BYTES: the largest evidence file, 25 MiB, and never over 30 MiB. Cloud Run
    /// refuses a request over 32 MiB, and the form's other parts and its framing need room.
    /// </summary>
    public long EvidenceMaxBytes { get; init; } = 25 * 1024 * 1024;
    /// <summary>The largest upload request the server reads: the largest file and room for the form's other parts and its framing.</summary>
    public long EvidenceRequestMaxBytes => EvidenceMaxBytes + 1024 * 1024;
    /// <summary>EVIDENCE_ALLOWED_TYPES: the file types evidence may be.</summary>
    public IReadOnlySet<string> EvidenceAllowedTypes { get; init; } = new HashSet<string>(DefaultTypes);
    /// <summary>EVIDENCE_SCAN_RETRIES: more tries after a failed scan before the file stays `error`.</summary>
    public int EvidenceScanRetries { get; init; } = 2;
    /// <summary>REMINDER_SEND_HOUR: the organisation's local hour reminders and escalations go out.</summary>
    public int ReminderSendHour { get; init; } = 7;
    /// <summary>INSTRUMENT_SHORT_NAME_MAX_WORDS: how many words an instrument's shown short name may have.</summary>
    public int InstrumentShortNameMaxWords { get; init; } = 3;

    private static readonly string[] DefaultTypes =
    [
        "application/pdf",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "image/png", "image/jpeg", "text/plain", "text/csv",
    ];

    public static CasesSettings Load(IConfiguration config)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }

        var types = config["EVIDENCE_ALLOWED_TYPES"] is { Length: > 0 } list
            ? list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : DefaultTypes;
        return new CasesSettings
        {
            ActionsMax = Int("CASE_ACTIONS_MAX", 200, 1, 10_000),
            EvidenceMax = Int("CASE_EVIDENCE_MAX", 200, 1, 10_000),
            EvidenceMaxBytes = Int("EVIDENCE_MAX_BYTES", 25 * 1024 * 1024, 1, 30 * 1024 * 1024),
            EvidenceAllowedTypes = new HashSet<string>(types, StringComparer.Ordinal),
            EvidenceScanRetries = Int("EVIDENCE_SCAN_RETRIES", 2, 0, 10),
            ReminderSendHour = Int("REMINDER_SEND_HOUR", 7, 0, 23),
            InstrumentShortNameMaxWords = Int("INSTRUMENT_SHORT_NAME_MAX_WORDS", 3, 1, 20),
        };
    }
}
