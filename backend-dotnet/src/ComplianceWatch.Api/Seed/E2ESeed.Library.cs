using System.Text.Json;

namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    /// <summary>The obligation whose second version a proposal holds (HOM-S13's overdue review).</summary>
    internal const string ResearchObligation = "obl-research-payments";

    /// <summary>
    /// The prototype's library (Seed/prototype_data.json, a copy of the Django fixture
    /// backend/apps/library/fixtures/prototype_data.json): its instruments with their titles and
    /// relations, the provision tree with its text versions, and the obligations with their
    /// titles, versions and summaries, tags, terms, provisions and relations, plus the second
    /// version of the research obligation its open proposal carries, as load_library() writes
    /// them. Library rows, so written through the seed door the way 0002 writes reference rows.
    /// </summary>
    private static async Task<Dictionary<string, int>> SeedLibrary(Context seed)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'seed', true)");
        using var data = PrototypeData();
        var root = data.RootElement;
        var terms = await Terms(seed);
        var levels = await seed.Sql.Map("SELECT key, id FROM instrument_level");
        var jurisdictions = await seed.Sql.Map("SELECT key, id FROM jurisdiction");
        var jurisdictionLanguages = await seed.Sql.Map("SELECT j.key, l.id FROM jurisdiction j JOIN language l ON l.id = j.default_language_id");
        var languageKeys = (await seed.Sql.Map("SELECT key, id FROM language")).ToDictionary(kv => kv.Value, kv => kv.Key);
        var authorities = await seed.Sql.Map("SELECT key, id FROM authority");
        var relationTypes = await seed.Sql.Map("SELECT key, id FROM relation_type");
        var provisionKinds = await seed.Sql.Map("SELECT key, id FROM provision_kind");
        var dutyTypes = await seed.Sql.Map("SELECT key, id FROM duty_type");
        var tags = await seed.Sql.Map("SELECT key, id FROM library_tag");

        // An instrument is verified on its own date, else its obligations' latest, else the anchor (load_library).
        var latest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var o in root.GetProperty("obligations").EnumerateArray())
        {
            var instrument = Str(o, "instrument")!;
            var verified = Str(o, "last_verified_at") ?? "";
            if (string.CompareOrdinal(verified, latest.GetValueOrDefault(instrument, "")) > 0) latest[instrument] = verified;
        }
        var anchor = Str(root.GetProperty("_meta"), "anchor_date")!;

        var instruments = new Dictionary<string, (Guid Id, string OfficialRef, string SourceUrl)>(StringComparer.Ordinal);
        foreach (var i in root.GetProperty("instruments").EnumerateArray())
        {
            var key = Str(i, "stable_key")!;
            var id = SeedSql.Id("instrument", key);
            var jurisdiction = Str(i, "jurisdiction")!.ToLowerInvariant();
            var verifiedOn = Str(i, "last_verified_at") ?? latest.GetValueOrDefault(key) ?? anchor;
            await seed.Seeded("instrument", id, key, new
            {
                id,
                stable_key = key,
                short_name = Str(i, "short_name") ?? "",
                official_ref = Str(i, "official_ref") ?? "",
                eli_uri = Str(i, "eli_uri") ?? "",
                source_url = Str(i, "source_url") ?? "",
                binding = i.GetProperty("binding").GetBoolean(),
                in_force_from = Date(i, "in_force_from"),
                in_force_from_precision = Str(i, "in_force_from_precision") ?? "day",
                in_force_to = Date(i, "in_force_to"),
                in_force_to_precision = "day",
                implements_note = Str(i, "implements_note") ?? "",
                status = Str(i, "status")!,
                created_origin = "user",
                last_verified_at = seed.Midnight(DateOnly.Parse(verifiedOn, System.Globalization.CultureInfo.InvariantCulture)),
                verified_origin = "",
                created_at = seed.Now,
                authority_id = Str(i, "authority") is { } authority ? authorities[authority] : (Guid?)null,
                jurisdiction_id = jurisdictions[jurisdiction],
                level_id = levels[Str(i, "level")!],
                regime_id = terms[Str(i, "regime")!],
            }, new { stableKey = key });
            // The official name is written in the jurisdiction's legal language.
            await seed.Sql.Insert("instrument_title", new
            {
                id = SeedSql.Id("instrument_title", key),
                text = Str(i, "name")!,
                is_original = true,
                is_machine = false,
                instrument_id = id,
                language_id = languageKeys[jurisdictionLanguages[jurisdiction]],
            });
            instruments[key] = (id, Str(i, "official_ref") ?? "", Str(i, "source_url") ?? "");
        }

        foreach (var r in root.GetProperty("instrument_relations").EnumerateArray())
        {
            await seed.Sql.Insert("instrument_relation", new
            {
                id = SeedSql.Id("instrument_relation", $"{Str(r, "from_instrument")}>{Str(r, "to_instrument")}:{Str(r, "relation")}"),
                from_ref = Str(r, "from_ref") ?? "",
                to_ref = Str(r, "to_ref") ?? "",
                note = Str(r, "note") ?? "",
                from_instrument_id = instruments[Str(r, "from_instrument")!].Id,
                to_instrument_id = instruments[Str(r, "to_instrument")!].Id,
                relation_type_id = relationTypes[Str(r, "relation")!],
            });
        }

        var provisions = 0;
        foreach (var p in root.GetProperty("provisions").EnumerateArray()) // a parent precedes its children
        {
            var key = Str(p, "stable_key")!;
            var id = SeedSql.Id("provision", key);
            await seed.Seeded("provision", id, key, new
            {
                id,
                stable_key = key,
                ref_label = Str(p, "ref")!,
                heading = Str(p, "heading") ?? "",
                path = Str(p, "path")!,
                sort_order = p.GetProperty("ordinal").GetInt32(),
                status = "active",
                instrument_id = instruments[Str(p, "instrument")!].Id,
                parent_id = Str(p, "parent") is { } parent ? SeedSql.Id("provision", parent) : (Guid?)null,
                kind_id = provisionKinds[Str(p, "kind")!],
            }, new { stableKey = key });
            provisions++;
        }
        foreach (var v in root.GetProperty("provision_versions").EnumerateArray())
        {
            var provision = Str(v, "provision")!;
            var number = v.GetProperty("version_no").GetInt32();
            var id = SeedSql.Id("provision_version", $"{provision}:{number}");
            if (!await seed.Sql.Insert("provision_version", new
            {
                id,
                version_number = number,
                effective_from = Date(v, "effective_from"),
                effective_from_precision = "day",
                effective_to = (DateOnly?)null,
                effective_to_precision = "day",
                transitional_note = Str(v, "transitional_note") ?? "",
                created_at = seed.Now,
                provision_id = SeedSql.Id("provision", provision),
            })) continue;
            await Texts(seed, v, "text_", "provision_text", id);
        }

        var obligations = 0;
        foreach (var o in root.GetProperty("obligations").EnumerateArray())
        {
            var key = Str(o, "stable_key")!;
            var id = SeedSql.Id("obligation", key);
            var instrument = instruments[Str(o, "instrument")!];
            var refLabel = Str(o, "ref_label")!;
            if (!await seed.Seeded("obligation", id, key, new
            {
                id,
                stable_key = key,
                ref_label = refLabel,
                product_scope = Str(o, "product_scope") ?? "",
                trigger_frequency = Str(o, "trigger_frequency") ?? "",
                retention = Str(o, "retention") ?? "",
                sanction_exposure = Str(o, "sanction_exposure") ?? "",
                status = Str(o, "status")!,
                created_origin = Str(o, "created_origin")!,
                created_model = Str(o, "created_model") ?? "",
                source_url = instrument.SourceUrl,
                source_label = $"{instrument.OfficialRef}, {refLabel}",
                last_verified_at = Date(o, "last_verified_at") is { } verified ? seed.Midnight(verified) : (DateTime?)null,
                verified_origin = "",
                created_at = seed.Now,
                instrument_id = instrument.Id,
                duty_type_id = dutyTypes[Str(o, "duty_type")!],
            }, new { stableKey = key })) continue;
            obligations++;
            // The prototype writes every obligation title in English.
            await seed.Sql.Insert("obligation_title", new { id = SeedSql.Id("obligation_title", key), text = Str(o, "title")!, is_original = true, is_machine = false, language_id = "en", obligation_id = id });
            foreach (var tag in o.GetProperty("tags").EnumerateArray())
                await seed.Sql.Insert("obligation_tag", new { id = SeedSql.Id("obligation_tag", $"{key}:{tag.GetString()}"), obligation_id = id, tag_id = tags[tag.GetString()!] });
        }

        // The fixture's versions, plus the pending second version an open proposal carries (load_library).
        var versions = root.GetProperty("obligation_versions").EnumerateArray()
            .Select(v => (Spec: v, Obligation: Str(v, "obligation")!, Original: Str(v, "original_language")!)).ToList();
        var originals = versions.ToDictionary(v => v.Obligation, v => v.Original, StringComparer.Ordinal);
        foreach (var proposal in root.GetProperty("proposals").EnumerateArray().Where(p => Str(p, "kind") == "new_obligation_version"))
            versions.Add((proposal.GetProperty("payload"), Str(proposal, "target")!, originals[Str(proposal, "target")!]));
        foreach (var (spec, obligation, original) in versions)
        {
            var number = spec.GetProperty("version_no").GetInt32();
            var id = SeedSql.Id("obligation_version", $"{obligation}:{number}");
            if (!await seed.Sql.Insert("obligation_version", new
            {
                id,
                version_number = number,
                effective_from = Date(spec, "effective_from"),
                effective_from_precision = "day",
                verified_origin = "",
                created_at = seed.Now,
                obligation_id = SeedSql.Id("obligation", obligation),
            })) continue;
            await Texts(seed, spec, "summary_", "obligation_summary", id, original);
        }

        foreach (var link in root.GetProperty("obligation_provisions").EnumerateArray())
            await seed.Sql.Insert("obligation_provision", new
            {
                id = SeedSql.Id("obligation_provision", $"{Str(link, "obligation")}:{Str(link, "provision")}"),
                obligation_id = SeedSql.Id("obligation", Str(link, "obligation")!),
                provision_id = SeedSql.Id("provision", Str(link, "provision")!),
            });
        foreach (var link in root.GetProperty("obligation_terms").EnumerateArray())
            await seed.Sql.Insert("obligation_term", new
            {
                id = SeedSql.Id("obligation_term", $"{Str(link, "obligation")}:{Str(link, "term")}"),
                obligation_id = SeedSql.Id("obligation", Str(link, "obligation")!),
                term_id = terms[Str(link, "term")!],
            });
        foreach (var link in root.GetProperty("obligation_relations").EnumerateArray())
            await seed.Sql.Insert("obligation_relation", new
            {
                id = SeedSql.Id("obligation_relation", $"{Str(link, "obligation")}>{Str(link, "related_obligation")}"),
                from_obligation_id = SeedSql.Id("obligation", Str(link, "obligation")!),
                to_obligation_id = SeedSql.Id("obligation", Str(link, "related_obligation")!),
                relation_type_id = relationTypes[Str(link, "relation")!],
            });

        return new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["instruments"] = instruments.Count,
            ["provisions"] = provisions,
            ["obligations"] = root.GetProperty("obligations").GetArrayLength(),
            ["obligation_versions"] = versions.Count,
        };
    }

    /// <summary>The first standard of the library, for E2E only (INV-S11, FP-S16), as e2e_seed.py's E2E_STANDARD names it.</summary>
    internal const string StandardInstrument = "iso-iec-27001-2022";
    internal const string StandardObligation = "iso-iec-27001-2022-conformance";

    /// <summary>INV-S14: the record two agents confirmed, and the one a library editor re-verified afterwards.</summary>
    internal const string MachineConfirmedObligation = "obl-switch-documentation";
    internal const string ReverifiedObligation = "obl-isk-approved-assets";

    /// <summary>INV-S15: the organisation's own regulation and its duties, as the mock runner keys them (own_record_keys).</summary>
    internal const string OwnInstrument = "own-lagen-om-vissa-kontanttjanster";
    internal const string OwnReference = "SFS 2020:272";
    internal const string OwnSourceUrl = "https://www.riksdagen.se/sv/dokument-och-lagar/dokument/svensk-forfattningssamling/lag-2020272-om-vissa-kontanttjanster_sfs-2020-272/";

    private const string FiUrl = "https://www.fi.se/";
    private const string AgentModel = "agent pipeline 0.4";

    private sealed record Wording(string Obligation, string Sv, string En);

    private static readonly Wording[] MachineConfirmedWordings =
    [
        new(MachineConfirmedObligation,
            "När rådgivningen innebär byte av underliggande placeringar ska distributören dokumentera varför fördelarna med bytet överväger kostnaderna, och ge kunden en skriftlig förklaring av hur rådet motsvarar kundens önskemål och mål innan bytet genomförs.",
            "When advice involves switching underlying investments, the distributor documents why the benefits of the switch outweigh its costs, and gives the customer a written explanation of how the advice meets their preferences and objectives before the switch is made."),
        new(ReverifiedObligation,
            "På ett investeringssparkonto får endast godkända investeringstillgångar förvaras. Tillgångar som upphör att vara godkända ska flyttas från kontot inom den tid lagen anger, och kunden ska informeras om det.",
            "Only approved investment assets may be held on an investment savings account. Assets that stop qualifying must be moved out within the period the act allows, and the customer is told."),
    ];

    private sealed record OwnDuty(string DutyType, string RefLabel, string TitleSv, string TitleEn, string SummarySv, string SummaryEn);

    private static readonly OwnDuty[] OwnDuties =
    [
        new("reporting", "1 §", $"Rapportera till tillsynsmyndigheten enligt {OwnReference}", $"Report to the supervisor under {OwnReference}",
            $"Institutet rapporterar till tillsynsmyndigheten det som {OwnReference} kräver, i den form och vid de tidpunkter som myndigheten bestämmer.",
            $"The institution reports to the supervisor what {OwnReference} requires, in the form and by the dates the supervisor sets."),
        new("record_keeping", "2 §", $"Dokumentera det som {OwnReference} kräver", $"Keep records of what {OwnReference} requires",
            $"Institutet dokumenterar hur det uppfyller {OwnReference} och sparar dokumentationen i fem år.",
            $"The institution documents how it meets {OwnReference} and keeps the records for five years."),
    ];

    /// <summary>
    /// What the library journeys read beside the prototype's library, as e2e_seed.py seeds it:
    /// the one standard with its conformance duty and no text (INV-S11); two records whose new
    /// wording the watch sweeper proposed and the library confirmer, an agent of another
    /// definition, approved, the second re-verified by a library editor afterwards (INV-S14);
    /// and the organisation's own regulation with its two duties, proposed by its own agent and
    /// approved by its approver (INV-S15). The agents' identities are SeedWatch's, so this runs
    /// after it. Each row is written as the approval that would have applied it writes it.
    /// </summary>
    private static async Task<int> SeedLibraryJourneys(Context seed)
    {
        await seed.Sql.Execute("SELECT set_config('cw.library_door', 'seed', true)");
        var terms = await Terms(seed);
        var levels = await seed.Sql.Map("SELECT key, id FROM instrument_level");
        var jurisdictions = await seed.Sql.Map("SELECT key, id FROM jurisdiction");
        var dutyTypes = await seed.Sql.Map("SELECT key, id FROM duty_type");
        var agents = await seed.Sql.Map("SELECT key, id FROM agent");

        // --- The standard: public facts and one duty to conform in our own words, never its text (INV-08, D-35).
        var isoIec = SeedSql.Id("authority", "iso-iec");
        await seed.Sql.Insert("authority", new
        {
            id = isoIec, key = "iso-iec", short_name = "ISO/IEC",
            name = "International Organization for Standardization and International Electrotechnical Commission",
            url = "https://webstore.iec.ch/", jurisdiction_id = jurisdictions["intl"],
        });
        var standard = SeedSql.Id("instrument", StandardInstrument);
        var standardVerified = seed.Midnight(new DateOnly(2026, 9, 19));
        await seed.Seeded("instrument", standard, StandardInstrument, new
        {
            id = standard,
            stable_key = StandardInstrument,
            short_name = "ISO/IEC 27001:2022",
            official_ref = "ISO/IEC 27001:2022",
            eli_uri = "",
            source_url = "https://webstore.iec.ch/en/publication/79694",
            binding = false,
            in_force_from = new DateOnly(2022, 10, 25),
            in_force_from_precision = "day",
            in_force_to = (DateOnly?)null,
            in_force_to_precision = "day",
            implements_note = "The Nordic national standards bodies adopt this edition under references of their own. Which adoption a bank certifies against is the bank's to record.",
            status = "active",
            created_origin = "user",
            last_verified_at = standardVerified,
            verified_origin = "",
            created_at = seed.Now,
            authority_id = isoIec,
            jurisdiction_id = jurisdictions["intl"],
            level_id = levels["standard"],
            regime_id = terms["regime:ai_ict"],
        }, new { stableKey = StandardInstrument });
        await seed.Sql.Insert("instrument_title", new
        {
            id = SeedSql.Id("instrument_title", StandardInstrument), text = "ISO/IEC 27001:2022", is_original = true, is_machine = false, instrument_id = standard, language_id = "en",
        });
        var conformance = SeedSql.Id("obligation", StandardObligation);
        if (await seed.Seeded("obligation", conformance, StandardObligation, new
        {
            id = conformance,
            stable_key = StandardObligation,
            ref_label = "ISO/IEC 27001:2022",
            product_scope = "",
            trigger_frequency = "",
            retention = "",
            sanction_exposure = "",
            status = "active",
            created_origin = "user",
            created_model = "",
            source_url = "https://webstore.iec.ch/en/publication/79694",
            source_label = "ISO/IEC 27001:2022, ISO/IEC 27001:2022",
            last_verified_at = standardVerified,
            verified_origin = "",
            created_at = seed.Now,
            instrument_id = standard,
            duty_type_id = dutyTypes["governance"],
        }, new { stableKey = StandardObligation }))
        {
            await seed.Sql.Insert("obligation_title", new { id = SeedSql.Id("obligation_title", StandardObligation), text = "ISO/IEC 27001:2022 conformance", is_original = true, is_machine = false, language_id = "en", obligation_id = conformance });
            await seed.Sql.Insert("obligation_term", new { id = SeedSql.Id("obligation_term", $"{StandardObligation}:standard:iso_iec_27001"), obligation_id = conformance, term_id = terms["standard:iso_iec_27001"] });
            var version = SeedSql.Id("obligation_version", $"{StandardObligation}:1");
            await seed.Sql.Insert("obligation_version", new
            {
                id = version, version_number = 1, effective_from = (DateOnly?)null, effective_from_precision = "day", verified_origin = "", created_at = seed.Now, obligation_id = conformance,
            });
            await Summaries(seed, version, "en", isMachine: true,
                ("en", "A bank that has chosen to follow this edition meets every requirement it sets and can show that it does. The text of the standard is licensed: it is read at the publisher's catalogue, not here."),
                ("sv", "En bank som har valt att följa den här utgåvan uppfyller varje krav den ställer och kan visa att den gör det. Standardens text är licensierad: den läses i utgivarens katalog, inte här."));
        }

        // --- Two records the agents confirmed three days ago; a library editor re-verified the second a day later.
        var (sweeperAgent, confirmerAgent) = (agents["watch-sweeper"], agents["library-confirmer"]);
        var approvedAt = seed.At(-3);
        foreach (var wording in MachineConfirmedWordings)
        {
            var obligation = SeedSql.Id("obligation", wording.Obligation);
            var proposal = SeedSql.Id("proposal", $"machine-confirmed:{wording.Obligation}");
            if (!await seed.Seeded("proposal", proposal, "Refresh the wording against the source", new
            {
                id = proposal,
                kind = "new_obligation_version",
                target_type = "obligation",
                target_id = obligation,
                title = "Refresh the wording against the source",
                payload = new Jsonb(JsonSerializer.Serialize(new
                {
                    summaries = new SortedDictionary<string, string> { ["en"] = wording.En, ["sv"] = wording.Sv },
                    originalLanguage = "sv",
                    isMachine = true,
                    effectiveFromPrecision = "day",
                })),
                field_sources = new Jsonb(JsonSerializer.Serialize(new SortedDictionary<string, string> { ["summaries.en"] = FiUrl, ["summaries.sv"] = FiUrl })),
                source_label = "Finansinspektionen, consolidated regulation",
                source_url = FiUrl,
                risk_flags = Array.Empty<string>(),
                origin = "agent",
                model = AgentModel,
                status = "approved",
                reviewed_at = approvedAt,
                rejection_code = "",
                review_note = "",
                applied_at = approvedAt,
                is_batch = false,
                row_count = 0,
                created_at = seed.At(-4),
                proposed_by_agent_id = sweeperAgent,
                proposed_by_api_key_id = SeedSql.Id("machine_principal", "watch-sweeper"),
                reviewed_by_agent_id = confirmerAgent,
                reviewed_by_api_key_id = SeedSql.Id("machine_principal", "library-confirmer"),
            }, new { kind = "new_obligation_version", status = "approved", obligation = wording.Obligation })) continue;
            var version = SeedSql.Id("obligation_version", $"{wording.Obligation}:2");
            await seed.Sql.Insert("obligation_version", new
            {
                id = version,
                version_number = 2,
                effective_from = (DateOnly?)null, // in force whatever day a screen reads
                effective_from_precision = "day",
                approved_at = approvedAt,
                verified_origin = "agent",
                created_at = approvedAt,
                obligation_id = obligation,
                applied_by_proposal_id = proposal,
                verified_by_agent_id = confirmerAgent,
            });
            await Summaries(seed, version, "sv", isMachine: true, ("sv", wording.Sv), ("en", wording.En));
            if (wording.Obligation != ReverifiedObligation) continue;
            // The re-verification stamp, the one write outside a proposal (INV-06): only the date and the verifier move.
            await seed.Seeded("verification", SeedSql.Id("verification", wording.Obligation), wording.Obligation, new
            {
                id = SeedSql.Id("verification", wording.Obligation),
                subject_type = "obligation",
                subject_id = obligation,
                verified_at = seed.At(-2),
                outcome = "no_change",
                note = "Read against the consolidated regulation after the agents confirmed the new wording.",
                verified_by_id = seed.Person("editor"),
            }, new { outcome = "no_change" });
            await seed.Sql.Execute("UPDATE obligation SET last_verified_at = @p1, verified_by_id = @p2 WHERE id = @p3", seed.At(-2), seed.Person("editor"), obligation);
        }

        // --- The organisation's own regulation and its duties: private rows, approved inside the organisation (INV-07, OWN-04).
        var own = SeedSql.Id("instrument", OwnInstrument);
        var researcher = agents["scope-researcher"];
        var approver = seed.Person("approver");
        var ownApprovedAt = seed.At(-9);
        var ownProposal = SeedSql.Id("proposal", $"own:{OwnInstrument}");
        if (await seed.Seeded("proposal", ownProposal, $"New instrument: {OwnReference}", new
        {
            id = ownProposal,
            kind = "new_instrument",
            target_type = "",
            title = $"New instrument: {OwnReference}",
            payload = new Jsonb(JsonSerializer.Serialize(new
            {
                key = OwnInstrument,
                titles = new SortedDictionary<string, string> { ["en"] = "Lagen om vissa kontanttjänster", ["sv"] = "Lagen om vissa kontanttjänster" },
                originalLanguage = "sv",
                isMachine = true,
                shortName = OwnReference,
                officialRef = OwnReference,
                level = "act",
                jurisdiction = "se",
                regime = "regime:banking",
            })),
            field_sources = new Jsonb("{}"),
            source_label = $"New instrument: {OwnReference}",
            source_url = OwnSourceUrl,
            risk_flags = Array.Empty<string>(),
            origin = "agent",
            model = "mock",
            status = "approved",
            reviewed_at = ownApprovedAt,
            rejection_code = "",
            review_note = "",
            applied_at = ownApprovedAt,
            is_batch = false,
            row_count = 0,
            created_at = seed.At(-10),
            proposed_by_agent_id = researcher,
            reviewed_by_id = approver,
            @private = true,
        }, new { kind = "new_instrument", status = "approved", key = OwnInstrument }))
        {
            await seed.Seeded("instrument", own, OwnInstrument, new
            {
                id = own,
                stable_key = OwnInstrument,
                short_name = OwnReference,
                official_ref = OwnReference,
                eli_uri = "",
                source_url = OwnSourceUrl,
                binding = true,
                in_force_from = (DateOnly?)null,
                in_force_from_precision = "day",
                in_force_to = (DateOnly?)null,
                in_force_to_precision = "day",
                implements_note = "",
                status = "active",
                created_origin = "agent",
                verified_origin = "user",
                created_at = ownApprovedAt,
                jurisdiction_id = jurisdictions["se"],
                level_id = levels["act"],
                regime_id = terms["regime:banking"],
                @private = true,
            }, new { stableKey = OwnInstrument });
            foreach (var language in new[] { "sv", "en" })
                await seed.Sql.Insert("instrument_title", new
                {
                    id = SeedSql.Id("instrument_title", $"{OwnInstrument}:{language}"), text = "Lagen om vissa kontanttjänster", is_original = language == "sv", is_machine = language != "sv",
                    instrument_id = own, language_id = language,
                });
        }
        foreach (var (duty, n) in OwnDuties.Select((duty, i) => (duty, i + 1)))
        {
            var key = $"{OwnInstrument}-{n}";
            var id = SeedSql.Id("obligation", key);
            var proposal = SeedSql.Id("proposal", $"own:{key}");
            if (!await seed.Seeded("proposal", proposal, $"New obligation: {duty.TitleEn}", new
            {
                id = proposal,
                kind = "new_obligation",
                target_type = "",
                title = $"New obligation: {duty.TitleEn}",
                payload = new Jsonb(JsonSerializer.Serialize(new
                {
                    key,
                    instrument = OwnInstrument,
                    titles = new SortedDictionary<string, string> { ["en"] = duty.TitleEn, ["sv"] = duty.TitleSv },
                    summaries = new SortedDictionary<string, string> { ["en"] = duty.SummaryEn, ["sv"] = duty.SummarySv },
                    originalLanguage = "sv",
                    isMachine = true,
                    refLabel = duty.RefLabel,
                    dutyType = duty.DutyType,
                    effectiveFromPrecision = "day",
                })),
                field_sources = new Jsonb("{}"),
                source_label = $"New obligation: {duty.TitleEn}",
                source_url = OwnSourceUrl,
                risk_flags = Array.Empty<string>(),
                origin = "agent",
                model = "mock",
                status = "approved",
                reviewed_at = ownApprovedAt,
                rejection_code = "",
                review_note = "",
                applied_at = ownApprovedAt,
                is_batch = false,
                row_count = 0,
                created_at = seed.At(-10),
                proposed_by_agent_id = researcher,
                reviewed_by_id = approver,
                @private = true,
            }, new { kind = "new_obligation", status = "approved", key })) continue;
            await seed.Seeded("obligation", id, key, new
            {
                id,
                stable_key = key,
                ref_label = duty.RefLabel,
                product_scope = "",
                trigger_frequency = "",
                retention = "",
                sanction_exposure = "",
                status = "active",
                created_origin = "agent",
                created_model = "mock",
                source_url = OwnSourceUrl,
                source_label = $"New obligation: {duty.TitleEn}",
                verified_origin = "user",
                created_at = ownApprovedAt,
                instrument_id = own,
                duty_type_id = dutyTypes[duty.DutyType],
                @private = true,
            }, new { stableKey = key });
            await seed.Sql.Insert("obligation_title", new { id = SeedSql.Id("obligation_title", $"{key}:sv"), text = duty.TitleSv, is_original = true, is_machine = false, language_id = "sv", obligation_id = id });
            await seed.Sql.Insert("obligation_title", new { id = SeedSql.Id("obligation_title", $"{key}:en"), text = duty.TitleEn, is_original = false, is_machine = true, language_id = "en", obligation_id = id });
            var version = SeedSql.Id("obligation_version", $"{key}:1");
            await seed.Sql.Insert("obligation_version", new
            {
                id = version,
                version_number = 1,
                effective_from = (DateOnly?)null,
                effective_from_precision = "day",
                approved_at = ownApprovedAt,
                verified_origin = "user",
                created_at = ownApprovedAt,
                obligation_id = id,
                applied_by_proposal_id = proposal,
                approved_by_id = approver,
            });
            await Summaries(seed, version, "sv", isMachine: true, ("sv", duty.SummarySv), ("en", duty.SummaryEn));
        }
        await seed.Sql.Execute("SELECT set_config('cw.library_door', '', true)");
        return 1 + MachineConfirmedWordings.Length + 1 + OwnDuties.Length;
    }

    /// <summary>A version's summary in each language given: the original unlabelled, the others machine translations.</summary>
    private static async Task Summaries(Context seed, Guid versionId, string original, bool isMachine, params (string Language, string Text)[] texts)
    {
        foreach (var (language, text) in texts)
            await seed.Sql.Insert("obligation_summary", new
            {
                id = SeedSql.Id("obligation_summary", $"{versionId}:{language}"), text, is_original = language == original,
                is_machine = language != original && isMachine, language_id = language, version_id = versionId,
            });
    }

    /// <summary>
    /// A version's texts in each language the fixture has (`summary_sv`, `text_en`, ...): the
    /// original language's is the original, every other one a machine translation.
    /// </summary>
    private static async Task Texts(Context seed, JsonElement spec, string prefix, string table, Guid versionId, string? original = null)
    {
        original ??= Str(spec, "original_language")!;
        foreach (var field in spec.EnumerateObject().Where(f => f.Name.StartsWith(prefix, StringComparison.Ordinal)))
        {
            var language = field.Name[prefix.Length..];
            await seed.Sql.Insert(table, new
            {
                id = SeedSql.Id(table, $"{versionId}:{language}"),
                text = field.Value.GetString()!,
                is_original = language == original,
                is_machine = language != original,
                language_id = language,
                version_id = versionId,
            });
        }
    }

    private static string? Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static DateOnly? Date(JsonElement element, string name) =>
        Str(element, name) is { } text ? DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture) : null;
}
