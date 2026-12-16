namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>VOC-S12: the organisation's own tag the bulk tagging journey chooses, and the two of its six
    /// obligations that already carry it. The label is far from every label a vocabulary journey adds.</summary>
    internal const string BulkTag = "asset_safeguarding";
    private static readonly string[] BulkTagged = ["obl-isk-control-statements", "obl-priips-kid"];

    /// <summary>FP-S15: a Danish authority's custody change, outside the scope by jurisdiction alone and listed
    /// under "Markets we watch" only while the organisation watches Denmark, which the seed never does.</summary>
    internal const string WatchedMarketChange = "chg-e2e-dk-custody";

    /// <summary>
    /// What the vocabulary and regulatory scope journeys read beside the prototype's data, as
    /// e2e_seed.py seeds it: one tag of the organisation's own on two obligations (VOC-S12), and
    /// the Danish supervisor's change with the organisation's case on it, new and outside the
    /// scope, first seen last week at the lowest urgency so it moves neither the briefing's lead
    /// nor this week's lists (FP-S15). Runs after the library and the changes.
    /// </summary>
    private static async Task<int> SeedTaxonomy(Context seed)
    {
        var tag = SeedSql.Id("tenant_tag", BulkTag);
        if (await seed.Seeded("tenant_tag", tag, BulkTag, new
        {
            id = tag, key = BulkTag, usage_note = "", sort_order = 1, active = true, is_system = false, is_default = false, created = seed.At(-7), version = 1,
        }, new { key = BulkTag }))
        {
            foreach (var (language, text) in new[] { ("en", "Asset safeguarding"), ("sv", "Skydd av tillgångar") })
                await seed.Sql.Insert("tenant_tag_label", new
                {
                    id = SeedSql.Id("tenant_tag_label", $"{BulkTag}:{language}"), language, text, is_original = language == "en", is_machine = false, vocabulary_id = tag,
                });
            foreach (var obligation in BulkTagged)
                await seed.Sql.Insert("tagging", new
                {
                    id = SeedSql.Id("tagging", $"{BulkTag}:{obligation}"), subject_type = "obligation", subject_id = SeedSql.Id("obligation", obligation), created_at = seed.At(-7), tag_id = tag,
                });
        }

        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'watch', true)");
        var terms = await Terms(seed);
        var urgencies = await seed.Sql.Map("SELECT key, id FROM urgency");
        var change = SeedSql.Id("regulatory_change", WatchedMarketChange);
        const string title = "Finanstilsynet tightens the safekeeping rules for client financial instruments";
        var lastWeek = seed.ThisWeek().AddDays(-7);
        if (await seed.Seeded("regulatory_change", change, WatchedMarketChange, new
        {
            id = change,
            stable_key = WatchedMarketChange,
            title,
            change_type_suggested = true,
            authority_label = "Finanstilsynet (DK)",
            published_on = seed.Day(-7),
            published_precision = "day",
            summary = "The Danish supervisor amended the rules on how firms keep their clients' financial instruments apart.",
            so_what_draft = "Check whether the custody set-up for Danish clients follows the new rules.",
            key_date = seed.Day(150),
            key_date_precision = "day",
            key_date_label = "In force",
            recurrence_rule = "",
            source_label = "Finanstilsynet (DK)",
            source_url = "https://www.dfsa.dk/",
            status = "active",
            origin = "agent",
            model = "agent pipeline 0.4",
            first_seen_at = lastWeek,
            authority_id = await seed.Sql.Scalar<Guid>("SELECT id FROM authority WHERE key = 'finanstilsynet-dk'"),
            change_type_id = await seed.Sql.Scalar<Guid>("SELECT id FROM change_type WHERE key = 'adopted'"),
            suggested_urgency_id = urgencies["monitor"],
        }, new { stableKey = WatchedMarketChange, keyDate = seed.Day(150) }))
        {
            foreach (var (term, confidence) in new[] { ("regime:securities", 0.9m), ("service_type:custody", 0.84m) })
                await seed.Sql.Insert("change_term", new { id = SeedSql.Id("change_term", $"{WatchedMarketChange}:{term}"), confidence, suggested = true, change_id = change, term_id = terms[term] });
        }
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");

        // The organisation's case, as the fan-out opens it: new, and outside the scope, which names Sweden alone.
        var changeCase = SeedSql.Id("change_case", WatchedMarketChange);
        await seed.Seeded("change_case", changeCase, title, new
        {
            id = changeCase,
            status = "new",
            urgency_confirmed = false,
            footprint_match = false,
            so_what_text = "Check whether the custody set-up for Danish clients follows the new rules.",
            so_what_confirmed = false,
            closed_note = "",
            triage_due_at = seed.At(2),
            version = 1,
            created_at = seed.At(-7),
            updated_at = seed.At(-7),
            change_id = change,
            urgency_id = urgencies["monitor"],
        }, new { status = "new", footprintMatch = false });
        return 2;
    }
}
