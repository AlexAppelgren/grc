using System.Globalization;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// The register's thresholds, each a setting with an environment override and Django's
/// default and bounds (CLAUDE.md section 12). A value outside its bounds stops the boot.
/// </summary>
public sealed record RegisterSettings
{
    public int BulkMax { get; init; } = 100;
    public int DecideAllKeepSeconds { get; init; } = 86_400;
    public int DecideAllStaleSeconds { get; init; } = 300;
    public int DecideAllSelectedMax { get; init; } = 1000;
    public int ReasonDraftMaxTokens { get; init; } = 300;
    public int ReasonDraftDeadlineMs { get; init; } = 15_000;
    public int ReasonDraftFacts { get; init; } = 20;
    public int ReasonDraftTextMaxChars { get; init; } = 500;
    public int ReasonDraftRatePerUserPerMinute { get; init; } = 6;
    public int RecurrenceMaxOccurrences { get; init; } = 120;
    public int CommentEditMinutes { get; init; } = 15;
    public int ShortNameMaxWords { get; init; } = 3;
    public int LlmPriceInputMinorPerMtok { get; init; } = 400;
    public int LlmPriceOutputMinorPerMtok { get; init; } = 2000;
    public int AiOutputMaxChars { get; init; } = 20_000;

    public static RegisterSettings Load(IConfiguration config)
    {
        int Int(string key, int fallback, int min, int max)
        {
            if (config[key] is not { Length: > 0 } raw) return fallback;
            var value = int.Parse(raw, CultureInfo.InvariantCulture);
            if (value < min || value > max) throw new InvalidOperationException($"{key}={value} is outside {min} to {max}");
            return value;
        }

        return new RegisterSettings
        {
            BulkMax = Int("REGISTER_BULK_MAX", 100, 1, 1000),
            DecideAllKeepSeconds = Int("REGISTER_DECIDE_ALL_KEEP_S", 86_400, 60, 2_592_000),
            DecideAllStaleSeconds = Int("REGISTER_DECIDE_ALL_STALE_S", 300, 30, 86_400),
            DecideAllSelectedMax = Int("REGISTER_DECIDE_ALL_SELECTED_MAX", 1000, 1, 10_000),
            ReasonDraftMaxTokens = Int("REGISTER_REASON_DRAFT_MAX_TOKENS", 300, 1, 4096),
            ReasonDraftDeadlineMs = Int("REGISTER_REASON_DRAFT_DEADLINE_MS", 15_000, 1, 120_000),
            ReasonDraftFacts = Int("REGISTER_REASON_DRAFT_FACTS", 20, 1, 200),
            ReasonDraftTextMaxChars = Int("REGISTER_REASON_DRAFT_TEXT_MAX_CHARS", 500, 20, 10_000),
            ReasonDraftRatePerUserPerMinute = Int("REGISTER_REASON_DRAFT_RATE_PER_USER_PER_MINUTE", 6, 1, 1000),
            RecurrenceMaxOccurrences = Int("RECURRENCE_MAX_OCCURRENCES", 120, 1, 10_000),
            CommentEditMinutes = Int("COMMENT_EDIT_MINUTES", 15, 0, 1440),
            ShortNameMaxWords = Int("INSTRUMENT_SHORT_NAME_MAX_WORDS", 3, 1, 20),
            LlmPriceInputMinorPerMtok = Int("LLM_PRICE_INPUT_MINOR_PER_MTOK", 400, 0, int.MaxValue),
            LlmPriceOutputMinorPerMtok = Int("LLM_PRICE_OUTPUT_MINOR_PER_MTOK", 2000, 0, int.MaxValue),
            AiOutputMaxChars = Int("AI_GENERATION_OUTPUT_MAX_CHARS", 20_000, 1, 1_000_000),
        };
    }
}
