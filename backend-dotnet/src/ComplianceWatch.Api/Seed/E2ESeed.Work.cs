namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    private sealed record Change(
        string Key, string Title, int KeyDateInDays, string KeyDateLabel, string Urgency, bool LastWeek, string Regime,
        string SoWhat = "Confirm the affected process before the date falls due.", string? Obligation = null);

    /// <summary>The home screens' changes (HOM-01, HOM-03, HOM-S1, HOM-S2, HOM-S4, HOM-S6), as e2e_seed.py's EXPECTED_HOME names them.</summary>
    internal const string LeadChange = "chg-e2e-research-payments";
    internal const string LaterChange = "chg-e2e-sft-reporting";
    internal const string OutsideScopeChange = "chg-e2e-outside-scope";
    internal const string LastWeekChange = "chg-e2e-ai-mapping";
    internal const string WorkedChange = "chg-e2e-amlr-application";

    // Two day offsets that always land in different quarters (a quarter is at most 92 days).
    private const int Near = 20;
    private const int Far = 120;

    private static readonly Change[] Changes =
    [
        new(LeadChange, "FI adopts amended rules on paying for investment research", Near, "In force", "act_now", false, "regime:securities",
            "Confirm the annual assessment criteria before the rules take effect.", ResearchObligation),
        new(LaterChange, "Amended reporting of securities financing transactions", Far, "Applies", "six_months_plus", false, "regime:securities"),
        // Outside the scope through the pension account type the footprint leaves out (FP-S4).
        new(OutsideScopeChange, "Insurance distribution guidance outside our scope", Near + 5, "Applies", "within_3_months", false, "regime:insurance"),
        new(LastWeekChange, "FI starts mapping how financial firms use AI", Far + 30, "Consultation", "monitor", true, "regime:ai_ict",
            "No obligation changes yet. Keep the AI tooling register current."),
        // A case being worked: owned, assessed, with actions (the prototype's AMLR change).
        new(WorkedChange, "The EU Anti-Money Laundering Regulation applies", Far + 60, "Applies", "within_3_months", false, "regime:aml",
            "Map current KYC data against the AMLR requirements before it applies."),
    ];

    /// <summary>
    /// Two registered sources with their latest sweep (one healthy, one failed, WAT-06) and the
    /// changes with their scope terms and obligation link. Watch-zone library rows, so written
    /// through the watch door.
    /// </summary>
    private static async Task<int> SeedChanges(Context seed)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'watch', true)");
        var terms = await Terms(seed);
        var fi = await seed.Sql.Scalar<Guid>("SELECT id FROM authority WHERE key = 'fi'");
        var site = await seed.Sql.Scalar<Guid>("SELECT id FROM source_kind WHERE key = 'authority_site'");
        foreach (var (name, failed) in new[] { ("fi.se sweep (E2E)", false), ("EBA news feed (E2E)", true) })
        {
            var source = SeedSql.Id("source", name);
            await seed.Sql.Insert("source", new { id = source, name, url = "https://www.fi.se/", check_frequency = "weekly", active = true, authority_id = fi, kind_id = site });
            await seed.Sql.Insert("source_check", new
            {
                id = SeedSql.Id("source_check", name),
                checked_at = seed.At(-1),
                status = failed ? "failed" : "ok",
                items_found = failed ? 0 : 1,
                error = failed ? "502 from the publisher after three retries" : "",
                kind = "sweep",
                subject_type = "",
                source_id = source,
            });
        }

        var adopted = await seed.Sql.Scalar<Guid>("SELECT id FROM change_type WHERE key = 'adopted'");
        var urgencies = await seed.Sql.Map("SELECT key, id FROM urgency");
        foreach (var change in Changes)
        {
            var id = SeedSql.Id("regulatory_change", change.Key);
            await seed.Seeded("regulatory_change", id, change.Key, new
            {
                id,
                stable_key = change.Key,
                title = change.Title,
                change_type_suggested = true,
                authority_label = "Finansinspektionen",
                published_on = seed.Day(change.KeyDateInDays),
                published_precision = "day",
                summary = "FI's board decided to amend rules in the securities area.",
                so_what_draft = change.SoWhat,
                key_date = seed.Day(change.KeyDateInDays),
                key_date_precision = "day",
                key_date_label = change.KeyDateLabel,
                recurrence_rule = "",
                source_label = "Finansinspektionen",
                source_url = "https://www.fi.se/",
                status = "active",
                origin = "agent",
                model = "agent pipeline 0.4",
                first_seen_at = change.LastWeek ? seed.ThisWeek().AddDays(-7) : seed.ThisWeek(),
                authority_id = fi,
                change_type_id = adopted,
                suggested_urgency_id = urgencies[change.Urgency],
            }, new { stableKey = change.Key, keyDate = seed.Day(change.KeyDateInDays) });
            await seed.Sql.Insert("change_term", new { id = SeedSql.Id("change_term", $"{change.Key}:{change.Regime}"), confidence = 0.8m, suggested = true, change_id = id, term_id = terms[change.Regime] });
            if (change == Changes[2])
                await seed.Sql.Insert("change_term", new { id = SeedSql.Id("change_term", $"{change.Key}:account_type:pension"), confidence = 0.8m, suggested = true, change_id = id, term_id = terms["account_type:pension"] });
            // Confirmed this week by a library editor, so the duty carries the change as pending (WAT-S6, SRC-S4).
            if (change.Obligation is { } obligation)
                await seed.Sql.Insert("change_obligation", new
                {
                    id = SeedSql.Id("change_obligation", $"{change.Key}:{obligation}"),
                    origin = "agent",
                    confidence = 0.9m,
                    change_id = id,
                    obligation_id = SeedSql.Id("obligation", obligation),
                    confirmed_at = seed.ThisWeek(),
                    confirmed_by_id = seed.Person("editor"),
                });
        }
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");
        return Changes.Length;
    }

    /// <summary>
    /// The organisation's case on each change (CAS-01), as the fan-out would open it: new on
    /// four, the lead and last week's with a "So what?" the compliance officer confirmed
    /// (WAT-05), the outside-scope one outside the footprint (FP-S4); and one in assessment,
    /// owned, with a saved impact assessment and two actions, one of them done.
    /// </summary>
    private static async Task<int> SeedCases(Context seed)
    {
        var urgencies = await seed.Sql.Map("SELECT key, id FROM urgency");
        var officer = seed.Person("complianceOfficer");
        foreach (var change in Changes)
        {
            var id = SeedSql.Id("change_case", change.Key);
            var confirmed = change.Key is LeadChange or LastWeekChange;
            var worked = change.Key == WorkedChange;
            await seed.Seeded("change_case", id, change.Title, new
            {
                id,
                status = worked ? "assessing" : "new",
                urgency_confirmed = worked,
                footprint_match = change.Key != OutsideScopeChange,
                so_what_text = change.SoWhat,
                so_what_confirmed = confirmed,
                so_what_confirmed_at = confirmed ? seed.ThisWeek() : (DateTime?)null,
                triaged_at = worked ? seed.At(-6) : (DateTime?)null,
                closed_note = "",
                triage_due_at = seed.At(2),
                version = 1,
                created_at = seed.At(-7),
                updated_at = seed.At(-6),
                change_id = SeedSql.Id("regulatory_change", change.Key),
                owner_id = worked ? seed.Person("owner") : (Guid?)null,
                so_what_confirmed_by_id = confirmed ? officer : (Guid?)null,
                triaged_by_id = worked ? officer : (Guid?)null,
                urgency_id = urgencies[change.Urgency],
            }, new { status = worked ? "assessing" : "new", footprintMatch = change.Key != OutsideScopeChange });
        }

        var workedCase = SeedSql.Id("change_case", WorkedChange);
        var effort = await seed.Sql.Scalar<Guid>("SELECT id FROM effort_size WHERE key = 'l'");
        await seed.Sql.Insert("impact_assessment", new
        {
            id = SeedSql.Id("impact_assessment", WorkedChange),
            applies = "yes",
            why = "AMLR replaces the national KYC rules for every customer relationship the bank keeps.",
            what_must_change = "Customer due diligence data, beneficial ownership checks and the record retention schedule.",
            internal_deadline = seed.Day(Far),
            saved = true,
            saved_at = seed.At(-5),
            version = 1,
            case_id = workedCase,
            effort_id = effort,
            saved_by_id = seed.Person("owner"),
        });
        await seed.Sql.Insert("action", new
        {
            id = SeedSql.Id("action", $"{WorkedChange}:kyc"),
            title = "Map current KYC data against AMLR requirements",
            due_date = seed.Day(Near),
            created_at = seed.At(-5),
            version = 1,
            created_by_id = seed.Person("owner"),
            owner_id = seed.Person("owner"),
            case_id = workedCase,
        });
        await seed.Sql.Insert("action", new
        {
            id = SeedSql.Id("action", $"{WorkedChange}:ubo"),
            title = "Confirm the beneficial ownership register feed",
            due_date = seed.Day(-2),
            done_at = seed.At(-3),
            created_at = seed.At(-5),
            version = 1,
            created_by_id = seed.Person("owner"),
            done_by_id = seed.Person("contributor"),
            owner_id = seed.Person("contributor"),
            case_id = workedCase,
        });
        return Changes.Length;
    }
}
