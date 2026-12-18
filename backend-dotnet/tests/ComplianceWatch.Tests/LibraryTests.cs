using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Library;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ComplianceWatch.Tests;

/// <summary>
/// INV-S1 to INV-S23 of backend/apps/library/app.md, reduced to one organisation: a bank's own
/// record is a row with private = true. Library rows are arranged through the seed door, the
/// way the reference data is loaded, since the proposals module owns the approved-proposal door.
/// Every record carries a key of its own, so the tests share the database and run in parallel.
/// </summary>
public sealed class LibraryTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Arranging library rows ---

    private static string Key(string prefix) => $"{prefix}-{Guid.NewGuid():N}";

    private Task Seed(string sql, params object?[] args) => app.Db(async db =>
    {
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('cw.library_door', 'seed', true)", Ct);
        await db.Database.ExecuteSqlRawAsync(sql, args.Select(a => a ?? new NpgsqlParameter { Value = DBNull.Value }), Ct);
        await tx.CommitAsync(Ct);
        return true;
    });

    private async Task<Guid> Instrument(string key, string level = "act", string jurisdiction = "se", bool isPrivate = false, string? shortName = null,
        string officialRef = "", string implementsNote = "", DateOnly? inForce = null, string precision = "day", string? authority = "fi", string? title = null)
    {
        var id = Guid.CreateVersion7();
        await Seed("""
            INSERT INTO instrument (id, stable_key, short_name, official_ref, eli_uri, source_url, binding, in_force_from, in_force_from_precision, in_force_to_precision,
                implements_note, status, created_origin, verified_origin, created_at, authority_id, jurisdiction_id, level_id, regime_id, private)
            VALUES ({0}, {1}, {2}, {3}, 'http://data.europa.eu/eli/test', 'https://example.test/source', true, {4}, {5}, '', {6}, 'active', 'seed', '', now(),
                (SELECT id FROM authority WHERE key = {7}), (SELECT id FROM jurisdiction WHERE key = {8}), (SELECT id FROM instrument_level WHERE key = {9}),
                (SELECT t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id WHERE d.key = 'regime' AND t.key = 'banking'), {10})
            """, id, key, shortName ?? key, officialRef, inForce, precision, implementsNote, authority, jurisdiction, level, isPrivate);
        if (title is not null)
            await Seed("INSERT INTO instrument_title (id, text, is_original, is_machine, instrument_id, language_id) VALUES ({0}, {1}, true, false, {2}, 'en')", Guid.CreateVersion7(), title, id);
        return id;
    }

    private async Task<Guid> Obligation(Guid instrument, string key, bool isPrivate = false, string? title = null, params string[] terms)
    {
        var id = Guid.CreateVersion7();
        await Seed("""
            INSERT INTO obligation (id, stable_key, ref_label, product_scope, trigger_frequency, retention, sanction_exposure, status, created_origin, created_model,
                source_url, source_label, verified_origin, created_at, instrument_id, duty_type_id, private)
            VALUES ({0}, {1}, '4 kap. 2 §', 'All products', 'On onboarding', 'Five years', 'Administrative fine', 'active', 'seed', '',
                'https://example.test/obligation', 'The act', '', now(), {2}, (SELECT id FROM duty_type WHERE key = 'conduct'), {3});
            INSERT INTO obligation_title (id, text, is_original, is_machine, language_id, obligation_id) VALUES ({4}, {5}, true, false, 'en', {0});
            """, id, key, instrument, isPrivate, Guid.CreateVersion7(), title ?? "Know your customer");
        foreach (var term in terms)
            await Seed("""
                INSERT INTO obligation_term (id, obligation_id, term_id)
                SELECT {0}, {1}, t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id WHERE d.key || ':' || t.key = {2}
                """, Guid.CreateVersion7(), id, term);
        return id;
    }

    /// <summary>A summary version of an obligation with its texts as (language, text, original, machine).</summary>
    private async Task<Guid> Version(Guid obligation, int number, DateOnly? from, params (string Language, string Text, bool Original, bool Machine)[] texts)
    {
        var id = Guid.CreateVersion7();
        await Seed("""
            INSERT INTO obligation_version (id, version_number, effective_from, effective_from_precision, verified_origin, created_at, obligation_id)
            VALUES ({0}, {1}, {2}, 'day', '', now(), {3})
            """, id, number, from, obligation);
        foreach (var t in texts)
            await Seed("INSERT INTO obligation_summary (id, text, is_original, is_machine, language_id, version_id) VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
                Guid.CreateVersion7(), t.Text, t.Original, t.Machine, t.Language, id);
        return id;
    }

    private async Task<Guid> Provision(Guid instrument, string key, string kind, Guid? parent, int sortOrder, string refLabel)
    {
        var id = Guid.CreateVersion7();
        await Seed("""
            INSERT INTO provision (id, stable_key, ref_label, heading, path, sort_order, status, instrument_id, parent_id, kind_id)
            VALUES ({0}, {1}, {2}, 'Heading', {2}, {3}, 'active', {4}, {5}, (SELECT id FROM provision_kind WHERE key = {6}))
            """, id, key, refLabel, sortOrder, instrument, parent, kind);
        return id;
    }

    private async Task ProvisionVersion(Guid provision, int number, DateOnly? from, string note, params (string Language, string Text, bool Original, bool Machine)[] texts)
    {
        var id = Guid.CreateVersion7();
        await Seed("""
            INSERT INTO provision_version (id, version_number, effective_from, effective_from_precision, effective_to_precision, transitional_note, created_at, provision_id)
            VALUES ({0}, {1}, {2}, 'day', '', {3}, now(), {4})
            """, id, number, from, note, provision);
        foreach (var t in texts)
            await Seed("INSERT INTO provision_text (id, text, is_original, is_machine, language_id, version_id) VALUES ({0}, {1}, {2}, {3}, {4}, {5})",
                Guid.CreateVersion7(), t.Text, t.Original, t.Machine, t.Language, id);
    }

    private Task Cite(Guid obligation, Guid provision) =>
        Seed("INSERT INTO obligation_provision (id, obligation_id, provision_id) VALUES ({0}, {1}, {2})", Guid.CreateVersion7(), obligation, provision);

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonElement.Parse(body);
    }

    private static async Task<JsonElement> Get(Person p, string url) => await Json(await p.Client.GetAsync(url, Ct), HttpStatusCode.OK);

    private static async Task<string?> Code(HttpResponseMessage response, HttpStatusCode expected) =>
        (await Json(response, expected)).GetProperty("code").GetString();

    private static string[] Keys(JsonElement page) => page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("stableKey").GetString()!).ToArray();

    // --- Scenarios ---

    [Fact]
    public async Task INV_S1_an_instrument_carries_its_identity_dates_and_lineage()
    {
        var reader = await app.Person("reader");
        var key = Key("fffs");
        var amended = await Instrument(key, level: "authority_regulation", officialRef: "FFFS 2017:2", shortName: "FFFS 2017:2", inForce: new DateOnly(2018, 1, 1), title: $"Rules on governance {key}");
        var amending = await Instrument(Key("fffs-amend"), level: "authority_regulation", officialRef: "FFFS 2024:1", shortName: "FFFS 2024:1");
        await Seed("""
            INSERT INTO instrument_relation (id, from_ref, to_ref, note, from_instrument_id, to_instrument_id, relation_type_id)
            VALUES ({0}, '1 kap.', '2 kap.', 'Amends chapter 2', {1}, {2}, (SELECT id FROM relation_type WHERE key = 'amends'))
            """, Guid.CreateVersion7(), amending, amended);
        await Obligation(amended, Key("ob"));

        var card = await Get(reader, $"/api/v1/instruments/{amended}");
        Assert.Equal(key, card.GetProperty("stableKey").GetString());
        Assert.Equal("FFFS 2017:2", card.GetProperty("shortName").GetString());
        Assert.Equal("authority_regulation", card.GetProperty("level").GetProperty("key").GetString());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("level").GetProperty("kind").ValueKind);
        Assert.Equal("se", card.GetProperty("jurisdiction").GetProperty("key").GetString());
        Assert.Equal("fi", card.GetProperty("authority").GetProperty("key").GetString());
        Assert.Equal("banking", card.GetProperty("regime").GetProperty("key").GetString());
        Assert.Equal("2018-01-01", card.GetProperty("inForceFrom").GetProperty("date").GetString());
        Assert.Equal($"Rules on governance {key}", card.GetProperty("name").GetProperty("text").GetString());
        Assert.False(card.GetProperty("privateToUs").GetBoolean());
        var lineage = Assert.Single(card.GetProperty("lineage").EnumerateArray());
        Assert.Equal("incoming", lineage.GetProperty("direction").GetString());
        Assert.Equal("amends", lineage.GetProperty("relation").GetProperty("key").GetString());
        Assert.Equal(amending, lineage.GetProperty("instrument").GetProperty("id").GetGuid());
        Assert.Equal(1, card.GetProperty("obligationCounts").GetProperty("inLibrary").GetInt32());

        var other = Assert.Single((await Get(reader, $"/api/v1/instruments/{amending}")).GetProperty("lineage").EnumerateArray());
        Assert.Equal("outgoing", other.GetProperty("direction").GetString());
        Assert.Equal(amended, other.GetProperty("instrument").GetProperty("id").GetGuid());

        var list = await Get(reader, $"/api/v1/instruments?q={key}");
        var row = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.Equal(1, row.GetProperty("obligationCount").GetInt32());
        Assert.True(row.GetProperty("inFootprint").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.GetAsync($"/api/v1/instruments/{Guid.NewGuid()}", Ct)).StatusCode);
    }

    [Fact]
    public async Task INV_S16_INV_S19_a_directive_names_the_laws_that_implement_it_with_their_duty_counts()
    {
        var reader = await app.Person("reader");
        var number = $"{Random.Shared.Next(1000, 9999)}/{Random.Shared.Next(10, 99)}";
        var directive = await Instrument(Key("dir"), level: "eu_directive", jurisdiction: "eu", officialRef: $"Directive {number}/EU", shortName: "Test directive", authority: null);
        var swedish = await Instrument(Key("sfs"), officialRef: "SFS 2004:297", shortName: "Swedish act", implementsNote: $"Implements Directive {number}/EU.");
        var danish = await Instrument(Key("lbk"), jurisdiction: "dk", officialRef: "LBK 406", shortName: "Danish act", implementsNote: $"Directive {number}/EU");
        await Instrument(Key("near"), officialRef: "SFS 2004:298", shortName: "Near miss", implementsNote: $"Directive {number}0/EU");
        var swedishKey = await app.Db(db => db.Instruments.Where(i => i.Id == swedish).Select(i => i.StableKey).SingleAsync(Ct));
        await Obligation(swedish, Key("ob-in"));
        await Obligation(swedish, Key("ob-std"), terms: "standard:iso_iec_27001");
        foreach (var isPrivate in new[] { false, true })
            await app.Db(db => db.Database.ExecuteSqlRawAsync("""
                INSERT INTO proposal (id, kind, target_type, title, payload, field_sources, source_label, source_url, risk_flags, origin, model, status,
                    rejection_code, review_note, is_batch, row_count, created_at, private)
                VALUES ({0}, 'new_obligation', 'obligation', 'A new duty', {1}::jsonb, '{{}}'::jsonb, '', '', {2}, 'user', '', 'open', '', '', false, 0, now(), {3})
                """, [Guid.CreateVersion7(), JsonSerializer.Serialize(new { instrument = swedishKey }), Array.Empty<string>(), isPrivate], Ct));

        var card = await Get(reader, $"/api/v1/instruments/{directive}");
        var implementedBy = card.GetProperty("implementedBy").EnumerateArray().ToList();
        Assert.Equal([swedish, danish], implementedBy.Select(l => l.GetProperty("id").GetGuid()));
        Assert.Equal(2, implementedBy[0].GetProperty("obligationCounts").GetProperty("inLibrary").GetInt32());
        Assert.Equal(1, implementedBy[0].GetProperty("obligationCounts").GetProperty("inScope").GetInt32());
        Assert.Equal(0, implementedBy[1].GetProperty("obligationCounts").GetProperty("inLibrary").GetInt32());
        Assert.Equal(0, card.GetProperty("obligationCounts").GetProperty("inLibrary").GetInt32());
        Assert.Empty(card.GetProperty("implements").EnumerateArray());

        var act = await Get(reader, $"/api/v1/instruments/{swedish}");
        Assert.Equal(directive, Assert.Single(act.GetProperty("implements").EnumerateArray()).GetProperty("id").GetGuid());
        var counts = act.GetProperty("obligationCounts");
        Assert.Equal(2, counts.GetProperty("inLibrary").GetInt32());
        Assert.Equal(1, counts.GetProperty("inScope").GetInt32());
        Assert.Equal(1, counts.GetProperty("waitingForReview").GetInt32());
        Assert.Equal(2, (await Get(reader, $"/api/v1/obligations?instrument={swedishKey}&footprint=all")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await Get(reader, $"/api/v1/obligations?instrument={swedishKey}")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task INV_S2_INV_S23_the_provision_tree_holds_every_version_in_every_language()
    {
        var reader = await app.Person("reader");
        var swedishReader = await app.Person("reader");
        await app.Db(db => db.Database.ExecuteSqlRawAsync("UPDATE app_user SET locale_id = (SELECT id FROM language WHERE key = 'sv') WHERE id = {0}", [swedishReader.Id], Ct));
        var act = await Instrument(Key("sfs"));
        var chapter = await Provision(act, Key("ch"), "chapter", null, 1, "4 kap.");
        var section = await Provision(act, Key("sec"), "section", chapter, 2, "4 kap. 2 §");
        await ProvisionVersion(section, 1, new DateOnly(2025, 1, 1), "", ("sv", "Banken ska känna sin kund.", true, false), ("en", "The bank shall know its customer.", false, true));
        await ProvisionVersion(section, 2, new DateOnly(2026, 11, 1), "Applies to accounts opened after the date.",
            ("sv", "Banken ska känna sin kund. Den ska dokumentera det.", true, false), ("en", "The bank shall know its customer. It shall document it.", false, true));
        await ProvisionVersion(chapter, 1, null, "");
        var finnish = await Instrument(Key("fin"), jurisdiction: "fi");
        var finnishSection = await Provision(finnish, Key("fsec"), "section", null, 1, "1 §");
        await ProvisionVersion(finnishSection, 1, new DateOnly(2025, 1, 1), "", ("fi", "Pankin on tunnettava asiakkaansa.", true, false),
            ("sv", "Banken ska känna sin kund.", false, false), ("en", "The bank shall know its customer.", false, true));

        var tree = await Get(reader, $"/api/v1/instruments/{act}/provisions?asOf=2026-06-30");
        var root = Assert.Single(tree.EnumerateArray());
        Assert.Equal("chapter", root.GetProperty("kind").GetProperty("key").GetString());
        var empty = Assert.Single(root.GetProperty("versions").EnumerateArray());
        Assert.Empty(empty.GetProperty("texts").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("text").ValueKind);
        var node = Assert.Single(root.GetProperty("children").EnumerateArray());
        Assert.Equal(1, node.GetProperty("inForceVersion").GetInt32());
        var versions = node.GetProperty("versions").EnumerateArray().ToList();
        Assert.Equal("2026-10-31", versions[0].GetProperty("effectiveTo").GetProperty("date").GetString());
        Assert.Equal("Applies to accounts opened after the date.", versions[1].GetProperty("transitionalNote").GetString());
        Assert.Equal(["sv", "en"], versions[1].GetProperty("texts").EnumerateArray().Select(t => t.GetProperty("language").GetString()));
        Assert.True(versions[1].GetProperty("texts")[0].GetProperty("isOriginal").GetBoolean());
        Assert.True(versions[1].GetProperty("texts")[1].GetProperty("isMachine").GetBoolean());
        Assert.Equal("en", versions[1].GetProperty("text").GetProperty("language").GetString());
        var later = Assert.Single((await Get(reader, $"/api/v1/instruments/{act}/provisions?asOf=2026-11-01")).EnumerateArray());
        Assert.Equal(2, later.GetProperty("children")[0].GetProperty("inForceVersion").GetInt32());
        var forSwede = (await Get(swedishReader, $"/api/v1/instruments/{act}/provisions"))[0].GetProperty("children")[0].GetProperty("versions")[1];
        Assert.Equal("sv", forSwede.GetProperty("text").GetProperty("language").GetString());

        var finnishTexts = (await Get(reader, $"/api/v1/instruments/{finnish}/provisions"))[0].GetProperty("versions")[0].GetProperty("texts").EnumerateArray().ToList();
        Assert.Equal(["fi", "en", "sv"], finnishTexts.Select(t => t.GetProperty("language").GetString()));
        Assert.False(finnishTexts[2].GetProperty("isOriginal").GetBoolean() || finnishTexts[2].GetProperty("isMachine").GetBoolean());

        var diff = await Get(reader, $"/api/v1/provisions/{section}/diff");
        Assert.Equal(1, diff.GetProperty("fromVersion").GetInt32());
        Assert.Equal(2, diff.GetProperty("toVersion").GetInt32());
        Assert.Equal("en", diff.GetProperty("language").GetString());
        Assert.True(diff.GetProperty("isMachine").GetBoolean());
        Assert.Equal(JsonValueKind.Null, diff.GetProperty("fromConfirmation").ValueKind);
        Assert.Equal(["equal", "insert"], diff.GetProperty("segments").EnumerateArray().Select(s => s.GetProperty("op").GetString()));
        Assert.Equal("sv", (await Get(reader, $"/api/v1/provisions/{section}/diff?lang=sv")).GetProperty("language").GetString());
        Assert.Equal("unknown_key", await Code(await reader.Client.GetAsync($"/api/v1/provisions/{section}/diff?from=7", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await reader.Client.GetAsync($"/api/v1/provisions/{chapter}/diff", Ct)).StatusCode);
    }

    [Fact]
    public async Task INV_S3_an_obligation_states_the_duty_and_its_facets()
    {
        var reader = await app.Person("reader");
        var act = await Instrument(Key("sfs"), officialRef: "SFS 2017:630", shortName: "AML act");
        var key = Key("ob");
        var obligation = await Obligation(act, key, false, "Identify the customer", "service_type:advice");
        var related = await Obligation(act, Key("ob-rel"));
        await Seed("INSERT INTO obligation_relation (id, from_obligation_id, to_obligation_id, relation_type_id) VALUES ({0}, {1}, {2}, (SELECT id FROM relation_type WHERE key = 'related'))",
            Guid.CreateVersion7(), obligation, related);
        await Seed("INSERT INTO obligation_tag (id, obligation_id, tag_id) VALUES ({0}, {1}, (SELECT id FROM library_tag WHERE key = 'advice'))", Guid.CreateVersion7(), obligation);
        var section = await Provision(act, Key("sec"), "section", null, 1, "2 kap. 1 §");
        await Cite(obligation, section);
        await Version(obligation, 1, new DateOnly(2025, 1, 1), ("en", "Identify every customer before the relationship starts.", true, false));

        foreach (var address in new[] { obligation.ToString(), key })
        {
            var card = await Get(reader, $"/api/v1/obligations/{address}");
            Assert.Equal(obligation, card.GetProperty("id").GetGuid());
            Assert.Equal("conduct", card.GetProperty("dutyType").GetProperty("key").GetString());
            Assert.Equal("banking", card.GetProperty("regime").GetProperty("key").GetString());
            Assert.Equal("act", card.GetProperty("bindingLevel").GetProperty("key").GetString());
            Assert.Equal("On onboarding", card.GetProperty("triggerFrequency").GetString());
            Assert.Equal("Five years", card.GetProperty("retention").GetString());
            Assert.Equal("Administrative fine", card.GetProperty("sanctionExposure").GetString());
            Assert.Contains(card.GetProperty("scope").EnumerateArray(), d => d.GetProperty("dimension").GetProperty("key").GetString() == "service_type");
            Assert.Equal("advice", Assert.Single(card.GetProperty("tags").EnumerateArray()).GetProperty("key").GetString());
            Assert.Equal(section, Assert.Single(card.GetProperty("provisions").EnumerateArray()).GetProperty("id").GetGuid());
            var link = Assert.Single(card.GetProperty("related").EnumerateArray());
            Assert.Equal(related, link.GetProperty("id").GetGuid());
            Assert.Equal("related", link.GetProperty("relation").GetProperty("key").GetString());
            Assert.Equal("Identify every customer before the relationship starts.", card.GetProperty("summary").GetProperty("text").GetString());
        }
        Assert.Empty((await Get(reader, $"/api/v1/obligations/{related}")).GetProperty("provisions").EnumerateArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await reader.Client.GetAsync($"/api/v1/obligations/{new string('a', 121)}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.GetAsync("/api/v1/obligations/no-such-key", Ct)).StatusCode);
    }

    [Fact]
    public async Task INV_S4_INV_S5_as_of_returns_the_version_in_force_and_the_diff_is_by_sentence()
    {
        var reader = await app.Person("reader");
        var act = await Instrument(Key("sfs"));
        var obligation = await Obligation(act, Key("ob"));
        await Version(obligation, 1, new DateOnly(2025, 1, 1), ("en", "Check the customer. Keep the record. Report doubts.", true, false));
        await Version(obligation, 2, new DateOnly(2026, 10, 1), ("en", "Check the customer. Keep the record for five years. Report doubts.", true, false));

        var before = await Get(reader, $"/api/v1/obligations/{obligation}?asOf=2026-06-30");
        Assert.Equal(1, before.GetProperty("version").GetProperty("versionNumber").GetInt32());
        Assert.Equal("2026-09-30", before.GetProperty("versions")[0].GetProperty("effectiveTo").GetProperty("date").GetString());
        Assert.StartsWith("Check the customer. Keep the record. ", before.GetProperty("summary").GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal(2, (await Get(reader, $"/api/v1/obligations/{obligation}?asOf=2026-10-01")).GetProperty("version").GetProperty("versionNumber").GetInt32());

        var diff = await Get(reader, $"/api/v1/obligations/{obligation}/diff");
        Assert.Equal("2025-01-01", diff.GetProperty("fromEffective").GetProperty("date").GetString());
        Assert.Equal("2026-10-01", diff.GetProperty("toEffective").GetProperty("date").GetString());
        var segments = diff.GetProperty("segments").EnumerateArray().Select(s => (s.GetProperty("op").GetString(), s.GetProperty("text").GetString())).ToList();
        Assert.Equal(("equal", "Check the customer."), segments[0]);
        Assert.Contains(("delete", "Keep the record."), segments);
        Assert.Contains(("insert", "Keep the record for five years."), segments);
        Assert.Equal(("equal", "Report doubts."), segments[^1]);
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync($"/api/v1/obligations/{obligation}/diff?from=0", Ct), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task INV_S6_text_is_held_in_the_original_language_with_labelled_translations()
    {
        var reader = await app.Person("reader");
        var obligation = await Obligation(await Instrument(Key("sfs")), Key("ob"));
        await Version(obligation, 1, new DateOnly(2025, 1, 1), ("sv", "Banken ska känna sin kund.", true, false), ("en", "The bank shall know its customer.", false, true));
        var card = await Get(reader, $"/api/v1/obligations/{obligation}");
        Assert.Equal("en", card.GetProperty("summary").GetProperty("language").GetString());
        Assert.True(card.GetProperty("summary").GetProperty("isMachine").GetBoolean());
        var original = Assert.Single(card.GetProperty("translations").EnumerateArray(), t => t.GetProperty("language").GetString() == "sv");
        Assert.True(original.GetProperty("isOriginal").GetBoolean());
    }

    [Fact]
    public async Task INV_S8_the_reverification_stamp_is_the_only_write_outside_a_proposal()
    {
        var editor = await app.Person("library_editor");
        var reader = await app.Person("reader");
        var key = Key("ob");
        var obligation = await Obligation(await Instrument(Key("sfs")), key);
        var url = $"/api/v1/obligations/{obligation}/verifications";

        Assert.Equal("step_up_required", await Code(await editor.Client.PostAsJsonAsync(url, new { outcome = "no_change" }, Ct), HttpStatusCode.Forbidden));
        await reader.StepUp();
        Assert.Equal("permission_denied", await Code(await reader.Client.PostAsJsonAsync(url, new { outcome = "no_change" }, Ct), HttpStatusCode.Forbidden));
        await editor.StepUp();
        Assert.Equal("unknown_key", await Code(await editor.Client.PostAsJsonAsync(url, new { outcome = "fine" }, Ct), HttpStatusCode.UnprocessableEntity));
        Assert.False(await app.Db(db => db.Verifications.AnyAsync(v => v.SubjectId == obligation, Ct)));

        var found = await Json(await editor.Client.PostAsJsonAsync(url, new { outcome = "change_found", note = "The page moved." }, Ct), HttpStatusCode.Created);
        Assert.Equal(JsonValueKind.Null, found.GetProperty("lastVerifiedAt").ValueKind);
        var stamped = await Json(await editor.Client.PostAsJsonAsync(url, new { outcome = "no_change" }, Ct), HttpStatusCode.Created);
        Assert.Equal(editor.Id, stamped.GetProperty("verifiedBy").GetProperty("id").GetGuid());
        var row = await app.Db(db => db.Obligations.SingleAsync(o => o.Id == obligation, Ct));
        Assert.Equal(editor.Id, row.VerifiedById);
        Assert.NotNull(row.LastVerifiedAt);
        Assert.Equal(2, await app.Db(db => db.Verifications.CountAsync(v => v.SubjectId == obligation, Ct)));
        var audits = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == obligation).ToListAsync(Ct));
        Assert.Equal(2, audits.Count);
        Assert.All(audits, a => Assert.Equal("library.reverified", a.Action));
        Assert.All(audits, a => Assert.Equal(key, a.SubjectTitle));
        Assert.All(audits, a => Assert.NotNull(a.StepUpEventId));
        Assert.Contains(audits, a => a.Summary == $"Re-verified {key} against its source (no_change).");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => app.Db(db =>
            db.Database.ExecuteSqlRawAsync("UPDATE obligation SET retention = 'Forever' WHERE id = {0}", [obligation], Ct)));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        var privateOne = await Obligation(await Instrument(Key("own"), isPrivate: true), Key("own-ob"), isPrivate: true);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.Client.PostAsJsonAsync($"/api/v1/obligations/{privateOne}/verifications", new { outcome = "no_change" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task INV_S9_INV_S15_the_organisations_own_records_read_private_to_us_and_an_agent_access_entry_never_reads_them()
    {
        var reader = await app.Person("reader");
        var shared = await Instrument(Key("shared"));
        var sharedKey = await app.Db(db => db.Instruments.Where(i => i.Id == shared).Select(i => i.StableKey).SingleAsync(Ct));
        var sharedDuty = await Obligation(shared, Key("ob"));
        var own = await Instrument(Key("own"), isPrivate: true);
        var ownDuty = await Obligation(own, Key("own-ob"), isPrivate: true);
        var ownKey = await app.Db(db => db.Instruments.Where(i => i.Id == own).Select(i => i.StableKey).SingleAsync(Ct));

        var row = Assert.Single((await Get(reader, $"/api/v1/obligations?instrument={ownKey}")).GetProperty("items").EnumerateArray());
        Assert.True(row.GetProperty("privateToUs").GetBoolean());
        Assert.True((await Get(reader, $"/api/v1/instruments/{own}")).GetProperty("privateToUs").GetBoolean());
        Assert.False((await Get(reader, $"/api/v1/obligations/{sharedDuty}")).GetProperty("privateToUs").GetBoolean());

        var entry = await AgentAccess(reader.Id);
        await using var scope = app.Services.CreateAsyncScope();
        var logic = Confined(scope, entry);
        Assert.Single((await logic.List(Filters(instrument: sharedKey), (20, 0), Ct)).Items);
        Assert.Empty((await logic.List(Filters(instrument: ownKey), (20, 0), Ct)).Items);
        Assert.Equal(404, (await Assert.ThrowsAsync<ProblemException>(() => logic.Get(ownDuty.ToString(), null, Ct))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<ProblemException>(() => logic.Sources(ownDuty.ToString(), Ct))).Status);
        Assert.Equal("unknown_filter", (await Assert.ThrowsAsync<ProblemException>(() => logic.List(Filters(footprint: "all"), (20, 0), Ct))).Code);
        var reachOff = await Assert.ThrowsAsync<ProblemException>(() => logic.List(Filters(tenantTag: ["follow_up"]), (20, 0), Ct));
        Assert.Equal((403, "tenant_reach_off"), (reachOff.Status, reachOff.Code));
        var instruments = ActivatorUtilities.CreateInstance<InstrumentLogic>(scope.ServiceProvider, ConfinedCore(scope, entry));
        Assert.Equal(404, (await Assert.ThrowsAsync<ProblemException>(() => instruments.Get(own.ToString(), Ct))).Status);
        Assert.Equal(shared, (await instruments.Get(shared.ToString(), Ct)).Id);
    }

    [Fact]
    public async Task INV_S10_legal_dates_are_plain_dates_with_a_precision()
    {
        var reader = await app.Person("reader");
        var id = await Instrument(Key("sfs"), inForce: new DateOnly(2026, 10, 1), precision: "quarter");
        var stored = await app.Db(db => db.Instruments.Where(i => i.Id == id).Select(i => new { i.InForceFrom, i.InForceFromPrecision }).SingleAsync(Ct));
        Assert.Equal((new DateOnly(2026, 10, 1), "quarter"), (stored.InForceFrom!.Value, stored.InForceFromPrecision));
        var date = (await Get(reader, $"/api/v1/instruments/{id}")).GetProperty("inForceFrom");
        Assert.Equal("2026-10-01", date.GetProperty("date").GetString());
        Assert.Equal("quarter", date.GetProperty("precision").GetString());
    }

    [Fact]
    public async Task INV_S11_an_edition_of_a_standard_holds_public_facts_no_text_and_opts_in()
    {
        var reader = await app.Person("reader");
        var standard = await Instrument(Key("iso"), level: "standard", jurisdiction: "intl", officialRef: "ISO/IEC 27001:2022", shortName: "ISO/IEC 27001", authority: null);
        var key = await app.Db(db => db.Instruments.Where(i => i.Id == standard).Select(i => i.StableKey).SingleAsync(Ct));
        var duty = await Obligation(standard, Key("iso-ob"), terms: "standard:iso_iec_27001");

        var card = await Get(reader, $"/api/v1/obligations/{duty}");
        Assert.Equal("standard", card.GetProperty("bindingLevel").GetProperty("kind").GetString());
        Assert.False(card.GetProperty("inFootprint").GetBoolean());
        Assert.Equal("standard", Assert.Single(card.GetProperty("outsideReason").EnumerateArray()).GetProperty("dimension").GetProperty("key").GetString());
        Assert.Empty((await Get(reader, $"/api/v1/instruments/{standard}/provisions")).EnumerateArray());
        Assert.Equal(0, (await Get(reader, $"/api/v1/obligations?instrument={key}")).GetProperty("total").GetInt32());
        Assert.Equal([duty], (await Get(reader, $"/api/v1/obligations?instrument={key}&footprint=all")).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => Provision(standard, Key("iso-sec"), "section", null, 1, "A.5"));
        Assert.NotNull(refused.SqlState);
    }

    [Fact]
    public async Task INV_S14_a_record_an_agent_confirmed_reads_as_machine_confirmed_until_a_person_reverifies_it()
    {
        var editor = await app.Person("library_editor", "reader");
        var (proposer, confirmer) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        foreach (var agent in new[] { proposer, confirmer })
            await Seed("""
                INSERT INTO agent (id, key, kind, description, active, current_version, scope, tenant_configurable, runtime, default_cadence, writes_to, platform_effort, platform_model)
                VALUES ({0}, {1}, 'research', '', true, 1, 'platform', false, 'platform', 'daily', 'library', '', '')
                """, agent, Key("agent"));
        var proposal = Guid.CreateVersion7();
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO proposal (id, kind, target_type, title, payload, field_sources, source_label, source_url, risk_flags, origin, model, status,
                rejection_code, review_note, is_batch, row_count, created_at, proposed_by_agent_id, reviewed_by_agent_id, private)
            VALUES ({0}, 'new_obligation', 'obligation', 'A new duty', '{{}}'::jsonb, {1}::jsonb, 'The act as published', 'https://example.test/act', {2}, 'agent', '',
                'applied', '', '', false, 0, now(), {3}, {4}, false)
            """, [proposal, """{"summary": "https://example.test/act#2"}""", Array.Empty<string>(), proposer, confirmer], Ct));
        var duty = await Obligation(await Instrument(Key("sfs")), Key("ob"));
        await Seed("""
            INSERT INTO obligation_version (id, version_number, effective_from, effective_from_precision, verified_origin, created_at, obligation_id, applied_by_proposal_id, verified_by_agent_id)
            VALUES ({0}, 1, '2025-01-01', 'day', 'agent', now(), {1}, {2}, {3})
            """, Guid.CreateVersion7(), duty, proposal, confirmer);

        var provenance = (await Get(editor, $"/api/v1/obligations/{duty}")).GetProperty("provenance");
        Assert.Equal("agent", provenance.GetProperty("verifiedOrigin").GetString());
        Assert.Equal(proposer, provenance.GetProperty("proposedByAgent").GetProperty("id").GetGuid());
        Assert.Equal(confirmer, provenance.GetProperty("confirmedByAgent").GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, provenance.GetProperty("verifiedBy").ValueKind);
        var source = Assert.Single((await Get(editor, $"/api/v1/obligations/{duty}/sources")).GetProperty("items").EnumerateArray());
        Assert.Equal(("summary", "https://example.test/act#2", "The act as published"),
            (source.GetProperty("field").GetString(), source.GetProperty("url").GetString(), source.GetProperty("label").GetString()));

        await editor.StepUp();
        await Json(await editor.Client.PostAsJsonAsync($"/api/v1/obligations/{duty}/verifications", new { outcome = "no_change" }, Ct), HttpStatusCode.Created);
        Assert.Equal(editor.Id, (await Get(editor, $"/api/v1/obligations/{duty}")).GetProperty("provenance").GetProperty("verifiedBy").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task INV_S17_the_inventory_narrows_to_one_country_or_several()
    {
        // The country filter is what this proves; footprint=all keeps it independent of the scope other tests approve.
        var reader = await app.Person("reader");
        var token = Guid.NewGuid().ToString("N");
        foreach (var country in new[] { "eu", "se", "dk", "no" })
            await Obligation(await Instrument(Key(country), jurisdiction: country), $"{country}-{token}"[..30], false, $"Duty {token} {country}");
        async Task<string[]> Listed(string query) => Keys(await Get(reader, $"/api/v1/obligations?footprint=all&q={token}{query}")).Select(k => k[..2]).ToArray();

        Assert.Equal(["dk", "eu", "no", "se"], await Listed(""));
        Assert.Equal(["se"], await Listed("&jurisdiction=se"));
        Assert.Equal(["no", "se"], await Listed("&jurisdiction=se&jurisdiction=no"));
        Assert.Equal(["eu"], await Listed("&jurisdiction=eu"));
        Assert.Empty(await Listed("&jurisdiction=zz"));
        var tooMany = string.Concat(Enumerable.Range(0, 21).Select(i => $"&jurisdiction=j{i}"));
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync($"/api/v1/obligations?jurisdiction=se{tooMany}", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync($"/api/v1/obligations?jurisdiction={new string('x', 81)}", Ct), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task INV_S18_a_pill_names_an_instrument_in_one_to_three_words()
    {
        var reader = await app.Person("reader");
        const string full = "Bekendtgørelse om god skik for finansielle virksomheder";
        var danish = await Instrument(Key("bek"), jurisdiction: "dk", shortName: full, officialRef: "BEK nr 330 af 07/04/2016");
        var duty = await Obligation(danish, Key("ob"));
        var kept = await Instrument(Key("fffs"), shortName: "FFFS 2017:2", officialRef: "FFFS 2017:2");

        Assert.Equal("BEK 330/2016", (await Get(reader, $"/api/v1/instruments/{danish}")).GetProperty("shortName").GetString());
        Assert.Equal("BEK 330/2016", (await Get(reader, $"/api/v1/obligations/{duty}")).GetProperty("instrument").GetProperty("shortName").GetString());
        Assert.Equal("FFFS 2017:2", (await Get(reader, $"/api/v1/instruments/{kept}")).GetProperty("shortName").GetString());
        Assert.Equal(full, await app.Db(db => db.Instruments.Where(i => i.Id == danish).Select(i => i.ShortName).SingleAsync(Ct)));
    }

    [Fact]
    public async Task INV_S20_an_obligation_shows_the_words_of_the_rule_in_the_language_they_were_published_in()
    {
        var reader = await app.Person("reader");
        var ordinance = await Instrument(Key("sfs"));
        var duty = await Obligation(ordinance, Key("ob"));
        await Version(duty, 1, new DateOnly(2025, 1, 1), ("en", "Know the customer.", true, false));
        foreach (var (n, label) in new[] { (1, "3 §"), (2, "4 §") })
        {
            var section = await Provision(ordinance, Key("sec"), "section", null, n, label);
            await ProvisionVersion(section, 1, new DateOnly(2025, 1, 1), "", ("sv", $"Paragraf {n}.", true, false), ("en", $"Section {n}.", false, true));
            await Cite(duty, section);
        }
        var card = await Get(reader, $"/api/v1/obligations/{duty}");
        var provisions = card.GetProperty("provisions").EnumerateArray().ToList();
        Assert.Equal(["3 §", "4 §"], provisions.Select(p => p.GetProperty("refLabel").GetString()));
        foreach (var p in provisions)
        {
            var texts = p.GetProperty("texts").EnumerateArray().ToList();
            Assert.Equal(["sv", "en"], texts.Select(t => t.GetProperty("language").GetString()));
            Assert.True(texts[0].GetProperty("isOriginal").GetBoolean());
            Assert.True(texts[1].GetProperty("isMachine").GetBoolean());
        }
        Assert.True(card.GetProperty("summary").GetProperty("isOriginal").GetBoolean());
    }

    [Fact]
    public async Task INV_S24_the_inventory_groups_obligations_under_their_regulation_with_its_counts_in_one_read()
    {
        var reader = await app.Person("reader");
        var token = Guid.NewGuid().ToString("N")[..12];
        var act = await Instrument(Key("grp"), shortName: $"Grouped {token} act");
        var empty = await Instrument(Key("grp"), shortName: $"Grouped {token} directive");
        var undecided = await Obligation(act, Key("ob-open"));
        var decided = await Obligation(act, Key("ob-gap"));
        await Obligation(act, Key("ob-out"), terms: "standard:iso_iec_27001");
        var entry = Guid.CreateVersion7();
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO tenant_obligation (id, applicability, applicability_reason, status_note, process, system, evidence_location, version, updated_at,
                compliance_status_id, first_line_owner_id, obligation_id, owner_team_id)
            VALUES ({0}, 'applies', '', '', '', '', '', 1, now(), (SELECT id FROM compliance_status WHERE key = 'gap'), {1}, {2}, NULL);
            INSERT INTO gap (id, title, description, identified_at, remediation, acceptance_note, version, identified_by_id, severity_id, source_id, status_id, tenant_obligation_id)
            VALUES ({3}, 'Open gap', '', now(), '', '', 1, {1}, (SELECT id FROM risk_rating ORDER BY sort_order LIMIT 1),
                (SELECT id FROM gap_source ORDER BY sort_order LIMIT 1), (SELECT id FROM gap_status WHERE key = 'open'), {0});
            INSERT INTO gap (id, title, description, identified_at, remediation, acceptance_note, version, identified_by_id, severity_id, source_id, status_id, tenant_obligation_id)
            VALUES ({4}, 'Closed gap', '', now(), '', '', 1, {1}, (SELECT id FROM risk_rating ORDER BY sort_order LIMIT 1),
                (SELECT id FROM gap_source ORDER BY sort_order LIMIT 1), (SELECT id FROM gap_status WHERE key = 'closed'), {0});
            """, [entry, reader.Id, decided, Guid.CreateVersion7(), Guid.CreateVersion7()], Ct));
        string Url(string query, string footprint = "all") => $"/api/v1/instruments?footprint={footprint}&q=Grouped%20{token}{query}";
        JsonElement Row(JsonElement page, Guid id) => page.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == id);

        // One read gives every regulation its counts: the library's, the scope's and the register's.
        var page = await Get(reader, Url(""));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        var counts = Row(page, act).GetProperty("counts");
        Assert.Equal(3, Row(page, act).GetProperty("obligationCount").GetInt32());
        Assert.Equal((3, 2, 1, 1), (counts.GetProperty("inLibrary").GetInt32(), counts.GetProperty("inScope").GetInt32(),
            counts.GetProperty("undecided").GetInt32(), counts.GetProperty("openGaps").GetInt32()));
        var none = Row(page, empty).GetProperty("counts");
        Assert.Equal((0, 0, 0), (none.GetProperty("inLibrary").GetInt32(), none.GetProperty("inScope").GetInt32(), Row(page, empty).GetProperty("obligationCount").GetInt32()));
        var actKey = Row(page, act).GetProperty("stableKey").GetString();
        Assert.Equal(undecided, Assert.Single((await Get(reader, $"/api/v1/obligations?instrument={actKey}&applicability=under_assessment")).GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        // A filter only an obligation has keeps the regulations with an obligation it lets through, and counts those.
        var applying = await Get(reader, Url("&applicability=applies"));
        Assert.Equal(act, Assert.Single(applying.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(1, applying.GetProperty("total").GetInt32());
        Assert.Equal(1, Row(applying, act).GetProperty("obligationCount").GetInt32());
        Assert.Equal(2, Row(await Get(reader, Url("&dutyType=conduct", "in")), act).GetProperty("obligationCount").GetInt32());
        Assert.Equal(0, (await Get(reader, Url("&jurisdiction=dk"))).GetProperty("total").GetInt32());
        // A link to one regulation lists that one, with obligations or without.
        var emptyKey = Row(page, empty).GetProperty("stableKey").GetString();
        Assert.Equal(empty, Assert.Single((await Get(reader, Url($"&instrument={emptyKey}"))).GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal("unknown_key", await Code(await reader.Client.GetAsync(Url("&term=service_type:nothing"), Ct), HttpStatusCode.UnprocessableEntity));

        // The register's counts and filters are for a reader of the register only.
        var roleKey = Key("libonly");
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO tenant_role (id, key, usage_note, sort_order, active, is_system, is_default, created, permissions)
            VALUES ({0}, {1}, '', 99, true, false, false, now(), {2})
            """, [Guid.CreateVersion7(), roleKey, new[] { "library.read" }], Ct));
        var libraryOnly = await app.Person(roleKey);
        var withheld = Row(await Get(libraryOnly, Url("")), act).GetProperty("counts");
        Assert.Equal(3, withheld.GetProperty("inLibrary").GetInt32());
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (withheld.GetProperty("undecided").ValueKind, withheld.GetProperty("openGaps").ValueKind));
        Assert.Equal("register.read", (await Json(await libraryOnly.Client.GetAsync(Url("&applicability=applies"), Ct), HttpStatusCode.Forbidden)).GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task INV_S25_one_search_in_the_grouped_inventory_finds_regulations_and_their_matching_obligations()
    {
        var reader = await app.Person("reader");
        var token = "w" + Guid.NewGuid().ToString("N")[..10];
        var only = "w" + Guid.NewGuid().ToString("N")[..10];
        var phrase = $"nudging {token}";
        var large = await Instrument(Key("duty"), shortName: $"Consumer duty {token[..4]}");
        var matching = new List<Guid>();
        for (var n = 0; n < 3; n++) matching.Add(await Duty(large, $"No {phrase} pattern number {n} may steer a customer during onboarding."));
        await Duty(large, "Explain the price of every product before the sale.");
        await Duty(large, "Keep the record of each complaint for five years.");
        var other = await Instrument(Key("guide"), shortName: $"Guidance {token[..4]}");
        var best = await Duty(other, $"{phrase} {only}");
        var named = await Instrument(Key("named"), shortName: $"Rules on {phrase}");
        var hidden = await Instrument(Key("hidden"), shortName: $"Standard {token[..4]}");
        var outside = await Duty(hidden, $"No {phrase} outside the scope.", terms: "standard:iso_iec_27001");
        object Body(string q, object? more = null) => Merge(new { q }, more);

        // The same text finds the same obligations as the list's search, inside the same scope.
        var listed = Ids((await (await reader.Client.PostAsJsonAsync("/api/v1/search", new { q = phrase, types = new[] { "obligation" }, limit = 100 }, Ct)).Json()).GetProperty("items"));
        Assert.Equal(matching.Append(best).Order(), listed.Order());

        // One box finds both: the regulations of the obligations found, the best match's first, then the one found by name.
        var page = await SearchInstruments(reader, Body(phrase));
        Assert.Equal([.. listed.Select(id => id == best ? other : large).Distinct(), named], Ids(page.GetProperty("items")));
        Assert.True(page.GetProperty("matchesComplete").GetBoolean());
        Assert.Equal([best], Ids(Row(page, other).GetProperty("matches")));
        Assert.Equal(listed.Where(matching.Contains), Ids(Row(page, large).GetProperty("matches")));
        Assert.Equal(5, Row(page, large).GetProperty("obligationCount").GetInt32());
        Assert.Empty(Row(page, named).GetProperty("matches").EnumerateArray());
        Assert.Equal((false, false, true), (Row(page, large).GetProperty("foundByName").GetBoolean(), Row(page, other).GetProperty("foundByName").GetBoolean(),
            Row(page, named).GetProperty("foundByName").GetBoolean()));
        // Paging keeps the ranked order: the second page of one row is the second regulation.
        Assert.Equal([Ids(page.GetProperty("items"))[1]], Ids((await SearchInstruments(reader, Body(phrase, new { limit = 1, offset = 1 }))).GetProperty("items")));
        // An obligation outside the scope in view is neither listed nor counted; lifting the scope finds it.
        Assert.DoesNotContain(hidden, Ids(page.GetProperty("items")));
        Assert.Equal([outside], Ids(Row(await SearchInstruments(reader, Body(phrase, new { footprint = "all" })), hidden).GetProperty("matches")));
        // GET /instruments no longer searches obligations, and the phrase never has to travel in its address to do so.
        Assert.Equal([named], Ids((await Get(reader, $"/api/v1/instruments?q={Uri.EscapeDataString(phrase)}")).GetProperty("items")));

        // One read gives the page every row and every match: the same queries and one model call for one regulation or four.
        var commands = new CommandCount();
        var embedder = new CountingEmbedder(new MockEmbedder(app.Services.GetRequiredService<Settings>()));
        await using var counted = Counted(commands, embedder);
        var client = counted.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, reader.Id.ToString());
        async Task<(int Rows, int Queries, int Calls)> Read(string q)
        {
            var (queries, calls) = (commands.Count, embedder.Calls);
            var read = await Json(await client.PostAsJsonAsync("/api/v1/instruments/search", new { q, footprint = "all" }, Ct), HttpStatusCode.OK);
            return (read.GetProperty("items").GetArrayLength(), commands.Count - queries, embedder.Calls - calls);
        }
        await Read(only);
        var one = await Read(only);
        var four = await Read(phrase);
        Assert.Equal((1, 4), (one.Rows, four.Rows));
        Assert.Equal((one.Queries, 1), (four.Queries, four.Calls));
        Assert.Equal(1, one.Calls);

        // Every filter narrows the matches, a register filter included: only the matching duty that applies stays, and only its regulation.
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO tenant_obligation (id, applicability, applicability_reason, status_note, process, system, evidence_location, version, updated_at,
                compliance_status_id, first_line_owner_id, obligation_id, owner_team_id)
            VALUES ({0}, 'applies', '', '', '', '', '', 1, now(), (SELECT id FROM compliance_status WHERE key = 'gap'), {1}, {2}, NULL)
            """, [Guid.CreateVersion7(), reader.Id, matching[1]], Ct));
        var applying = await SearchInstruments(reader, Body(phrase, new { applicability = "applies" }));
        Assert.Equal([large], Ids(applying.GetProperty("items")));
        Assert.Equal([matching[1]], Ids(Row(applying, large).GetProperty("matches")));
        Assert.Equal(1, Row(applying, large).GetProperty("obligationCount").GetInt32());

        // Without search.use the obligation search is refused, so nothing about an obligation is learned; the name search answers as before.
        var libraryOnly = await app.Person(await app.Role("library.read"));
        var refused = await Json(await libraryOnly.Client.PostAsJsonAsync("/api/v1/instruments/search", Body(phrase), Ct), HttpStatusCode.Forbidden);
        Assert.Equal("search.use", refused.GetProperty("requiredPermission").GetString());
        var byName = await Get(libraryOnly, $"/api/v1/instruments?q={Uri.EscapeDataString(phrase)}");
        Assert.Equal([named], Ids(byName.GetProperty("items")));
        Assert.Equal(JsonValueKind.Null, byName.GetProperty("matchesComplete").ValueKind);
        Assert.Equal(JsonValueKind.Null, Row(byName, named).GetProperty("matches").ValueKind);
        Assert.Equal(JsonValueKind.Null, Row(byName, named).GetProperty("foundByName").ValueKind);
        Assert.Equal("validation_error", await Code(await reader.Client.PostAsJsonAsync("/api/v1/instruments/search", new { footprint = "all" }, Ct), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task INV_S25_the_inventory_search_reads_every_filter_and_says_when_it_may_have_left_a_match_out()
    {
        var reader = await app.Person("reader");
        var token = "w" + Guid.NewGuid().ToString("N")[..10];
        var phrase = $"steering {token}";
        var act = await Instrument(Key("act"), shortName: $"Act {token[..4]}");
        var actKey = await app.Db(db => db.Instruments.Where(i => i.Id == act).Select(i => i.StableKey).SingleAsync(Ct));
        var plain = await Duty(act, $"No {phrase} at onboarding.");
        var reporting = await Duty(act, $"Report any {phrase} to the board.", dutyType: "reporting");
        var advice = await Duty(act, $"No {phrase} in advice.", terms: "service_type:advice");
        var later = await Duty(act, $"No {phrase} from 2031.", from: new DateOnly(2031, 1, 1));
        var own = await Obligation(act, Key("own"), isPrivate: true, title: $"Our {phrase}");
        await Version(own, 1, new DateOnly(2020, 1, 1), ("en", $"Our own rule on {phrase}.", true, false));
        await app.Index(own);
        object Body(object? more = null) => Merge(new { q = phrase, footprint = "all" }, more);
        async Task<List<Guid>> Matches(object body) =>
            (await SearchInstruments(reader, body)).GetProperty("items").EnumerateArray().SelectMany(r => Ids(r.GetProperty("matches"))).ToList();

        // As of today the duty whose only version starts in 2031 matches nothing; as of 2031 it does. A private obligation is never indexed.
        Assert.Equal(new[] { plain, reporting, advice }.Order(), (await Matches(Body())).Order());
        Assert.Contains(later, await Matches(Body(new { asOf = "2031-06-30" })));
        Assert.DoesNotContain(own, await Matches(Body(new { asOf = "2031-06-30" })));
        // A duty type and a term narrow the matches as they narrow the list.
        Assert.Equal([reporting], await Matches(Body(new { dutyType = "reporting" })));
        Assert.Equal([advice], await Matches(Body(new { term = new[] { "service_type:advice" } })));

        // Every filter is read before the search spends anything: a register filter without register.read is the same 403
        // with or without the search, and no model is asked.
        var searcher = await app.Person(await app.Role("library.read", "search.use"));
        var embedder = new CountingEmbedder(new MockEmbedder(app.Services.GetRequiredService<Settings>()));
        await using var counted = Counted(new CommandCount(), embedder);
        var client = counted.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, searcher.Id.ToString());
        var listRefusal = await Json(await client.GetAsync($"/api/v1/instruments?q={token}&applicability=applies", Ct), HttpStatusCode.Forbidden);
        var searchRefusal = await Json(await client.PostAsJsonAsync("/api/v1/instruments/search", Body(new { applicability = "applies" }), Ct), HttpStatusCode.Forbidden);
        Assert.Equal(("register.read", "register.read"), (listRefusal.GetProperty("requiredPermission").GetString(), searchRefusal.GetProperty("requiredPermission").GetString()));
        foreach (var bad in new object[] { new { dutyType = new string('x', 81) }, new { term = Enumerable.Repeat("service_type:advice", 21).ToArray() }, new { term = new[] { "service_type:nothing" } } })
            Assert.Equal(await Code(await client.GetAsync($"/api/v1/instruments?{Query(bad)}", Ct), HttpStatusCode.UnprocessableEntity),
                await Code(await client.PostAsJsonAsync("/api/v1/instruments/search", Body(bad), Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0, embedder.Calls);

        // An agent access entry searches inside the regulatory scope only, refused before any search.
        var entry = await AgentAccess(reader.Id);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var machine = Machine(entry, Permissions.Scopes.SearchRead);
            var core = ActivatorUtilities.CreateInstance<LibraryCore>(scope.ServiceProvider, machine);
            var logic = ActivatorUtilities.CreateInstance<InstrumentLogic>(scope.ServiceProvider, core, machine,
                ActivatorUtilities.CreateInstance<ObligationLogic>(scope.ServiceProvider, core, machine));
            Assert.Equal("unknown_filter", (await Assert.ThrowsAsync<ProblemException>(() => logic.Search(new InstrumentSearchRequest(phrase, "all"), (20, 0), Ct))).Code);
            var confined = await logic.Search(new InstrumentSearchRequest(phrase), (20, 0), Ct);
            Assert.DoesNotContain(own, confined.Items.SelectMany(i => i.Matches ?? []).Select(m => m.Id));
        }

        // Complete only when nothing can have been left out. Over the whole inventory the vector index answers once there
        // are more chunks than SEARCH_EXACT_MAX_CHUNKS, so the count is "at least"; one regulation is still ranked exactly.
        async Task<bool> Complete(Dictionary<string, string?> settings, object body, IEmbedder? use = null)
        {
            await using var host = app.WithWebHostBuilder(b =>
            {
                b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(settings));
                if (use is not null) b.ConfigureTestServices(s => s.AddSingleton(use));
            });
            var c = host.CreateClient();
            c.DefaultRequestHeaders.Add(TestSignIn.UserHeader, reader.Id.ToString());
            return (await Json(await c.PostAsJsonAsync("/api/v1/instruments/search", body, Ct), HttpStatusCode.OK)).GetProperty("matchesComplete").GetBoolean();
        }
        Assert.True((await SearchInstruments(reader, Body())).GetProperty("matchesComplete").GetBoolean());
        Assert.False(await Complete(new() { ["SEARCH_EXACT_MAX_CHUNKS"] = "0" }, Body()));
        Assert.True(await Complete(new() { ["SEARCH_EXACT_MAX_CHUNKS"] = "0" }, Body(new { instrument = actKey })));
        // A leg that stopped at its depth.
        Assert.False(await Complete(new() { ["SEARCH_RETRIEVAL_DEPTH"] = "2" }, Body()));
        // The query's vector was wanted and the model gave none: the search answers by keyword, and says it may be short.
        Assert.False(await Complete([], Body(), new TestEmbedder(new MockEmbedder(app.Services.GetRequiredService<Settings>())) { Down = true }));
        // More obligations matched than the 100 the search answers with: the 100 best, and not every one. (The statement's
        // own row cap is ten rows a hit for 100 hits or more, so it is reached only past this cap.)
        var many = "w" + Guid.NewGuid().ToString("N")[..10];
        for (var n = 0; n < 101; n++) await Duty(act, $"Rule {n} on {many}.");
        await using (var deep = app.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection([new("SEARCH_RETRIEVAL_DEPTH", "200")]))))
        {
            var c = deep.CreateClient();
            c.DefaultRequestHeaders.Add(TestSignIn.UserHeader, reader.Id.ToString());
            var capped = await Json(await c.PostAsJsonAsync("/api/v1/instruments/search", new { q = many, footprint = "all" }, Ct), HttpStatusCode.OK);
            Assert.False(capped.GetProperty("matchesComplete").GetBoolean());
            Assert.Equal(100, Row(capped, act).GetProperty("matches").GetArrayLength());
        }
    }

    /// <summary>An obligation with one version in English from the date given, indexed for the search.</summary>
    private async Task<Guid> Duty(Guid instrument, string summary, string dutyType = "conduct", DateOnly? from = null, params string[] terms)
    {
        var id = await Obligation(instrument, Key("ob"), title: "Treat customers fairly", terms: terms);
        if (dutyType != "conduct") await Seed("UPDATE obligation SET duty_type_id = (SELECT id FROM duty_type WHERE key = {0}) WHERE id = {1}", dutyType, id);
        await Version(id, 1, from ?? new DateOnly(2020, 1, 1), ("en", summary, true, false));
        await app.Index(id);
        return id;
    }

    private static async Task<JsonElement> SearchInstruments(Person p, object body) =>
        await Json(await p.Client.PostAsJsonAsync("/api/v1/instruments/search", body, Ct), HttpStatusCode.OK);

    private static List<Guid> Ids(JsonElement rows) => rows.EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();

    private static JsonElement Row(JsonElement page, Guid id) => page.GetProperty("items").EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == id);

    /// <summary>Two anonymous objects as one JSON object, the second's properties winning.</summary>
    private static Dictionary<string, object?> Merge(object first, object? more)
    {
        var merged = new Dictionary<string, object?>();
        foreach (var part in new[] { first, more })
            if (part is not null)
                foreach (var p in part.GetType().GetProperties()) merged[p.Name] = p.GetValue(part);
        return merged;
    }

    /// <summary>An anonymous object's properties as a query string, a list as repeated parameters.</summary>
    private static string Query(object values) => string.Join("&", values.GetType().GetProperties().SelectMany(p =>
        p.GetValue(values) is string[] list ? list.Select(v => $"{p.Name}={Uri.EscapeDataString(v)}") : [$"{p.Name}={Uri.EscapeDataString($"{p.GetValue(values)}")}"]));

    /// <summary>A host on the shared database whose every SQL command is counted and whose embedder counts its calls.</summary>
    private WebApplicationFactory<Program> Counted(CommandCount commands, IEmbedder embedder) => app.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
    {
        var builder = new NpgsqlDataSourceBuilder(ComplianceWatch.Platform.Db.Database.ToConnectionString(app.AppUrl));
        builder.UseVector();
        builder.UseLoggerFactory(LoggerFactory.Create(l => l.AddProvider(commands).SetMinimumLevel(LogLevel.Trace)));
        var source = builder.Build();
        services.AddSingleton(source);
        services.ConfigureDbContext<AppDb>(o => o.UseNpgsql(source, n => n.UseVector()));
        services.AddSingleton(embedder);
    }));

    // --- The gates and the register overlay ---

    [Fact]
    public async Task The_library_is_read_with_library_read_and_the_overlay_with_register_read()
    {
        var anonymous = app.CreateClient();
        Assert.Equal("unauthenticated", await Code(await anonymous.GetAsync("/api/v1/obligations", Ct), HttpStatusCode.Unauthorized));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/reference/languages", Ct)).StatusCode);
        var editor = await app.Person("library_editor");
        foreach (var url in new[] { "/api/v1/obligations", "/api/v1/instruments", "/api/v1/authorities", $"/api/v1/obligations/{Guid.NewGuid()}/sources" })
        {
            var refused = await Json(await editor.Client.GetAsync(url, Ct), HttpStatusCode.Forbidden);
            Assert.Equal("library.read", refused.GetProperty("requiredPermission").GetString());
        }

        var roleKey = Key("libonly");
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO tenant_role (id, key, usage_note, sort_order, active, is_system, is_default, created, permissions)
            VALUES ({0}, {1}, '', 99, true, false, false, now(), {2})
            """, [Guid.CreateVersion7(), roleKey, new[] { "library.read" }], Ct));
        var libraryOnly = await app.Person(roleKey);
        var reader = await app.Person("reader");
        var act = await Instrument(Key("sfs"));
        var actKey = await app.Db(db => db.Instruments.Where(i => i.Id == act).Select(i => i.StableKey).SingleAsync(Ct));
        var duty = await Obligation(act, Key("ob"));
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO tenant_obligation (id, applicability, applicability_reason, status_note, process, system, evidence_location, version, updated_at,
                compliance_status_id, first_line_owner_id, obligation_id, owner_team_id)
            VALUES ({0}, 'applies', '', '', '', '', '', 1, now(), (SELECT id FROM compliance_status WHERE key = 'gap'), {1}, {2}, (SELECT id FROM team WHERE key = 'compliance'))
            """, [Guid.CreateVersion7(), reader.Id, duty], Ct));

        var row = Assert.Single((await Get(reader, $"/api/v1/obligations?instrument={actKey}&applicability=applies&complianceStatus=gap&ownerTeam=compliance&owner={reader.Id}")).GetProperty("items").EnumerateArray());
        Assert.Equal("applies", row.GetProperty("applicability").GetString());
        Assert.Equal("gap", row.GetProperty("complianceStatus").GetProperty("key").GetString());
        Assert.Equal(reader.Id, row.GetProperty("firstLineOwner").GetProperty("id").GetGuid());
        Assert.Equal(0, (await Get(reader, $"/api/v1/obligations?instrument={actKey}&applicability=not_applicable")).GetProperty("total").GetInt32());

        var withheld = Assert.Single((await Get(libraryOnly, $"/api/v1/obligations?instrument={actKey}")).GetProperty("items").EnumerateArray());
        Assert.Equal("under_assessment", withheld.GetProperty("applicability").GetString());
        Assert.Equal(JsonValueKind.Null, withheld.GetProperty("complianceStatus").ValueKind);
        var refusedFilter = await Json(await libraryOnly.Client.GetAsync($"/api/v1/obligations?applicability=applies", Ct), HttpStatusCode.Forbidden);
        Assert.Equal("register.read", refusedFilter.GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task The_lists_refuse_what_they_cannot_answer()
    {
        var reader = await app.Person("reader");
        foreach (var list in new[] { "obligations", "instruments" })
        {
            var retired = await Json(await reader.Client.GetAsync($"/api/v1/{list}?outsideFootprint=true", Ct), HttpStatusCode.UnprocessableEntity);
            Assert.Equal("retired", Assert.Single(retired.GetProperty("errors").EnumerateArray()).GetProperty("code").GetString());
        }
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync("/api/v1/obligations?footprint=everywhere", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync("/api/v1/obligations?term=advice", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("unknown_key", await Code(await reader.Client.GetAsync("/api/v1/obligations?term=service_type:nothing", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("unknown_key", await Code(await reader.Client.GetAsync("/api/v1/obligations?tag=nothing", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync("/api/v1/obligations?limit=101", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_error", await Code(await reader.Client.GetAsync("/api/v1/instruments/not-a-uuid", Ct), HttpStatusCode.UnprocessableEntity));
        Assert.Equal(HttpStatusCode.OK, (await reader.Client.GetAsync("/api/v1/obligations?footprint=watched", Ct)).StatusCode);
    }

    [Fact]
    public async Task The_reference_reads_list_languages_and_authorities_in_key_order()
    {
        var reader = await app.Person("reader");
        var languages = (await Get(reader, "/api/v1/reference/languages")).EnumerateArray().ToList();
        var keys = languages.Select(l => l.GetProperty("key").GetString()!).ToList();
        Assert.Equal(keys.Order(StringComparer.Ordinal), keys);
        Assert.Contains("sv", keys);
        Assert.All(languages, l => Assert.Equal(JsonValueKind.Null, l.GetProperty("kind").ValueKind));
        Assert.Equal("Svenska", languages.Single(l => l.GetProperty("key").GetString() == "sv").GetProperty("label").GetString());

        var authorities = (await Get(reader, "/api/v1/authorities")).EnumerateArray().ToList();
        var authorityKeys = authorities.Select(a => a.GetProperty("key").GetString()!).ToList();
        Assert.Equal(authorityKeys.Order(StringComparer.Ordinal), authorityKeys);
        var fi = authorities.Single(a => a.GetProperty("key").GetString() == "fi");
        Assert.Equal("se", fi.GetProperty("jurisdiction").GetProperty("key").GetString());
        Assert.Equal("Finansinspektionen", fi.GetProperty("name").GetString());
    }

    // --- An agent access entry, read at the logic level (there is no machine sign-in in the test host) ---

    private async Task<Guid> AgentAccess(Guid createdBy)
    {
        var id = Guid.CreateVersion7();
        await app.Db(db => db.Database.ExecuteSqlRawAsync("""
            INSERT INTO agent_access (id, name, purpose, tenant_reach, active, created_at, version, created_by_id, owner_team_id)
            VALUES ({0}, 'Policy assistant', 'Answers what applies', false, true, now(), 1, {1}, (SELECT id FROM team WHERE key = 'compliance'))
            """, [id, createdBy], Ct));
        return id;
    }

    private static Caller Machine(Guid entry, params string[] more) => new()
    {
        Kind = CallerKind.Machine, MachineId = Guid.CreateVersion7(), AgentAccessId = entry, Label = "Policy assistant",
        Scopes = new HashSet<string>([Permissions.Scopes.LibraryRead, .. more]),
    };

    private static LibraryCore ConfinedCore(AsyncServiceScope scope, Guid entry) =>
        ActivatorUtilities.CreateInstance<LibraryCore>(scope.ServiceProvider, Machine(entry));

    private static ObligationLogic Confined(AsyncServiceScope scope, Guid entry)
    {
        var caller = Machine(entry);
        return ActivatorUtilities.CreateInstance<ObligationLogic>(scope.ServiceProvider, ActivatorUtilities.CreateInstance<LibraryCore>(scope.ServiceProvider, caller), caller);
    }

    private static ObligationFilters Filters(string? instrument = null, string? footprint = null, string[]? tenantTag = null) =>
        new(instrument, null, null, null, tenantTag, null, null, null, footprint, null, null, null, null, null);
}

/// <summary>Counts the SQL commands and batches a data source runs, from Npgsql's own log of each one.</summary>
internal sealed class CommandCount : ILoggerProvider, ILogger
{
    private int count;
    public int Count => Volatile.Read(ref count);

    public ILogger CreateLogger(string categoryName) => categoryName == "Npgsql.Command" ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    public bool IsEnabled(LogLevel logLevel) => true;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public void Dispose() { }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var message = formatter(state, exception);
        if (message.StartsWith("Command execution completed", StringComparison.Ordinal) || message.StartsWith("Batch execution completed", StringComparison.Ordinal))
            Interlocked.Increment(ref count);
    }
}

/// <summary>The stand-in embedder, counting the model calls it is asked for.</summary>
internal sealed class CountingEmbedder(IEmbedder inner) : IEmbedder
{
    private int calls;
    public int Calls => Volatile.Read(ref calls);
    public string Model => inner.Model;

    public Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, string taskType, CancellationToken ct)
    {
        Interlocked.Increment(ref calls);
        return inner.Embed(texts, taskType, ct);
    }
}
