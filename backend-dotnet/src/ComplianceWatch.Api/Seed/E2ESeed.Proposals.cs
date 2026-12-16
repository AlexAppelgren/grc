using System.Text.Json;

namespace ComplianceWatch.Seed;

public static partial class E2ESeed
{
    private const string RiksdagenUrl = "https://www.riksdagen.se/";
    private const string EurLexUrl = "https://eur-lex.europa.eu/";

    private sealed record WaitingVersion(
        string Obligation, string Title, string Sv, string En, DateOnly EffectiveFrom, string SourceLabel, string SourceUrl, string[]? Terms = null);

    /// <summary>One new version waiting per journey that decides one, each on an obligation no other journey versions.</summary>
    private static readonly WaitingVersion[] WaitingVersions =
    [
        // PRO-S3.
        new("obl-appropriateness", "Add version 2 of the appropriateness assessment obligation, in force 15 October 2026",
            "Innan en tjänst utan rådgivning tillhandahålls i ett komplicerat finansiellt instrument ska institutet begära uppgifter om kundens kunskap och erfarenhet och bedöma om tjänsten eller produkten passar kunden. Om den inte passar, eller om uppgifter saknas, ska kunden varnas. Institutet ska dokumentera bedömningen och varningen samt se över sina kriterier för lämplighetsprövning minst en gång om året.",
            "Before providing a non-advised service in a complex financial instrument, the institution asks about the client's knowledge and experience and assesses whether the service or product is appropriate. If it is not appropriate, or information is missing, the client is warned. The institution keeps a record of the assessment and the warning given, and reviews its appropriateness criteria at least once a year.",
            new DateOnly(2026, 10, 15), "Finansinspektionen, board decision 15 September 2026", FiUrl),
        // PRO-S4: a scope the reviewer is meant to disagree with; the correction removes client_category:professional.
        new("obl-costs-charges", "Add version 2 of the costs and charges obligation, extending it to professional clients",
            "Kunder ska i god tid få sammanställd information om alla kostnader och avgifter för tjänsten och instrumentet, och därefter minst årligen, med kostnadernas effekt på avkastningen. Sammanställningen lämnas på ett varaktigt medium.",
            "Clients receive aggregated information on all costs and charges of the service and the instrument in good time before the service, and at least annually afterwards, with the effect of costs on return. The statement is provided in a durable medium.",
            new DateOnly(2026, 11, 1), "Riksdagen, consolidated text", RiksdagenUrl,
            ["service_type:advice", "service_type:execution_only", "client_category:retail", "client_category:professional"]),
        // PRO-S7: the change the organisation then reads under "Library updates".
        new("obl-gdpr-article-22", "Add version 2 of the automated decisions obligation, with a review by a person within one month",
            "Den registrerade får begära att en person granskar ett beslut som enbart grundas på automatiserad behandling och som i betydande grad påverkar den registrerade. Banken förklarar logiken bakom beslutet, låter den registrerade framföra sin synpunkt och låter en person granska beslutet inom en månad från begäran.",
            "A data subject may ask that a person review a decision based solely on automated processing that significantly affects them. The bank explains the logic behind the decision, lets the data subject state their view and has a person review the decision within one month of the request.",
            new DateOnly(2027, 1, 1), "EUR-Lex, Regulation (EU) 2016/679, Article 22, consolidated text", EurLexUrl),
    ];

    /// <summary>PRO-S8: the re-tag the second library editor asked for, and the twelve obligations it names.
    /// None carries the term, has a scope proposal of its own waiting, or is the advice-only one J-6 hides.</summary>
    internal const string RetagTitle = "Add the reporting stage to twelve obligations whose duty ends in a report";
    private const string RetagTerm = "lifecycle_stage:reporting";
    private const string RetagSource = "https://www.fi.se/en/our-registers/reporting/";

    private static readonly string[] RetagObligations =
    [
        "obl-dk-csd-registration", "obl-dora-ict-register", "obl-esma-warnings", "obl-gdpr-article-22", "obl-idd-demands-needs", "obl-isk-approved-assets",
        "obl-no-suitability", "obl-pension-transfer-right", "obl-priips-kid", "obl-product-governance", "obl-suitability", "obl-switch-documentation",
    ];

    private sealed record BaselineInstrument(string Key, string Title, string FullTitle, string ShortName, string OfficialRef, string Eli, string Source, string SourceLabel, DateOnly InForceFrom);

