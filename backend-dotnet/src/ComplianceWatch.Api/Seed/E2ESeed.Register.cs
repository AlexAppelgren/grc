namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    private sealed record Entry(
        string Obligation, string Applicability, string Reason, string Status, string Risk, string? Owner,
        string Process, string System, string Evidence, int ReviewInDays, string StatusNote = "", string? OwnerTeam = null);

    private sealed record EntityScope(string Obligation, string Unit, string Status, string Risk, string Owner, string Process, string System, string Evidence, int ReviewInDays, string StatusNote = "");

    private sealed record Assessment(string Obligation, int DaysAgo, string Method, string Status, string Risk, string Rationale, string AssessedBy);

    private sealed record Reading(string Obligation, int VersionNumber, int DaysAgo, string Body, string Author);

    private sealed record GapSpec(string Obligation, string Title, string Description, string Severity, string Source, string Status, string Owner, string IdentifiedBy, int IdentifiedDaysAgo, int TargetInDays, string Remediation = "");

    private sealed record Item(string Kind, string Name, string Reference, string Owner, string[] LinkedTo);

    /// <summary>REG-S3: the obligation kept per legal entity, with a different status on each.</summary>
    internal const string SpanningObligation = "obl-product-governance";
    /// <summary>REG-S7: the obligation assessed twice over a year, read in two versions.</summary>
    internal const string HistoryObligation = "obl-appropriateness";
    /// <summary>REG-01: the obligation that does not apply, with the status it had before kept.</summary>
    internal const string NotApplyingObligation = "obl-gdpr-article-22";

    // e2e_seed.py's EXPECTED_ORG_REGISTER for the prototype's bank, without J-11's trading duties.
    private static readonly Entry[] Entries =
    [
        new(HistoryObligation, "applies", "We offer execution in complex instruments in digital channels.", "compliant", "high",
            "owner", "Digital trading onboarding", "Knowledge test service", "Test result store", 76),
        new("obl-suitability", "applies", "Advised services are offered in branch and private banking.", "compliant", "high",
            null, "Investment advice", "Advice tool", "Suitability report per session", 76, OwnerTeam: RetailTeam),
        new("obl-esma-warnings", "applies", "Warnings are shown in the digital order flow.", "gap", "medium",
            "owner", "Digital trading onboarding", "Order flow", "Order flow release notes", 19,
            "The warning can be dismissed with one tap and the choice is not logged."),
        new("obl-costs-charges", "applies", "Applies to all securities services to retail clients.", "partly_compliant", "medium",
            "complianceOfficer", "Order flow and annual statements", "Cost engine", "Ex ante and ex post statements", 19,
            "Currency exchange cost is missing from the ex ante view for foreign shares."),
        new(ResearchObligation, "applies", "External research is bought for house view and model portfolios.", "not_assessed", "medium",
            "owner", "Research procurement", "", "Research budget decisions", -5, "New version not yet assessed."),
        new(SpanningObligation, "applies", "We both manufacture and distribute instruments.", "partly_compliant", "medium",
            "complianceOfficer", "Product approval", "Product register", "Target market decisions and reviews", 127),
        new("obl-client-assets", "applies", "Custody is part of every account.", "compliant", "high",
            "complianceOfficer", "Custody operations", "Securities ledger", "Reconciliation reports", 50),
        new("obl-isk-approved-assets", "applies", "Every ISK holds only instruments the eligibility flag allows.", "compliant", "medium",
            "leaver", "Instrument set-up", "Instrument master data", "Eligibility flag per instrument", 156),
        new("obl-isk-control-statements", "applies", "We report standard income for every ISK we keep.", "compliant", "medium",
            "leaver", "Year-end tax reporting", "Tax reporting engine", "Submitted control statements", 75),
        new("obl-priips-kid", "applies", "Kapitalförsäkring is a packaged insurance-based investment product.", "compliant", "low",
            "leaver", "Insurance sales", "Document service", "Delivery log", 227),
        new("obl-switch-documentation", "applies", "Sanction practice shows this is enforced for assets inside insurance wrappers.", "compliant", "high",
            "owner", "Insurance advice", "Advice tool", "Switch cost-benefit notes", 152),
        new("obl-dora-ict-register", "applies", "Includes AI coding tools and model providers used in delivery.", "partly_compliant", "medium",
            "owner", "Third-party risk management", "Supplier register", "Register of information", 36,
            "AI coding tools and model providers are not yet in the register."),
        new(NotApplyingObligation, "does_not_apply",
            "A person reviews every appropriateness outcome before it takes effect, so no decision is solely automated.",
            "partly_compliant", "medium", "complianceOfficer", "Digital trading onboarding", "Knowledge test service", "Review log", 6),
    ];

    private static readonly EntityScope[] EntityScopes =
    [
        new(SpanningObligation, "Example Bank AB", "compliant", "medium", "complianceOfficer", "Product approval", "Product register", "Target market decisions and reviews", 127),
        new(SpanningObligation, "Example Fonder AB", "partly_compliant", "medium", "owner", "Fund launch approval", "Fund register", "Fund target market decisions", 35,
            "Negative target markets are not yet set for the two newest funds."),
    ];

    private static readonly Assessment[] Assessments =
    [
        new(HistoryObligation, 330, "self_assessment", "partly_compliant", "high",
            "The knowledge test covers most complex instruments, but warrants and certificates are not yet in it.", "owner"),
        new(HistoryObligation, 30, "second_line_review", "compliant", "high",
            "Every complex instrument now triggers the knowledge test, and the sampled orders all show a stored result.", "complianceOfficer"),
        new(NotApplyingObligation, 200, "self_assessment", "partly_compliant", "medium",
            "Safeguards exist, but the right to a human review is not described to the client.", "complianceOfficer"),
    ];

    private static readonly Reading[] Readings =
    [
        new(HistoryObligation, 1, 330, "Complex instruments are those ESMA lists; we read warrants as outside the list until FI says otherwise.", "owner"),
        new(HistoryObligation, 2, 30, "Every instrument outside the non-complex list in FFFS 2017:2 is complex for us, warrants and certificates included.", "complianceOfficer"),
    ];

    private static readonly GapSpec[] Gaps =
    [
        new("obl-esma-warnings", "The warning can be dismissed with one tap and the choice is not logged",
            "ESMA expects warnings to be prominent and the client's choice to be recorded. Today the order flow lets the client tap past the warning, and nothing is stored.",
            "medium", "assessment", "remediating", "owner", "complianceOfficer", 36, 60,
            "Add a confirmation step to the order flow and store the client's choice with the order."),
        new(ResearchObligation, "No documented research budget per strategy",
            "The new rules allow joint payment for research and execution only with a documented budget and a yearly quality assessment. Neither exists yet.",
            "medium", "change_case", "open", "owner", "complianceOfficer", 15, 35),
        new("obl-costs-charges", "Currency exchange cost is missing from the ex ante view",
            "The ex ante cost view for foreign shares leaves out the currency exchange cost the client pays on every order.",
            "high", "assessment", "open", "complianceOfficer", "complianceOfficer", 20, 45),
        new("obl-isk-control-statements", "Corrections after the filing date are sent by hand",
            "A corrected control statement after the filing date is keyed in by hand, and the corrections are not logged.",
            "low", "audit", "open", "leaver", "complianceOfficer", 40, 120),
    ];

    private static readonly Item[] Items =
    [
        new("procedure", "Knowledge test in digital onboarding", "PRO-031", "owner", [HistoryObligation]),
        new("policy", "Investment advice", "POL-007", "complianceOfficer", ["obl-suitability"]),
        new("procedure", "Research procurement", "PRO-044", "owner", [ResearchObligation]),
        new("control", "Switch documentation sample test", "CTL-112", "owner", ["obl-switch-documentation"]),
        // REG-S8 links these two itself, so they wait here unlinked.
        new("policy", "Client asset policy", "POL-014", "complianceOfficer", []),
        new("control", "Daily reconciliation", "CTL-203", "complianceOfficer", []),
    ];

    /// <summary>
    /// The register (REG-01 to REG-08): entries with applicability, status, risk and owners;
    /// the spanning obligation per legal entity; assessment history; the bank's readings; gaps;
    /// internal policies, procedures and controls with their links.
    /// </summary>
    private static async Task<int> SeedRegister(Context seed)
    {
        var statuses = await seed.Sql.Map("SELECT key, id FROM compliance_status");
        var risks = await seed.Sql.Map("SELECT key, id FROM risk_rating");
        var gapSources = await seed.Sql.Map("SELECT key, id FROM gap_source");
        var gapStatuses = await seed.Sql.Map("SELECT key, id FROM gap_status");
        var linkKinds = await seed.Sql.Map("SELECT key, id FROM link_kind");
        var decidedBy = seed.Person("approver");
        Guid Entry(string obligation) => SeedSql.Id("tenant_obligation", obligation);

        foreach (var entry in Entries)
        {
            var id = Entry(entry.Obligation);
            await seed.Seeded("tenant_obligation", id, entry.Obligation, new
            {
                id,
                applicability = entry.Applicability,
                applicability_reason = entry.Reason,
                applicability_decided_at = seed.At(-20),
                status_note = entry.StatusNote,
                process = entry.Process,
                system = entry.System,
                evidence_location = entry.Evidence,
                next_review_date = seed.Day(entry.ReviewInDays),
                version = 1,
                updated_at = seed.At(-20),
                applicability_decided_by_id = decidedBy,
                compliance_contact_id = seed.Person("approver"),
                compliance_status_id = statuses[entry.Status],
                first_line_owner_id = entry.Owner is null ? (Guid?)null : seed.Person(entry.Owner),
                obligation_id = SeedSql.Id("obligation", entry.Obligation),
                owner_team_id = entry.OwnerTeam is null ? (Guid?)null : SeedSql.Id("team", entry.OwnerTeam),
                risk_rating_id = risks[entry.Risk],
            }, new { entry.Applicability, complianceStatus = entry.Status, riskRating = entry.Risk, nextReviewDate = seed.Day(entry.ReviewInDays) });
        }

        foreach (var scope in EntityScopes)
        {
            var id = SeedSql.Id("tenant_obligation_scope", $"{scope.Obligation}:{scope.Unit}");
            await seed.Seeded("tenant_obligation_scope", id, scope.Obligation, new
            {
                id,
                applicability = "applies",
                applicability_reason = Entries.Single(e => e.Obligation == scope.Obligation).Reason,
                applicability_decided_at = seed.At(-20),
                status_note = scope.StatusNote,
                process = scope.Process,
                system = scope.System,
                evidence_location = scope.Evidence,
                next_review_date = seed.Day(scope.ReviewInDays),
                version = 1,
                updated_at = seed.At(-20),
                applicability_decided_by_id = decidedBy,
                compliance_status_id = statuses[scope.Status],
                org_unit_id = SeedSql.Id("org_unit", scope.Unit),
                owner_id = seed.Person(scope.Owner),
                risk_rating_id = risks[scope.Risk],
                tenant_obligation_id = Entry(scope.Obligation),
            }, new { orgUnitId = SeedSql.Id("org_unit", scope.Unit), complianceStatus = scope.Status });
        }

        foreach (var assessment in Assessments)
        {
            var id = SeedSql.Id("compliance_assessment", $"{assessment.Obligation}:{assessment.DaysAgo}");
            await seed.Seeded("compliance_assessment", id, assessment.Obligation, new
            {
                id,
                method = assessment.Method,
                rationale = assessment.Rationale,
                assessed_at = seed.At(-assessment.DaysAgo),
                assessed_by_id = seed.Person(assessment.AssessedBy),
                risk_rating_id = risks[assessment.Risk],
                status_id = statuses[assessment.Status],
                tenant_obligation_id = Entry(assessment.Obligation),
            }, new { assessment.Method, assessment.Status });
        }

        foreach (var reading in Readings)
        {
            var id = SeedSql.Id("interpretation", $"{reading.Obligation}:{reading.VersionNumber}");
            var next = Readings.FirstOrDefault(r => r.Obligation == reading.Obligation && r.VersionNumber == reading.VersionNumber + 1);
            await seed.Seeded("interpretation", id, reading.Obligation, new
            {
                id,
                version_number = reading.VersionNumber,
                body = reading.Body,
                created_at = seed.At(-reading.DaysAgo),
                superseded_at = next is null ? (DateTime?)null : seed.At(-next.DaysAgo),
                author_id = seed.Person(reading.Author),
                tenant_obligation_id = Entry(reading.Obligation),
            }, new { reading.VersionNumber });
        }

        foreach (var gap in Gaps)
        {
            var id = SeedSql.Id("gap", $"{gap.Obligation}:{gap.Title}");
            await seed.Seeded("gap", id, gap.Obligation, new
            {
                id,
                title = gap.Title,
                description = gap.Description,
                identified_at = seed.At(-gap.IdentifiedDaysAgo),
                target_date = seed.Day(gap.TargetInDays),
                remediation = gap.Remediation,
                acceptance_note = "",
                version = 1,
                identified_by_id = seed.Person(gap.IdentifiedBy),
                owner_id = seed.Person(gap.Owner),
                severity_id = risks[gap.Severity],
                source_id = gapSources[gap.Source],
                status_id = gapStatuses[gap.Status],
                tenant_obligation_id = Entry(gap.Obligation),
            }, new { gap.Severity, gap.Source, gap.Status, targetInDays = gap.TargetInDays });
        }

        foreach (var item in Items)
        {
            var id = SeedSql.Id("internal_item", $"{item.Kind}:{item.Name}");
            await seed.Seeded("internal_item", id, item.Name, new
            {
                id,
                name = item.Name,
                reference = item.Reference,
                url = "",
                external_system = "",
                external_ref = "",
                active = true,
                kind_id = linkKinds[item.Kind],
                owner_user_id = seed.Person(item.Owner),
            }, new { item.Kind, item.Reference });
            foreach (var obligation in item.LinkedTo)
            {
                var link = SeedSql.Id("internal_link", $"{item.Name}:{obligation}");
                await seed.Seeded("internal_link", link, obligation, new
                {
                    id = link,
                    label = item.Name,
                    url = "",
                    external_ref = item.Reference,
                    created_at = seed.At(-60),
                    created_by_id = seed.Person(item.Owner),
                    internal_item_id = id,
                    tenant_obligation_id = Entry(obligation),
                }, new { internalItemId = id, externalRef = item.Reference });
            }
        }
        return Entries.Length;
    }

    /// <summary>
    /// The one standard the units journeys answer for (REG-S12 to REG-S16, J-10): ISO/IEC
    /// 27001:2022 as public facts and one duty to conform in our own words, never its text
    /// (INV-08, D-35), as backend/apps/library/fixtures/e2e_standard.json holds it. The
    /// organisation follows no standard as seeded, so it sits outside the scope until a journey
    /// adds it. Fixed ids and inserts that change nothing when a row is there, so a library
    /// seed that writes the same standard under the same ids and this one never disagree.
    /// </summary>
    private static async Task<int> SeedRegisterStandard(Context seed)
    {
        const string instrumentKey = "iso-iec-27001-2022";
        const string obligationKey = "iso-iec-27001-2022-conformance";
        const string catalogue = "https://webstore.iec.ch/en/publication/79694";
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'seed', true)");
        var terms = await Terms(seed);
        var levels = await seed.Sql.Map("SELECT key, id FROM instrument_level");
        var jurisdictions = await seed.Sql.Map("SELECT key, id FROM jurisdiction");
        var dutyTypes = await seed.Sql.Map("SELECT key, id FROM duty_type");

        var authority = SeedSql.Id("authority", "iso-iec");
        await seed.Sql.Insert("authority", new
        {
            id = authority, key = "iso-iec", short_name = "ISO/IEC",
            name = "International Organization for Standardization and International Electrotechnical Commission",
            url = "https://webstore.iec.ch/", jurisdiction_id = jurisdictions["intl"],
        });
        var instrument = SeedSql.Id("instrument", instrumentKey);
        var verified = seed.Midnight(new DateOnly(2026, 9, 19));
        await seed.Seeded("instrument", instrument, instrumentKey, new
        {
            id = instrument,
            stable_key = instrumentKey,
            short_name = "ISO/IEC 27001:2022",
            official_ref = "ISO/IEC 27001:2022",
            eli_uri = "",
            source_url = catalogue,
            binding = false,
            in_force_from = new DateOnly(2022, 10, 25),
            in_force_from_precision = "day",
            in_force_to = (DateOnly?)null,
            in_force_to_precision = "day",
            implements_note = "The Nordic national standards bodies adopt this edition under references of their own. Which adoption a bank certifies against is the bank's to record.",
            status = "active",
            created_origin = "user",
            last_verified_at = verified,
            verified_origin = "",
            created_at = seed.Now,
            authority_id = authority,
            jurisdiction_id = jurisdictions["intl"],
            level_id = levels["standard"],
            regime_id = terms["regime:ai_ict"],
        }, new { stableKey = instrumentKey });
        await seed.Sql.Insert("instrument_title", new
        {
            id = SeedSql.Id("instrument_title", instrumentKey), text = "ISO/IEC 27001:2022", is_original = true, is_machine = false, instrument_id = instrument, language_id = "en",
        });

        var obligation = SeedSql.Id("obligation", obligationKey);
        if (!await seed.Seeded("obligation", obligation, obligationKey, new
        {
            id = obligation,
            stable_key = obligationKey,
            ref_label = "ISO/IEC 27001:2022",
            product_scope = "",
            trigger_frequency = "",
            retention = "",
            sanction_exposure = "",
            status = "active",
            created_origin = "user",
            created_model = "",
            source_url = catalogue,
            source_label = "ISO/IEC 27001:2022, ISO/IEC 27001:2022",
            last_verified_at = verified,
            verified_origin = "",
            created_at = seed.Now,
            instrument_id = instrument,
            duty_type_id = dutyTypes["governance"],
        }, new { stableKey = obligationKey })) return 0;

        await seed.Sql.Insert("obligation_title", new
        {
            id = SeedSql.Id("obligation_title", obligationKey), text = "ISO/IEC 27001:2022 conformance", is_original = true, is_machine = false, language_id = "en", obligation_id = obligation,
        });
        await seed.Sql.Insert("obligation_term", new
        {
            id = SeedSql.Id("obligation_term", $"{obligationKey}:standard:iso_iec_27001"), obligation_id = obligation, term_id = terms["standard:iso_iec_27001"],
        });
        var version = SeedSql.Id("obligation_version", $"{obligationKey}:1");
        await seed.Sql.Insert("obligation_version", new
        {
            id = version, version_number = 1, effective_from = (DateOnly?)null, effective_from_precision = "day", verified_origin = "", created_at = seed.Now, obligation_id = obligation,
        });
        (string Language, string Text)[] summaries =
        [
            ("en", "A bank that has chosen to follow this edition meets every requirement it sets and can show that it does. The text of the standard is licensed: it is read at the publisher's catalogue, not here."),
            ("sv", "En bank som har valt att följa den här utgåvan uppfyller varje krav den ställer och kan visa att den gör det. Standardens text är licensierad: den läses i utgivarens katalog, inte här."),
        ];
        foreach (var (language, text) in summaries)
            await seed.Sql.Insert("obligation_summary", new
            {
                id = SeedSql.Id("obligation_summary", $"{version}:{language}"), text, is_original = language == "en", is_machine = language != "en", language_id = language, version_id = version,
            });
        return 1;
    }

    private sealed record FeedbackSpec(string Key, string From, string Category, string Status, string Title, string Description, string PagePath, int DaysAgo,
        string Response = "", string? RespondedBy = null);

    // FBK-01 to FBK-03: one of each category, an open one, one under review and one closed with the team's answer.
    private static readonly FeedbackSpec[] FeedbackRows =
    [
        new("export-register", "reader", "idea", "new", "Export the register to a spreadsheet",
            "I would like to take the register to the quarterly risk meeting as a spreadsheet, filtered on my legal entity.", "/applies", 4),
        new("due-dates-sorting", "contributor", "bug", "under_review", "Actions are not sorted by due date",
            "On a case with many actions the overdue ones end up in the middle of the list.", "/work", 9),
        new("weekly-briefing", "complianceOfficer", "improvement", "done", "Show the changes I own first in the briefing",
            "The weekly briefing lists every change; the ones I own get lost among the others.", "/briefing", 30,
            "The briefing now opens with the changes you own. Thank you for the suggestion.", "admin"),
    ];

    private static async Task<int> SeedFeedback(Context seed)
    {
        var categories = await seed.Sql.Map("SELECT key, id FROM feedback_category");
        var statuses = await seed.Sql.Map("SELECT key, id FROM feedback_status");
        foreach (var row in FeedbackRows)
        {
            var id = SeedSql.Id("feedback", row.Key);
            // The audit row names the feedback and its category only, never the sender's words (FBK-04).
            await seed.Seeded("feedback", id, $"Feedback {row.Category}", new
            {
                id,
                category_id = categories[row.Category],
                status_id = statuses[row.Status],
                title = row.Title,
                description = row.Description,
                page_path = row.PagePath,
                app_version = "e2e",
                user_agent = "",
                created_by_id = seed.Person(row.From),
                created_at = seed.At(-row.DaysAgo),
                response = row.Response,
                responded_by_id = row.RespondedBy is null ? (Guid?)null : seed.Person(row.RespondedBy),
                responded_at = row.RespondedBy is null ? (DateTime?)null : seed.At(-row.DaysAgo + 7),
                version = row.RespondedBy is null ? 1 : 2,
            }, new { category = row.Category, status = row.Status });
        }
        return FeedbackRows.Length;
    }
}
