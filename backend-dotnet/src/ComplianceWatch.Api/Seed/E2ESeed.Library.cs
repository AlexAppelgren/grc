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