    /// <summary>PRO-S17: two instruments of the market abuse tranche, as the baseline's agent files them
    /// (backend/apps/library/fixtures/e2e_baseline/e2e-baseline.json). Their duties are what the next filing adds.</summary>
    private static readonly BaselineInstrument[] BaselineInstruments =
    [
        new("celex-32016r0523", "Add MAR managers' transactions ITS, Commission Implementing Regulation (EU) 2016/523",
            "Commission Implementing Regulation (EU) 2016/523 of 10 March 2016 laying down implementing technical standards with regard to the format and template for notification and public disclosure of managers' transactions in accordance with Regulation (EU) No 596/2014 of the European Parliament and of the Council",
            "MAR managers' transactions ITS", "Commission Implementing Regulation (EU) 2016/523", "https://data.europa.eu/eli/reg_impl/2016/523/oj",
            "https://eur-lex.europa.eu/eli/reg_impl/2016/523/oj", "EUR-Lex, Commission Implementing Regulation (EU) 2016/523 as published in the Official Journal", new DateOnly(2016, 4, 6)),
        new("celex-32012r0827", "Add SSR ITS 827/2012, Commission Implementing Regulation (EU) No 827/2012",
            "Commission Implementing Regulation (EU) No 827/2012 of 29 June 2012 laying down implementing technical standards with regard to the means for public disclosure of net position in shares, the format of the information to be provided to the European Securities and Markets Authority in relation to net short positions, the types of agreements, arrangements and measures to adequately ensure that shares or sovereign debt instruments are available for settlement and the dates and period for the determination of the principal venue for a share according to Regulation (EU) No 236/2012 of the European Parliament and of the Council on short selling and certain aspects of credit default swaps",
            "SSR ITS 827/2012", "Commission Implementing Regulation (EU) No 827/2012", "https://data.europa.eu/eli/reg_impl/2012/827/oj",
            "https://eur-lex.europa.eu/eli/reg_impl/2012/827/oj", "EUR-Lex, Commission Implementing Regulation (EU) No 827/2012 as published in the Official Journal", new DateOnly(2012, 9, 19)),
    ];

    /// <summary>PRO-S15: the parts of the organisation's own regulation its agent reported and nobody decided yet.
    /// The journey approves the first and rejects the second.</summary>
    internal static readonly int[] OwnWaitingParts = [2, 3];

    /// <summary>
    /// What waits for a decision when the journeys start (PRO-S3, S4, S7, S8, S15, S17), written as
    /// the door that files each writes it: three new versions the watch sweeper proposed, the
    /// re-tag of twelve obligations the second library editor asked for with a row per obligation,
    /// two new instruments of the library baseline's agent, and two instruments of the
    /// organisation's own that its scope researcher reported. The seed approves none of them.
    /// Runs after SeedWatch, which seeds the agents' identities, and after the library.
    /// </summary>
    private static async Task<int> SeedProposals(Context seed)
    {
        var agents = await seed.Sql.Map("SELECT key, id FROM agent");
        var filedAt = seed.At(-1);
        var sweeper = SeedSql.Id("machine_principal", "watch-sweeper");
        var count = 0;

        foreach (var waiting in WaitingVersions)
        {
            var id = SeedSql.Id("proposal", $"waiting:{waiting.Obligation}");
            var sources = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["summaries.en"] = waiting.SourceUrl, ["summaries.sv"] = waiting.SourceUrl, ["effectiveFrom"] = waiting.SourceUrl,
            };
            var payload = new SortedDictionary<string, object>(StringComparer.Ordinal)
            {
                ["summaries"] = new SortedDictionary<string, string> { ["en"] = waiting.En, ["sv"] = waiting.Sv },
                ["originalLanguage"] = "sv",
                ["isMachine"] = true,
                ["effectiveFrom"] = waiting.EffectiveFrom.ToString("yyyy-MM-dd"),
                ["effectiveFromPrecision"] = "day",
            };
            if (waiting.Terms is not null)
            {
                payload["terms"] = waiting.Terms;
                sources["terms"] = waiting.SourceUrl;
            }
            if (await seed.Seeded("proposal", id, waiting.Title, new
            {
                id,
                kind = "new_obligation_version",
                target_type = "obligation",
                target_id = SeedSql.Id("obligation", waiting.Obligation),
                title = waiting.Title,
                payload = new Jsonb(JsonSerializer.Serialize(payload)),
                field_sources = new Jsonb(JsonSerializer.Serialize(sources)),
                source_label = waiting.SourceLabel,
                source_url = waiting.SourceUrl,
                risk_flags = Array.Empty<string>(),
                effective_from = waiting.EffectiveFrom,
                origin = "agent",
                model = AgentModel,
                status = "open",
                rejection_code = "",
                review_note = "",
                is_batch = false,
                row_count = 0,
                created_at = filedAt,
                proposed_by_agent_id = agents["watch-sweeper"],
                proposed_by_api_key_id = sweeper,
            }, new { kind = "new_obligation_version", status = "open", obligation = waiting.Obligation })) count++;
        }

