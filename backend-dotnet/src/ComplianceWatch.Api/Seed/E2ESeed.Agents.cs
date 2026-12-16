namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    private sealed record TermSpec(string Dimension, string Key, string En, string Sv, int SortOrder, string UsageNote);

    private sealed record InstrumentSpec(string Key, string ShortName, string Name, string Regime, string OfficialRef, string EliUri, string SourceUrl, string InForceFrom, string ImplementsNote);

    private sealed record DutySpec(
        string Key, string Instrument, string RefLabel, string Title, string DutyType, string ProductScope, string TriggerFrequency, string Retention,
        string Tag, string EffectiveFrom, string SummaryEn, string SummarySv, string[] Terms);

    private sealed record Decision(string Obligation, string Reason, string Status, string Risk, string Process, string System, string Evidence, int ReviewInDays, string StatusNote, string Reading);

    /// <summary>
    /// AGT-S10 (J-4): the duty the watch agent files a new version of. No other journey reads or versions it.
    /// The inventory lists by stable key, 20 to a page, and VOC-S12 finds its six rows on the first page,
    /// so this key sorts after them.
    /// </summary>
    internal const string SweptObligation = "obl-trading-order-recording-policy";

    /// <summary>ACC-S1, ACC-S6, ACC-S13 (J-11): the department an agent access entry is narrowed to, and its team.</summary>
    internal const string TradingDepartment = "Trading";
    internal const string TradingTeam = "trading";

    // The terms no deployed library holds yet (e2e_seed.py, EXPECTED_J11.terms): the product types the
    // trading and card products carry, and the licence the Trading department sells under.
    private static readonly TermSpec[] TradingTerms =
    [
        new("product_type", "shares", "Shares", "Aktier", 1, "E2E only: the product types J-11's trading and card products carry."),
        new("product_type", "derivatives", "Derivatives", "Derivat", 2, "E2E only: the product types J-11's trading and card products carry."),
        new("product_type", "cards", "Cards", "Kort", 3, "E2E only: the product types J-11's trading and card products carry."),
        new("licensed_activity", "investment_services", "Investment services", "Investeringstjänster", 3, "E2E only: the licence J-11's Trading department sells under."),
    ];

    // The organisation trades and issues cards, so an entry narrowed to Trading has card issuing
    // and cards outside it and says so (ACC-07). No other seeded record carries a product type or
    // a licensed activity, so none moves in or out of the regulatory scope.
    private static readonly string[] TradingFootprint =
        ["product_type:shares", "product_type:derivatives", "product_type:cards", "licensed_activity:card_issuing", "licensed_activity:investment_services"];

    private static readonly Product[] TradingProducts =
    [
        new("Equity derivatives", TradingDepartment, "live", "complianceOfficer", ["product_type:derivatives", "service_type:execution_only", "licensed_activity:investment_services"]),
        new("Cash equities", TradingDepartment, "live", "complianceOfficer", ["product_type:shares", "service_type:execution_only", "licensed_activity:investment_services"]),
        new("Smart order routing", TradingDepartment, "planned", "complianceOfficer", ["product_type:shares", "product_type:derivatives", "service_type:execution_only"]),
        new("Consumer debit card", "Cards and payments", "live", "complianceOfficer", ["product_type:cards", "licensed_activity:card_issuing"]),
    ];

    // backend/apps/library/fixtures/e2e_trading.json: public facts in our own words, checked 2026-09-25
    // (docs/plans/Verification_Log.md, "acc-e2e-seed: the J-11 trading world").
    private static readonly InstrumentSpec[] TradingInstruments =
    [
        new("celex-32017r0565", "MiFID II Delegated Regulation", "Commission Delegated Regulation (EU) 2017/565", "regime:securities", "CELEX 32017R0565",
            "http://data.europa.eu/eli/reg_del/2017/565/oj", "https://eur-lex.europa.eu/eli/reg_del/2017/565/oj/eng", "2017-04-20", "Supplements Directive 2014/65/EU (MiFID II)"),
        new("celex-32017r0589", "RTS 6", "Commission Delegated Regulation (EU) 2017/589", "regime:securities", "CELEX 32017R0589",
            "http://data.europa.eu/eli/reg_del/2017/589/oj", "https://eur-lex.europa.eu/eli/reg_del/2017/589/oj/eng", "2017-04-20", "Supplements Directive 2014/65/EU (MiFID II), Article 17"),
        new("celex-32015r0751", "IFR", "Regulation (EU) 2015/751 (Interchange Fee Regulation)", "regime:payments", "CELEX 32015R0751",
            "http://data.europa.eu/eli/reg/2015/751/oj", "https://eur-lex.europa.eu/eli/reg/2015/751/oj/eng", "2015-06-08", "Directly applicable"),
    ];

    private static readonly DutySpec[] TradingDuties =
    [
        new("obl-trading-order-routing-best-result", "celex-32017r0565", "Article 65", "Obtain the best possible result when routing client orders to other firms", "conduct",
            "Securities and derivatives orders passed on for execution", "Per routed order; policy reviewed yearly", "5 years", "execution", "2018-01-03",
            "When the firm passes client orders to other firms for execution, it takes all sufficient steps to obtain the best possible result for the client, keeps a policy naming the firms it uses and monitors how well that policy works.",
            "När företaget skickar kundorder vidare till andra företag för utförande vidtar det alla tillräckliga åtgärder för att uppnå bästa möjliga resultat för kunden, har en policy som anger vilka företag det använder och följer upp hur väl policyn fungerar.",
            ["product_type:shares", "product_type:derivatives", "legal_entity:bank", "service_type:execution_only", "client_category:retail", "client_category:professional"]),
        new("obl-trading-algo-pre-trade-controls", "celex-32017r0589", "Article 15", "Run pre-trade controls on every order an algorithm enters", "technical",
            "All financial instruments traded algorithmically", "Per order entered", "5 years", "execution", "2018-01-03",
            "A firm that trades algorithmically applies pre-trade controls on order entry for every financial instrument: price collars, maximum order values, maximum order volumes and maximum message limits.",
            "Ett företag som handlar algoritmiskt tillämpar kontroller före handel när order läggs in, för varje finansiellt instrument: priskorridorer, högsta ordervärde, högsta ordervolym och högsta antal meddelanden.",
            ["product_type:shares", "product_type:derivatives", "legal_entity:bank"]),
        new("obl-cards-interchange-caps", "celex-32015r0751", "Articles 3 and 4", "Keep interchange fees on consumer card transactions within the caps", "conduct",
            "Consumer debit and credit cards", "Per card transaction", "", "fees", "2015-12-09",
            "A payment service provider neither offers nor requests an interchange fee above 0.2 % of the transaction value on a consumer debit card transaction, or above 0.3 % on a consumer credit card transaction.",
            "En betaltjänstleverantör varken erbjuder eller begär en förmedlingsavgift över 0,2 % av transaktionsvärdet för en debetkortstransaktion för konsumenter, eller över 0,3 % för en kreditkortstransaktion för konsumenter.",
            ["product_type:cards", "licensed_activity:card_issuing", "legal_entity:bank", "client_category:retail"]),
        // Article 76 of the same regulation, in our own words (its text as published in OJ L 87 of 31 March 2017, applying from 3 January 2018).
        new(SweptObligation, "celex-32017r0565", "Article 76", "Keep a written policy for recording telephone conversations and electronic communications", "record_keeping",
            "Client order services", "Ongoing; policy reviewed periodically", "5 years", "documentation", "2018-01-03",
            "The firm keeps a written policy for recording telephone conversations and electronic communications that relate to client orders, names the conversations and communications in scope, and monitors that the records are kept.",
            "Företaget har en skriftlig policy för inspelning av telefonsamtal och elektronisk kommunikation som rör kundorder, anger vilka samtal och vilken kommunikation som omfattas och följer upp att inspelningarna sparas.",
            ["legal_entity:bank", "service_type:execution_only"]),
    ];

    // The decisions a Trading entry reads once reach is on (ACC-04). Each reason is one sentence, so
    // the stand-in model quotes it whole.
    private static readonly Decision[] TradingDecisions =
    [
        new("obl-trading-order-routing-best-result", "We route retail and professional client orders in shares and derivatives to other brokers for execution.",
            "compliant", "high", "Order routing", "Smart order router", "Venue and broker quality reviews", 140, "",
            "Every order the smart order router passes to another broker is a routed order, including orders split across brokers."),
        new("obl-trading-algo-pre-trade-controls", "Our trading desk runs algorithms that enter orders on trading venues.",
            "partly_compliant", "medium", "Algorithmic trading", "Pre-trade risk gateway", "Limit configuration log", 110,
            "Maximum message limits are not yet set for the newest venue.",
            "The smart order router is an algorithm for us, so its orders pass the same pre-trade controls as the desk's."),
    ];

    // The agent journeys' world (e2e_seed.py, EXPECTED_CHUNK11): what one more weekly run of the
    // organisation's own agent would take past the cap, and the costs of the runs before it.
    internal const string LibraryAgent = "watch-sweeper";
    internal const string OwnAgent = "scope-researcher";
    /// <summary>The library team's identity for the sweeper, which an organisation administrator cannot revoke.</summary>
    internal const string SweeperIdentity = "Watch sweeper on Agent Runtime";
    private const decimal MonthlyCap = 7.00m;
    private static readonly decimal[] MonthCosts = [2.10m, 1.85m, 2.30m];
    private static readonly decimal[] EarlierCosts = [1.95m, 2.05m];
    private const int RunMinutes = 14;

    /// <summary>
    /// What the agent journeys read (AGT-S4 to AGT-S7, AGT-S10, AGT-S13, ACC-S1, ACC-S6, ACC-S13):
    /// the trading world an agent access entry is narrowed to, the duty the watch agent versions,
    /// the library team's sweeper running at its second version with a run on each, and the
    /// organisation's own agent with a month of runs just under its cap.
    /// </summary>
    private static async Task<int> SeedAgents(Context seed)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'seed', true)");
        var rows = await SeedTradingWorld(seed);
        rows += await SeedAgentRuns(seed);
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");
        return rows;
    }

    private static async Task<int> SeedTradingWorld(Context seed)
    {
        var rows = 0;
        var dimensions = await seed.Sql.Map("SELECT key, id FROM term_dimension");
        foreach (var term in TradingTerms)
        {
            var id = SeedSql.Id("taxonomy_term", $"{term.Dimension}:{term.Key}");
            await seed.Seeded("taxonomy_term", id, $"{term.Dimension}:{term.Key}", new
            {
                id,
                key = term.Key,
                usage_note = term.UsageNote,
                sort_order = term.SortOrder,
                active = true,
                is_system = false,
                version = 1,
                verified_origin = "",
                created = seed.Now,
                dimension_id = dimensions[term.Dimension],
            }, new { dimension = term.Dimension, key = term.Key });
            await seed.Sql.Insert("taxonomy_term_label", new { id = SeedSql.Id("taxonomy_term_label", $"{term.Dimension}:{term.Key}:en"), language = "en", text = term.En, is_original = true, is_machine = false, term_id = id });
            await seed.Sql.Insert("taxonomy_term_label", new { id = SeedSql.Id("taxonomy_term_label", $"{term.Dimension}:{term.Key}:sv"), language = "sv", text = term.Sv, is_original = false, is_machine = false, term_id = id });
            rows++;
        }
        var terms = await Terms(seed);
        foreach (var term in TradingFootprint)
        {
            var id = SeedSql.Id("footprint_term", term);
            await seed.Seeded("footprint_term", id, term, new { id, added_at = seed.At(-200), term_id = terms[term], added_by_id = seed.Person("admin") }, new { term });
            rows++;
        }

        var department = SeedSql.Id("org_unit", TradingDepartment);
        var bank = SeedSql.Id("org_unit", "Example Bank AB");
        await seed.Seeded("org_unit", department, TradingDepartment, new
        {
            id = department,
            kind = "business_area",
            name = TradingDepartment,
            org_number = "",
            lei = "",
            country_code = "SE",
            active = true,
            version = 1,
            parent_id = bank,
            entity_term_id = (Guid?)null,
            head_user_id = (Guid?)null,
        }, new { Kind = "business_area", parentId = bank });
        foreach (var product in TradingProducts)
        {
            var id = SeedSql.Id("tenant_product", product.Name);
            await seed.Seeded("tenant_product", id, product.Name, new
            {
                id,
                name = product.Name,
                description = "",
                status = product.Status,
                version = 1,
                org_unit_id = SeedSql.Id("org_unit", product.Unit),
                owner_user_id = seed.Person(product.Owner),
            }, new { product.Status, terms = product.Terms });
            foreach (var term in product.Terms)
                await seed.Sql.Insert("tenant_product_term", new { id = SeedSql.Id("tenant_product_term", $"{product.Name}:{term}"), product_id = id, term_id = terms[term] });
        }
        var team = SeedSql.Id("team", TradingTeam);
        await seed.Seeded("team", team, $"team:{TradingTeam}", new
        {
            id = team,
            key = TradingTeam,
            kind = (string?)null,
            usage_note = "",
            sort_order = await seed.Sql.Scalar<int>("SELECT coalesce(max(sort_order), 0) + 1 FROM team"),
            active = true,
            is_system = false,
            is_default = false,
            created = seed.At(-200),
            version = 1,
            email = "",
            org_unit_id = department,
        }, new { orgUnitId = department });
        await seed.Sql.Insert("team_label", new { id = SeedSql.Id("team_label", $"{TradingTeam}:en"), language = "en", text = "Trading", is_original = true, is_machine = false, vocabulary_id = team });
        await seed.Sql.Insert("team_label", new { id = SeedSql.Id("team_label", $"{TradingTeam}:sv"), language = "sv", text = "Handel", is_original = false, is_machine = false, vocabulary_id = team });
        rows += 2 + TradingProducts.Length;

        var levels = await seed.Sql.Map("SELECT key, id FROM instrument_level");
        var dutyTypes = await seed.Sql.Map("SELECT key, id FROM duty_type");
        var tags = await seed.Sql.Map("SELECT key, id FROM library_tag");
        var eu = await seed.Sql.Scalar<Guid>("SELECT id FROM jurisdiction WHERE key = 'eu'");
        var legislator = await seed.Sql.Scalar<Guid>("SELECT id FROM authority WHERE key = 'eu-legislator'");
        var verified = seed.Midnight(new DateOnly(2026, 9, 25));
        foreach (var instrument in TradingInstruments)
        {
            var id = SeedSql.Id("instrument", instrument.Key);
            await seed.Seeded("instrument", id, instrument.Key, new
            {
                id,
                stable_key = instrument.Key,
                short_name = instrument.ShortName,
                official_ref = instrument.OfficialRef,
                eli_uri = instrument.EliUri,
                source_url = instrument.SourceUrl,
                binding = true,
                in_force_from = DateOnly.Parse(instrument.InForceFrom, System.Globalization.CultureInfo.InvariantCulture),
                in_force_from_precision = "day",
                in_force_to = (DateOnly?)null,
                in_force_to_precision = "day",
                implements_note = instrument.ImplementsNote,
                status = "active",
                created_origin = "user",
                last_verified_at = verified,
                verified_origin = "",
                created_at = seed.Now,
                authority_id = legislator,
                jurisdiction_id = eu,
                level_id = levels["eu_regulation"],
                regime_id = terms[instrument.Regime],
            }, new { stableKey = instrument.Key });
            await seed.Sql.Insert("instrument_title", new { id = SeedSql.Id("instrument_title", instrument.Key), text = instrument.Name, is_original = true, is_machine = false, instrument_id = id, language_id = "en" });
            rows++;
        }
        foreach (var duty in TradingDuties)
        {
            var id = SeedSql.Id("obligation", duty.Key);
            var instrument = TradingInstruments.Single(i => i.Key == duty.Instrument);
            await seed.Seeded("obligation", id, duty.Key, new
            {
                id,
                stable_key = duty.Key,
                ref_label = duty.RefLabel,
                product_scope = duty.ProductScope,
                trigger_frequency = duty.TriggerFrequency,
                retention = duty.Retention,
                sanction_exposure = "FI remark, warning or sanction fee",
                status = "active",
                created_origin = "user",
                created_model = "",
                source_url = instrument.SourceUrl,
                source_label = $"{instrument.OfficialRef}, {duty.RefLabel}",
                last_verified_at = verified,
                verified_origin = "",
                created_at = seed.Now,
                instrument_id = SeedSql.Id("instrument", duty.Instrument),
                duty_type_id = dutyTypes[duty.DutyType],
            }, new { stableKey = duty.Key });
            await seed.Sql.Insert("obligation_title", new { id = SeedSql.Id("obligation_title", duty.Key), text = duty.Title, is_original = true, is_machine = false, language_id = "en", obligation_id = id });
            await seed.Sql.Insert("obligation_tag", new { id = SeedSql.Id("obligation_tag", $"{duty.Key}:{duty.Tag}"), obligation_id = id, tag_id = tags[duty.Tag] });
            var version = SeedSql.Id("obligation_version", $"{duty.Key}:1");
            await seed.Sql.Insert("obligation_version", new
            {
                id = version,
                version_number = 1,
                effective_from = DateOnly.Parse(duty.EffectiveFrom, System.Globalization.CultureInfo.InvariantCulture),
                effective_from_precision = "day",
                verified_origin = "",
                created_at = seed.Now,
                obligation_id = id,
            });
            await seed.Sql.Insert("obligation_summary", new { id = SeedSql.Id("obligation_summary", $"{version}:en"), text = duty.SummaryEn, is_original = true, is_machine = false, language_id = "en", version_id = version });
            await seed.Sql.Insert("obligation_summary", new { id = SeedSql.Id("obligation_summary", $"{version}:sv"), text = duty.SummarySv, is_original = false, is_machine = true, language_id = "sv", version_id = version });
            foreach (var term in duty.Terms)
                await seed.Sql.Insert("obligation_term", new { id = SeedSql.Id("obligation_term", $"{duty.Key}:{term}"), obligation_id = id, term_id = terms[term] });
            rows++;
        }

        var statuses = await seed.Sql.Map("SELECT key, id FROM compliance_status");
        var risks = await seed.Sql.Map("SELECT key, id FROM risk_rating");
        foreach (var decision in TradingDecisions)
        {
            var id = SeedSql.Id("tenant_obligation", decision.Obligation);
            await seed.Seeded("tenant_obligation", id, decision.Obligation, new
            {
                id,
                applicability = "applies",
                applicability_reason = decision.Reason,
                applicability_decided_at = seed.At(-20),
                status_note = decision.StatusNote,
                process = decision.Process,
                system = decision.System,
                evidence_location = decision.Evidence,
                next_review_date = seed.Day(decision.ReviewInDays),
                version = 1,
                updated_at = seed.At(-20),
                applicability_decided_by_id = seed.Person("approver"),
                compliance_contact_id = seed.Person("approver"),
                compliance_status_id = statuses[decision.Status],
                first_line_owner_id = (Guid?)null,
                obligation_id = SeedSql.Id("obligation", decision.Obligation),
                owner_team_id = team,
                risk_rating_id = risks[decision.Risk],
            }, new { applicability = "applies", complianceStatus = decision.Status, riskRating = decision.Risk, nextReviewDate = seed.Day(decision.ReviewInDays) });
            var reading = SeedSql.Id("interpretation", $"{decision.Obligation}:1");
            await seed.Seeded("interpretation", reading, decision.Obligation, new
            {
                id = reading,
                version_number = 1,
                body = decision.Reading,
                created_at = seed.At(-90),
                superseded_at = (DateTime?)null,
                author_id = seed.Person("complianceOfficer"),
                tenant_obligation_id = id,
            }, new { VersionNumber = 1 });
            rows++;
        }
        return rows;
    }

    private static async Task<int> SeedAgentRuns(Context seed)
    {
        // AGT-S4: the sweeper at two versions, the second published again from the first, and running.
        var sweeper = await seed.Sql.Scalar<Guid>("SELECT id FROM agent WHERE key = @p1", LibraryAgent);
        var firstVersion = await seed.Sql.Scalar<Guid>("SELECT id FROM agent_version WHERE agent_id = @p1 AND version_number = 1", sweeper);
        var secondVersion = SeedSql.Id("agent_version", $"{LibraryAgent}:2");
        if (await seed.Sql.Execute("""
                INSERT INTO agent_version (id, version_number, model, prompt_path, tools, change_note, published_at, agent_id, published_by_id)
                SELECT @p1, 2, model, prompt_path, tools, @p2, @p3, agent_id, @p4 FROM agent_version WHERE id = @p5
                ON CONFLICT DO NOTHING
                """, secondVersion, "Version 1's prompt and tools, published again so the journeys find a version history.", seed.At(-14), seed.Person("platform"), firstVersion) == 1)
            await seed.Sql.Execute("UPDATE agent SET current_version = 2, active = true WHERE id = @p1 AND current_version = 1", sweeper);

        // A scheduled run on each version, and this week's, so the schedule opens none of its own
        // while the journeys run: the stand-in runner would leave it failed.
        var model = await seed.Sql.Scalar<string>("SELECT model FROM agent_version WHERE id = @p1", firstVersion);
        var today = seed.Midnight(seed.Today);
        var monday = seed.Now.Date.AddDays(-(((int)seed.Now.DayOfWeek + 6) % 7));
        var libraryStats = new Jsonb("""{"modelCalls":18,"fetches":40,"sourcesChecked":12,"changesRegistered":2,"proposalsSubmitted":1}""");
        foreach (var (key, version, started, cost) in new[]
        {
            ("sweeper-on-v1", firstVersion, today.AddDays(-21), 3.40m),
            ("sweeper-on-v2", secondVersion, today.AddDays(-7), 3.15m),
            ("sweeper-this-week", secondVersion, DateTime.SpecifyKind(monday, DateTimeKind.Utc), 3.05m),
        })
            await SeededRun(seed, key, sweeper, version, null, started, cost, model, libraryStats, new Jsonb("{}"), null);

        // AGT-S5, AGT-S6: the organisation's own agent, weekly over every market it follows, the cap, and
        // runs dated in whole weeks back but never across the first of the month, so the month's
        // spend is the same on any day.
        var definition = await seed.Sql.Scalar<Guid>("SELECT id FROM agent WHERE key = @p1", OwnAgent);
        var ownVersion = await seed.Sql.Scalar<Guid>("SELECT v.id FROM agent_version v JOIN agent a ON a.id = v.agent_id AND a.current_version = v.version_number WHERE a.id = @p1", definition);
        var scope = new Jsonb("""{"jurisdictions":[],"terms":[]}""");
        var own = SeedSql.Id("tenant_agent", OwnAgent);
        await seed.Seeded("tenant_agent", own, OwnAgent, new
        {
            id = own,
            enabled = true,
            cadence = "weekly",
            run_hour = (short)0,
            next_run_at = today.AddDays(7),
            scope,
            pause_reason = "",
            updated_at = seed.At(-30),
            agent_id = definition,
            updated_by_id = seed.Person("admin"),
        }, new { agent = OwnAgent, enabled = true, cadence = "weekly" });
        var budget = SeedSql.Id("tenant_agent_budget", "cap");
        await seed.Seeded("tenant_agent_budget", budget, "Monthly cap", new
        {
            id = budget,
            monthly_cap = MonthlyCap,
            currency = "EUR",
            updated_at = seed.At(-30),
            updated_by_id = seed.Person("admin"),
        }, new { monthlyCap = MonthlyCap, currency = "EUR" });

        var first = new DateOnly(seed.Today.Year, seed.Today.Month, 1);
        var starts = MonthCosts.Select((_, n) => seed.Today.AddDays(-7 * n) is var day && day > first ? day : first)
            .Concat(EarlierCosts.Select((_, n) => first.AddDays(-7 * (n + 1)))).ToArray();
        var ownStats = new Jsonb("""{"modelCalls":6,"fetches":9,"sourcesChecked":4}""");
        var costs = MonthCosts.Concat(EarlierCosts).ToArray();
        for (var n = 0; n < costs.Length; n++)
            await SeededRun(seed, $"own-{n}", definition, ownVersion, own, seed.Midnight(starts[n]), costs[n], model, ownStats, scope, (41_000L, 3_200L));

        // SPEC 4.2: the sweeper's identity on Agent Runtime, which the library team registered. An
        // organisation administrator, who manages agents but not the library team's, is refused
        // when they try to revoke it; no journey revokes it or calls with it.
        var principal = SeedSql.Id("machine_principal", SweeperIdentity);
        await seed.Seeded("machine_principal", principal, SweeperIdentity, new
        {
            id = principal,
            kind = "agent",
            name = SweeperIdentity,
            issuer = "google",
            subject = "watch-sweeper@seb-compliance-watch-e2e.iam.gserviceaccount.com",
            scopes = new[] { "agent-runs:write", "library:read", "search:read", "sources:write", "changes:write", "proposals:write" },
            agent_id = sweeper,
            agent_access_id = (Guid?)null,
            created_at = seed.At(-30),
            created_by_id = seed.Person("platform"),
            revoked_at = (DateTime?)null,
            last_used_at = (DateTime?)null,
        }, new { kind = "agent", agent = LibraryAgent, issuer = "google" });
        return 6 + costs.Length;
    }

    /// <summary>One closed scheduled run, never ending after now.</summary>
    private static Task<bool> SeededRun(Context seed, string key, Guid agent, Guid version, Guid? ownAgent, DateTime started, decimal cost, string model, Jsonb stats, Jsonb scope, (long In, long Out)? tokens) =>
        seed.Sql.Insert("agent_run", new
        {
            id = SeedSql.Id("agent_run", key),
            trigger = "schedule",
            started_at = started,
            finished_at = started.AddMinutes(RunMinutes) < seed.Now ? started.AddMinutes(RunMinutes) : seed.Now,
            status = "succeeded",
            model,
            pipeline_version = "0.4",
            stats,
            output_ref = "",
            error = "",
            idempotency_key = "",
            external_session_id = "",
            scope,
            cost,
            tokens_in = tokens?.In,
            tokens_out = tokens?.Out,
            agent_id = agent,
            agent_version_id = version,
            tenant_agent_id = ownAgent,
        });
}
