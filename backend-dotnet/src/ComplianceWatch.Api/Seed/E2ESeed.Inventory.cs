namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>INV-S25: a regulation of hundreds of obligations, outside the scope (the United Kingdom is neither operated in nor watched).</summary>
    internal const string LargeInstrument = "uk-fca-prin-2a";

    private static readonly string[] ConsumerDutyStages =
    [
        "onboarding", "the sale", "switching", "renewal", "complaints handling", "account closure", "arrears", "claims",
        "annual reviews", "price changes", "product changes",
    ];

    // "Default nudges" is a practice of the first three stages only: the twelve duties a search for "default nudges"
    // finds, by its words on this stack, whose stand-in embedder knows no synonyms, under the organisation's Swedish
    // keyword configuration as under English (both stem the two words alike).
    private const string DefaultNudges = "Default nudges";

    private static readonly string[] ConsumerDutyPractices =
        [DefaultNudges, "Price framing", "Retention offers", "Clear disclosure", "Fair value checks", "Vulnerability checks", "Plain-language testing", "Cancellation routes", "Timely responses"];

    private static readonly string[] ConsumerDutyOutcomes = ["products and services", "price and value", "consumer understanding", "consumer support"];

    /// <summary>
    /// The FCA's Consumer Duty with 340 duties, each a stage of the customer's journey, a practice and an
    /// outcome (INV-S25). It sits outside the scope and its keys sort after every other record's, so the
    /// lists other journeys read in the scope, or by key, keep their rows and counts. Library rows, so
    /// written through the seed door, shut again at the end, the instrument and each obligation with its
    /// audit row as every seeded record has; deterministic, with fixed ids, and idempotent.
    /// </summary>
    private static async Task<int> SeedLargeRegulation(Context seed)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'seed', true)");
        var id = SeedSql.Id("instrument", LargeInstrument);
        await seed.Seeded("instrument", id, LargeInstrument, new
        {
            id,
            stable_key = LargeInstrument,
            short_name = "PRIN 2A",
            official_ref = "FCA Handbook PRIN 2A",
            eli_uri = "",
            source_url = "https://www.handbook.fca.org.uk/handbook/PRIN/2A/",
            binding = true,
            in_force_from = new DateOnly(2023, 7, 31),
            in_force_from_precision = "day",
            in_force_to = (DateOnly?)null,
            in_force_to_precision = "day",
            implements_note = "",
            status = "active",
            created_origin = "user",
            last_verified_at = seed.Midnight(new DateOnly(2026, 9, 19)),
            verified_origin = "",
            created_at = seed.Now,
            authority_id = await seed.Sql.Scalar<Guid>("SELECT id FROM authority WHERE key = 'fca'"),
            jurisdiction_id = await seed.Sql.Scalar<Guid>("SELECT id FROM jurisdiction WHERE key = 'gb'"),
            level_id = await seed.Sql.Scalar<Guid>("SELECT id FROM instrument_level WHERE key = 'authority_regulation'"),
            regime_id = (await Terms(seed))["regime:banking"],
        }, new { stableKey = LargeInstrument });
        await seed.Sql.Insert("instrument_title", new
        {
            id = SeedSql.Id("instrument_title", LargeInstrument), text = "The Consumer Duty", is_original = true, is_machine = false, instrument_id = id, language_id = "en",
        });

        var conduct = await seed.Sql.Scalar<Guid>("SELECT id FROM duty_type WHERE key = 'conduct'");
        var duties = (from stage in ConsumerDutyStages.Select((stage, s) => (stage, s))
                      from practice in ConsumerDutyPractices.Where(p => p != DefaultNudges || stage.s < 3)
                      from outcome in ConsumerDutyOutcomes
                      select (Stage: stage.stage, Practice: practice, Outcome: outcome)).Take(340).ToList();
        var n = 0;
        foreach (var (stage, practice, outcome) in duties)
        {
            n++;
            var key = $"obl-uk-prin-2a-{n:000}";
            var obligation = SeedSql.Id("obligation", key);
            var refLabel = $"PRIN 2A.{(n - 1) / 40 + 1}.{(n - 1) % 40 + 1}R";
            if (!await seed.Seeded("obligation", obligation, key, new
            {
                id = obligation,
                stable_key = key,
                ref_label = refLabel,
                product_scope = "Retail products and services",
                trigger_frequency = "Ongoing",
                retention = "",
                sanction_exposure = "",
                status = "active",
                created_origin = "user",
                created_model = "",
                source_url = "https://www.handbook.fca.org.uk/handbook/PRIN/2A/",
                source_label = $"FCA Handbook PRIN 2A, {refLabel}",
                last_verified_at = seed.Midnight(new DateOnly(2026, 9, 19)),
                verified_origin = "",
                created_at = seed.Now,
                instrument_id = id,
                duty_type_id = conduct,
            }, new { stableKey = key })) continue;
            await seed.Sql.Insert("obligation_title", new
            {
                id = SeedSql.Id("obligation_title", key), text = $"{practice} in {stage} ({outcome})", is_original = true, is_machine = false, language_id = "en", obligation_id = obligation,
            });
            var version = SeedSql.Id("obligation_version", $"{key}:1");
            await seed.Sql.Insert("obligation_version", new
            {
                id = version, version_number = 1, effective_from = new DateOnly(2023, 7, 31), effective_from_precision = "day", verified_origin = "", created_at = seed.Now,
                obligation_id = obligation,
            });
            await seed.Sql.Insert("obligation_summary", new
            {
                id = SeedSql.Id("obligation_summary", $"{key}:1:en"),
                text = $"{practice} in {stage}: the firm designs and tests it so that retail customers get good outcomes for {outcome}, and keeps the evidence.",
                is_original = true, is_machine = false, language_id = "en", version_id = version,
            });
        }
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");
        return n;
    }
}