        // --- The re-tag: one proposal, and a row per obligation with its scope before and after (PRO-04).
        var retag = SeedSql.Id("proposal", "retag:reporting");
        var changes = RetagObligations.Select(key => new { obligationId = SeedSql.Id("obligation", key), source = RetagSource, add = new[] { RetagTerm }, remove = Array.Empty<string>() }).ToList();
        if (await seed.Seeded("proposal", retag, RetagTitle, new
        {
            id = retag,
            kind = "obligation_scope",
            target_type = "",
            title = RetagTitle,
            payload = new Jsonb(JsonSerializer.Serialize(new { changes })),
            field_sources = new Jsonb("{}"),
            source_label = "",
            source_url = RetagSource,
            risk_flags = Array.Empty<string>(),
            origin = "user",
            model = "",
            status = "open",
            rejection_code = "",
            review_note = "",
            is_batch = true,
            row_count = RetagObligations.Length,
            created_at = filedAt,
            proposed_by_user_id = seed.Person("editor2"),
        }, new { kind = "obligation_scope", status = "open", isBatch = true, rowCount = RetagObligations.Length }))
        {
            count++;
            foreach (var key in RetagObligations)
            {
                var obligation = SeedSql.Id("obligation", key);
                var before = await seed.Sql.Scalar<string[]>("""
                    SELECT coalesce(array_agg(d.key || ':' || t.key ORDER BY (d.key || ':' || t.key) COLLATE "C"), '{}')::text[]
                    FROM obligation_term l JOIN taxonomy_term t ON t.id = l.term_id JOIN term_dimension d ON d.id = t.dimension_id
                    WHERE l.obligation_id = @p1
                    """, obligation);
                if (before.Contains(RetagTerm)) throw new InvalidOperationException($"seed-e2e: {key} already carries {RetagTerm}, so the re-tag would change nothing.");
                await seed.Sql.Insert("proposal_batch_row", new
                {
                    id = SeedSql.Id("proposal_batch_row", $"retag:reporting:{key}"),
                    subject_type = "obligation",
                    subject_id = obligation,
                    before = new Jsonb(JsonSerializer.Serialize(new { terms = before })),
                    after = new Jsonb(JsonSerializer.Serialize(new { terms = before.Append(RetagTerm).Order(StringComparer.Ordinal) })),
                    decision = "pending",
                    created_at = filedAt,
                    proposal_id = retag,
                });
            }
        }

        // --- The library baseline's two instruments, a source on every fact (PRO-01, ADR 0065).
        foreach (var instrument in BaselineInstruments)
        {
            var id = SeedSql.Id("proposal", $"baseline:{instrument.Key}");
            string[] sourced = ["titles.en", "shortName", "officialRef", "eliUri", "level", "jurisdiction", "authority", "regime", "inForceFrom"];
            if (await seed.Seeded("proposal", id, instrument.Title, new
            {
                id,
                kind = "new_instrument",
                target_type = "",
                title = instrument.Title,
                payload = new Jsonb(JsonSerializer.Serialize(new
                {
                    key = instrument.Key,
                    titles = new SortedDictionary<string, string> { ["en"] = instrument.FullTitle },
                    originalLanguage = "en",
                    isMachine = false,
                    shortName = instrument.ShortName,
                    officialRef = instrument.OfficialRef,
                    eliUri = instrument.Eli,
                    level = "eu_regulation",
                    jurisdiction = "eu",
                    authority = "european-commission",
                    regime = "regime:securities",
                    inForceFrom = instrument.InForceFrom.ToString("yyyy-MM-dd"),
                    inForceFromPrecision = "day",
                })),
                field_sources = new Jsonb(JsonSerializer.Serialize(sourced.ToDictionary(field => field, _ => instrument.Source))),
                source_label = instrument.SourceLabel,
                source_url = instrument.Source,
                risk_flags = Array.Empty<string>(),
                origin = "agent",
                model = "",
                status = "open",
                rejection_code = "",
                review_note = "",
                is_batch = false,
                row_count = 0,
                created_at = filedAt,
                proposed_by_agent_id = agents["library-baseline"],
            }, new { kind = "new_instrument", status = "open", key = instrument.Key })) count++;
        }

        // --- What the organisation's own agent reported for its regulation and nobody decided yet (OWN-03):
        // private rows, as the runner's report files them, the title the instrument's short name.
        foreach (var part in OwnWaitingParts)
        {
            var key = $"{OwnInstrument}-part-{part}";
            var reference = $"{OwnReference}, part {part}";
            var id = SeedSql.Id("proposal", $"own-waiting:{key}");
            string[] sourced = ["titles.en", "titles.sv", "shortName", "officialRef", "level", "jurisdiction", "regime"];
            if (await seed.Seeded("proposal", id, reference, new
            {
                id,
                kind = "new_instrument",
                target_type = "",
                title = reference,
                payload = new Jsonb(JsonSerializer.Serialize(new
                {
                    key,
                    titles = new SortedDictionary<string, string> { ["en"] = "Lagen om vissa kontanttjänster", ["sv"] = "Lagen om vissa kontanttjänster" },
                    originalLanguage = "sv",
                    isMachine = true,
                    shortName = reference,
                    officialRef = reference,
                    level = "act",
                    jurisdiction = "se",
                    regime = "regime:banking",
                })),
                field_sources = new Jsonb(JsonSerializer.Serialize(sourced.ToDictionary(field => field, _ => OwnSourceUrl))),
                source_label = reference,
                source_url = OwnSourceUrl,
                risk_flags = Array.Empty<string>(),
                origin = "agent",
                model = "mock",
                status = "open",
                rejection_code = "",
                review_note = "",
                is_batch = false,
                row_count = 0,
                created_at = filedAt.AddMinutes(part),
                proposed_by_agent_id = agents["scope-researcher"],
                @private = true,
            }, new { kind = "new_instrument", status = "open", key, @private = true })) count++;
        }
        return count;
    }
}
