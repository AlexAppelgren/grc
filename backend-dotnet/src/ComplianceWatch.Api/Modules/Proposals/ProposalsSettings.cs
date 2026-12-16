using System.Globalization;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>The thresholds the proposals app reads, with Django's variable names, defaults and bounds.</summary>
internal sealed class ProposalsSettings
{
    public int SourceMaxChars { get; init; } = 2000;
    public int ScopeMaxTerms { get; init; } = 20;
    public int TextMaxChars { get; init; } = 50_000;
    public int ProvisionMaxObligations { get; init; } = 50;
    public int ObligationMaxProvisions { get; init; } = 50;
    public int BatchMaxRows { get; init; } = 100;
    public int RecurrenceMaxOccurrences { get; init; } = 120;
    public int UpdatesDefaultDays { get; init; } = 30;
    public int RunMaxProposals { get; init; } = 50;
    public int TranslationTextMaxChars { get; init; } = 8000;
    /// <summary>How often the translator looks for records that lack a content language. 0 switches it off, the default in E2E mode.</summary>
    public int TranslationMinutes { get; init; } = 10;
    public int TranslationRunMax { get; init; } = 100;
    /// <summary>How long one scheduled run asks: no further record is asked once it has passed, so the worker's other jobs wait no longer.</summary>
    public int TranslationRunMaxSeconds { get; init; } = 300;
    public int TranslationMaxFailures { get; init; } = 3;
    /// <summary>How long one model call of the translator may take before it counts as not answered.</summary>
    public int TranslationTimeoutMs { get; init; } = 120_000;
    public int ApproveAllKeepSeconds { get; init; } = 86_400;
    public int ApproveAllStaleSeconds { get; init; } = 300;
    public int AiOutputMaxChars { get; init; } = 20_000;
    public int DiffMaxSentences { get; init; } = 50;
    public int LibraryTextMaxChars { get; init; } = 20_000;
    public int ShortNameMaxWords { get; init; } = 3;
    /// <summary>The library baseline's folder (backend/apps/library/baseline), which the image carries beside the app.</summary>
    public string BaselineDir { get; init; } = "";
    /// <summary>How often the worker files what the baseline now owes. 0 switches it off, the default in E2E mode.</summary>
    public int BaselineFilingMinutes { get; init; } = 60;

    public static ProposalsSettings Load(IConfiguration config, Platform.Settings platform)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }
        var text = Int("PROPOSAL_TEXT_MAX_CHARS", 50_000, 1, 1_000_000);
        return new ProposalsSettings
        {
            SourceMaxChars = Int("PROPOSAL_SOURCE_MAX_CHARS", 2000, 1, 2000),
            ScopeMaxTerms = Int("PROPOSAL_SCOPE_MAX_TERMS", 20, 1, 100),
            TextMaxChars = text,
            ProvisionMaxObligations = Int("PROPOSAL_PROVISION_MAX_OBLIGATIONS", 50, 1, 1000),
            ObligationMaxProvisions = Int("PROPOSAL_OBLIGATION_MAX_PROVISIONS", 50, 1, 1000),
            BatchMaxRows = Int("PROPOSAL_BATCH_MAX_ROWS", 100, 1, 1000),
            RecurrenceMaxOccurrences = Int("RECURRENCE_MAX_OCCURRENCES", 120, 1, 10_000),
            UpdatesDefaultDays = Int("LIBRARY_UPDATES_DEFAULT_DAYS", 30, 1, 3650),
            RunMaxProposals = Int("WATCH_RUN_MAX_PROPOSALS", 50, 1, 10_000),
            TranslationTextMaxChars = Int("LIBRARY_TRANSLATION_TEXT_MAX_CHARS", 8000, 1, text),
            TranslationMinutes = Int("LIBRARY_TRANSLATION_MINUTES", platform.E2EMode ? 0 : 10, 0, 10_080),
            TranslationRunMax = Int("LIBRARY_TRANSLATION_RUN_MAX", 100, 1, 10_000),
            TranslationRunMaxSeconds = Int("LIBRARY_TRANSLATION_RUN_MAX_S", 300, 1, 86_400),
            TranslationMaxFailures = Int("LIBRARY_TRANSLATION_MAX_FAILURES", 3, 1, 100),
            TranslationTimeoutMs = Int("LIBRARY_TRANSLATION_TIMEOUT_MS", 120_000, 1, 600_000),
            ApproveAllKeepSeconds = Int("PROPOSALS_APPROVE_ALL_KEEP_S", 86_400, 60, 30 * 86_400),
            ApproveAllStaleSeconds = Int("PROPOSALS_APPROVE_ALL_STALE_S", 300, 30, 86_400),
            AiOutputMaxChars = Int("AI_GENERATION_OUTPUT_MAX_CHARS", 20_000, 1, 1_000_000),
            DiffMaxSentences = Int("LIBRARY_DIFF_MAX_SENTENCES", 50, 1, 200),
            LibraryTextMaxChars = Int("LIBRARY_TEXT_MAX_CHARS", 20_000, 1, 1_000_000),
            ShortNameMaxWords = Int("INSTRUMENT_SHORT_NAME_MAX_WORDS", 3, 1, 20),
            BaselineFilingMinutes = Int("LIBRARY_BASELINE_FILING_MINUTES", platform.E2EMode ? 0 : 60, 0, 10_080),
            BaselineDir = config["LIBRARY_BASELINE_DIR"] is { Length: > 0 } dir ? dir : Path.Combine(AppContext.BaseDirectory, "baseline"),
        };
    }
}
