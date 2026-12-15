namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>The watch journeys' changes (WAT-S1 to WAT-S10), as e2e_seed.py's EXPECTED_CHUNK5_WATCH and EXPECTED_STANDARD_CHANGE name them.</summary>
    internal const string TimelineChange = "chg-e2e-c5-timeline";
    internal const string ObligationsChange = "chg-e2e-c5-obligations";
    internal const string PaymentsChange = "chg-e2e-c5-payments";
    internal const string CurationChange = "chg-e2e-c5-curation";
    internal const string StandardChange = "chg-e2e-iso-27001-amendment";

    private const string Fi = "Finansinspektionen";
    private const string Esma = "European Securities and Markets Authority";

    /// <summary>A fact on a change: a flag or a scope term, with the agent's confidence and whether the confirming agent confirmed it.</summary>
    private sealed record WatchFact(string? Flag = null, string? Term = null, decimal Confidence = 0.8m, bool Confirmed = false);

    private sealed record WatchEvent(string Label, DateOnly Date, string Precision = "day", bool Occurred = true);

    private sealed record WatchDocument(string Url, string Title = "", bool Duplicate = false, string[]? RiskFlags = null);

    private sealed record WatchLink(string Obligation, decimal Confidence, bool Confirmed);

    private sealed record WatchChange(
        string Key, string Title, string Type, string? Authority, string AuthorityLabel, DateOnly Published, DateOnly KeyDate, string KeyDateLabel, string Urgency,
        DateTime FirstSeen, string SoWhat, WatchFact[] Facts, string KeyDatePrecision = "day", string SourceUrl = "https://www.fi.se/", decimal? TypeConfidence = null,
        bool TypeConfirmed = false, bool BySweeper = true, bool InScope = true, bool SoWhatConfirmed = false, WatchEvent[]? Events = null, WatchDocument[]? Documents = null,
        WatchLink[]? Links = null);

    private static DateOnly MonthStart(DateOnly day) => new(day.Year, day.Month, 1);

    private static DateOnly QuarterStart(DateOnly day) => new(day.Year, (day.Month - 1) / 3 * 3 + 1, 1);

    /// <summary>
    /// The watch journeys' own records: the source registry's variety (healthy, failing, not yet
    /// swept, inactive; WAT-01), and five reforms an agent registered. Every fact on them is the
    /// watch sweeper's suggestion and every confirmation the library confirmer's, an agent of
    /// another definition (D-74), so nothing names a person and each suggestion stays free for a
    /// journey to confirm. The standard's amendment is outside the scope as seeded: the
    /// organisation follows no standard (WAT-S10). Watch-zone library rows go through the watch
    /// door; the organisation's case on each change is written as the fan-out would open it.
    /// </summary>
    private static async Task<int> SeedWatch(Context seed)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'watch', true)");
        var terms = await Terms(seed);
        var authorities = await seed.Sql.Map("SELECT key, id FROM authority");
        var kinds = await seed.Sql.Map("SELECT key, id FROM source_kind");
        var types = await seed.Sql.Map("SELECT key, id FROM change_type");
        var flags = await seed.Sql.Map("SELECT key, id FROM flag");
        var urgencies = await seed.Sql.Map("SELECT key, id FROM urgency");
        var agents = await seed.Sql.Map("SELECT key, id FROM agent");

        // The identity each agent's runs would arrive under. Nothing signs in as either: the subjects are no real workload.
        var (sweeperAgent, confirmerAgent) = (agents["watch-sweeper"], agents["library-confirmer"]);
        var sweeper = SeedSql.Id("machine_principal", "watch-sweeper");
        var confirmer = SeedSql.Id("machine_principal", "library-confirmer");
        foreach (var (id, agent, name, subject, scopes) in new[]
        {
            (sweeper, sweeperAgent, "Watch sweeper (E2E)", "e2e-watch-sweeper", new[] { "agent-runs:write", "sources:write", "changes:write", "library:read" }),
            (confirmer, confirmerAgent, "Library confirmer (E2E)", "e2e-library-confirmer", new[] { "agent-runs:write", "library:read", "proposals:review" }),
        })
            await seed.Sql.Insert("machine_principal", new { id, kind = "agent", name, issuer = "google", subject, scopes, agent_id = agent, created_at = seed.At(-30) });

        foreach (var (name, kind, authority, url, frequency, active, check) in new (string, string, string?, string, string, bool, string?)[]
        {
            ("EUR-Lex legal database (E2E)", "legal_database", null, "https://eur-lex.europa.eu/", "weekly", true, "ok"),
            ("Open web sweep, payments (E2E)", "open_web_sweep", null, "https://www.fi.se/", "daily", true, "failed"),
            ("ESMA register (E2E)", "authority_site", "esma", "https://www.esma.europa.eu/", "weekly", true, null),
            ("ISO standards register (E2E, inactive)", "authority_site", null, "https://www.fi.se/", "monthly", false, null),
        })
        {
            var source = SeedSql.Id("source", name);
            await seed.Sql.Insert("source", new { id = source, name, url, check_frequency = frequency, active, authority_id = authority is null ? (Guid?)null : authorities[authority], kind_id = kinds[kind] });
            if (check is null) continue;
            await seed.Sql.Insert("source_check", new
            {
                id = SeedSql.Id("source_check", name),
                checked_at = seed.At(-1),
                status = check,
                items_found = check == "ok" ? 1 : 0,
                error = check == "ok" ? "" : "502 from the publisher after three retries",
                kind = "sweep",
                subject_type = "",
                source_id = source,
            });
        }

        var week = seed.ThisWeek();
        var inForce = QuarterStart(seed.Day(100));
        WatchChange[] changes =
        [
            // WAT-S2: a three-entry timeline of mixed precision. The organisation confirmed its "So what?"; no journey writes this change.
            new(TimelineChange, "FI clarifies the appropriateness assessment for complex instruments", "adopted", "fi", Fi, seed.Day(-180), inForce, "In force", "within_3_months",
                week, "Update the appropriateness assessment template before the rules take effect.",
                [new(Flag: "advice_perimeter"), new(Term: "regime:securities", Confirmed: true)], KeyDatePrecision: "quarter", SoWhatConfirmed: true,
                Events:
                [
                    new("Consultation opened", MonthStart(seed.Day(-280)), "month"),
                    new("Adopted", seed.Day(-180)),
                    new("In force", inForce, "quarter", Occurred: false),
                ],
                Documents: [new("https://www.fi.se/en/published/news/appropriateness/", "FI clarifies the appropriateness assessment")]),
            // WAT-S6 and WAT-S7: machine-confirmed facts, a merged duplicate page, one confirmed link and one suggestion, and a drafted "So what?".
            new(ObligationsChange, "ESMA finalises technical standards on ICT third-party risk reporting", "guidance", "esma", Esma, seed.Day(0), seed.Day(45), "Applies", "within_3_months",
                week.AddHours(2), "Confirm the ICT register covers every third-party arrangement in scope.",
                [new(Flag: "ai", Confidence: 0.61m, Confirmed: true), new(Term: "regime:ai_ict", Confidence: 0.88m, Confirmed: true)],
                SourceUrl: "https://www.esma.europa.eu/", TypeConfirmed: true,
                Documents:
                [
                    new("https://www.esma.europa.eu/press-news/ict-rts", "ESMA finalises ICT reporting standards"),
                    new("https://www.esma.europa.eu/press-news/ict-rts-annex", "Annex: reporting template", Duplicate: true, RiskFlags: ["embedded_instructions"]),
                ],
                Links: [new("obl-dora-ict-register", 0.92m, true), new("obl-client-assets", 0.55m, false)]),
            // A third, simpler reform, so the feed and the console queue are not one-row lists.
            new(PaymentsChange, "FI consults on instant payment infrastructure resilience", "consultation", "fi", Fi, seed.Day(0), seed.Day(200), "Consultation closes", "monitor",
                week.AddHours(4), "Confirm the affected process before the date falls due.", [new(Term: "regime:payments", Confidence: 0.7m)], TypeConfidence: 0.83m,
                Documents: [new("https://www.fi.se/en/published/news/instant-payments/")]),
            // WAT-S4: every fact the sweeper's suggestion with its confidence, nothing confirmed. Only that journey confirms it.
            new(CurationChange, "ESMA consults on the marketing of complex products to retail clients", "consultation", "esma", Esma, seed.Day(0), seed.Day(120), "Consultation closes", "monitor",
                week.AddHours(6), "Confirm the affected process before the date falls due.",
                [new(Flag: "advice_perimeter", Confidence: 0.74m), new(Term: "regime:securities")], SourceUrl: "https://www.esma.europa.eu/", TypeConfidence: 0.91m,
                Documents: [new("https://www.esma.europa.eu/press-news/complex-products")]),
            // WAT-S10: a standards body's amendment, far out and first seen a month ago, so the briefing and "Coming up" do not move while a journey follows the standard.
            new(StandardChange, "ISO/IEC 27001 amendment", "adopted", null, "ISO/IEC", seed.Day(-10), seed.Day(400), "Transition ends", "monitor",
                week.AddDays(-30), "Plan the move to the amended edition before the transition ends.",
                [new(Term: "regime:ai_ict"), new(Term: "standard:iso_iec_27001")], SourceUrl: "https://www.iso.org/", BySweeper: false, InScope: false,
                Events: [new("Draft for comment", seed.Day(-60)), new("Published", seed.Day(-10))]),
        ];

        foreach (var change in changes)
        {
            var id = SeedSql.Id("regulatory_change", change.Key);
            Guid? by = change.BySweeper ? sweeper : null, byAgent = change.BySweeper ? sweeperAgent : null;
            await seed.Seeded("regulatory_change", id, change.Key, new
            {
                id,
                stable_key = change.Key,
                title = change.Title,
                change_type_suggested = !change.TypeConfirmed,
                change_type_confidence = change.TypeConfidence,
                change_type_confirmed_at = change.TypeConfirmed ? week : (DateTime?)null,
                authority_label = change.AuthorityLabel,
                published_on = change.Published,
                published_precision = "day",
                summary = "FI's board decided to amend rules in the securities area.",
                so_what_draft = change.SoWhat,
                key_date = change.KeyDate,
                key_date_precision = change.KeyDatePrecision,
                key_date_label = change.KeyDateLabel,
                recurrence_rule = "",
                source_label = change.AuthorityLabel,
                source_url = change.SourceUrl,
                status = "active",
                origin = "agent",
                model = "agent pipeline 0.4",
                first_seen_at = change.FirstSeen,
                authority_id = change.Authority is null ? (Guid?)null : authorities[change.Authority],
                change_type_id = types[change.Type],
                change_type_suggested_by_agent_id = byAgent,
                change_type_suggested_by_api_key_id = by,
                change_type_confirmed_by_agent_id = change.TypeConfirmed ? confirmerAgent : (Guid?)null,
                change_type_confirmed_by_api_key_id = change.TypeConfirmed ? confirmer : (Guid?)null,
                suggested_urgency_id = urgencies[change.Urgency],
            }, new { stableKey = change.Key, keyDate = change.KeyDate });

            foreach (var fact in change.Facts)
                await seed.Sql.Insert("change_term", new
                {
                    id = SeedSql.Id("change_term", $"{change.Key}:{fact.Flag ?? fact.Term}"),
                    confidence = fact.Confidence,
                    suggested = !fact.Confirmed,
                    confirmed_at = fact.Confirmed ? week : (DateTime?)null,
                    change_id = id,
                    flag_id = fact.Flag is null ? (Guid?)null : flags[fact.Flag],
                    term_id = fact.Term is null ? (Guid?)null : terms[fact.Term],
                    suggested_by_agent_id = byAgent,
                    suggested_by_api_key_id = by,
                    confirmed_by_agent_id = fact.Confirmed ? confirmerAgent : (Guid?)null,
                    confirmed_by_api_key_id = fact.Confirmed ? confirmer : (Guid?)null,
                });

            foreach (var (e, order) in (change.Events ?? []).Select((e, i) => (e, i + 1)))
                await seed.Sql.Insert("change_event", new
                {
                    id = SeedSql.Id("change_event", $"{change.Key}:{e.Label}"), label = e.Label, event_date = e.Date, date_precision = e.Precision,
                    occurred = e.Occurred, sort_order = order, source_url = "", change_id = id,
                });

            foreach (var (d, first) in (change.Documents ?? []).Select((d, i) => (d, i == 0)))
                await seed.Sql.Insert("change_document", new
                {
                    id = SeedSql.Id("change_document", $"{change.Key}:{d.Url}"), url = d.Url, title = d.Title, publisher = "", fetched_at = seed.At(-1), content_hash = "",
                    is_primary = first, is_duplicate = d.Duplicate, risk_flags = d.RiskFlags ?? [], change_id = id,
                });

            foreach (var link in change.Links ?? [])
                await seed.Sql.Insert("change_obligation", new
                {
                    id = SeedSql.Id("change_obligation", $"{change.Key}:{link.Obligation}"),
                    origin = "agent",
                    confidence = link.Confidence,
                    confirmed_at = link.Confirmed ? week : (DateTime?)null,
                    change_id = id,
                    obligation_id = SeedSql.Id("obligation", link.Obligation),
                    suggested_by_agent_id = byAgent,
                    suggested_by_api_key_id = by,
                    confirmed_by_agent_id = link.Confirmed ? confirmerAgent : (Guid?)null,
                    confirmed_by_api_key_id = link.Confirmed ? confirmer : (Guid?)null,
                });
        }
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");

        foreach (var change in changes)
        {
            var id = SeedSql.Id("change_case", change.Key);
            await seed.Seeded("change_case", id, change.Title, new
            {
                id,
                status = "new",
                urgency_confirmed = false,
                footprint_match = change.InScope,
                so_what_text = change.SoWhat,
                so_what_confirmed = change.SoWhatConfirmed,
                so_what_confirmed_at = change.SoWhatConfirmed ? week : (DateTime?)null,
                closed_note = "",
                triage_due_at = seed.At(2),
                version = 1,
                created_at = change.FirstSeen,
                updated_at = change.FirstSeen,
                change_id = SeedSql.Id("regulatory_change", change.Key),
                so_what_confirmed_by_id = change.SoWhatConfirmed ? seed.Person("complianceOfficer") : (Guid?)null,
                urgency_id = urgencies[change.Urgency],
            }, new { status = "new", footprintMatch = change.InScope });
        }
        return changes.Length;
    }
}
