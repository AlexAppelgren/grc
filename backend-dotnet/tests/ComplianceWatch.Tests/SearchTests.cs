using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Search;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Db;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ComplianceWatch.Tests;

/// <summary>Library rows for the search, home and collaboration tests, written through the seed door, and the index built over them.</summary>
internal static class Seeded
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>An obligation under a new act, with one summary version per (from, texts) and its English title.</summary>
    public static async Task<Guid> Obligation(this TestApp app, string title, bool isPrivate = false, params (DateOnly From, (string Lang, string Text)[] Texts)[] versions)
    {
        var instrument = Guid.CreateVersion7();
        var id = Guid.CreateVersion7();
        await app.Sql("""
            INSERT INTO instrument (id, stable_key, short_name, official_ref, eli_uri, source_url, binding, in_force_from_precision, in_force_to_precision,
                implements_note, status, created_origin, verified_origin, created_at, authority_id, jurisdiction_id, level_id, regime_id, private)
            VALUES ($1, $2, 'FFFS 2017:11', 'FFFS 2017:11', '', 'https://example.test/act', true, 'day', '', '', 'active', 'seed', '', now(),
                (SELECT id FROM authority WHERE key = 'fi'), (SELECT id FROM jurisdiction WHERE key = 'se'), (SELECT id FROM instrument_level WHERE key = 'act'),
                (SELECT t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id WHERE d.key = 'regime' AND t.key = 'banking'), $3)
            """, "seed", instrument, Taxonomy.Unique("sfs"), isPrivate);
        await app.Sql("""
            INSERT INTO obligation (id, stable_key, ref_label, product_scope, trigger_frequency, retention, sanction_exposure, status, created_origin, created_model,
                source_url, source_label, verified_origin, created_at, instrument_id, duty_type_id, private)
            VALUES ($1, $2, '4 kap. 2 §', '', '', '', '', 'active', 'seed', '', 'https://example.test/obligation', 'The act', '', now(), $3,
                (SELECT id FROM duty_type WHERE key = 'conduct'), $4)
            """, "seed", id, Taxonomy.Unique("ob"), instrument, isPrivate);
        await app.Sql("INSERT INTO obligation_title (id, text, is_original, is_machine, language_id, obligation_id) VALUES ($1, $2, true, false, 'en', $3)",
            "seed", Guid.CreateVersion7(), title, id);
        var number = 0;
        foreach (var (from, texts) in versions)
        {
            var version = Guid.CreateVersion7();
            await app.Sql("""
                INSERT INTO obligation_version (id, version_number, effective_from, effective_from_precision, verified_origin, created_at, obligation_id)
                VALUES ($1, $2, $3, 'day', '', now(), $4)
                """, "seed", version, ++number, from, id);
            foreach (var (lang, text) in texts)
                await app.Sql("INSERT INTO obligation_summary (id, text, is_original, is_machine, language_id, version_id) VALUES ($1, $2, $3, false, $4, $5)",
                    "seed", Guid.CreateVersion7(), text, lang == "en", lang, version);
        }
        return id;
    }

    public static Task<Guid> Obligation(this TestApp app, string summary) =>
        app.Obligation("Know your customer", false, (new DateOnly(2020, 1, 1), [("en", summary)]));

    /// <summary>Chunks the obligation as the obligation.version_applied handler does and embeds the backlog as the sweep does.</summary>
    public static async Task Index(this TestApp app, Guid obligation)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var index = scope.ServiceProvider.GetRequiredService<SearchIndex>();
        await db.InTransaction(() => index.ReindexObligations([obligation], Ct), Ct);
        while (await index.EmbedBatch(Ct) > 0) { }
    }

    /// <summary>A register entry for the obligation, owned by the person, with its next review on the day.</summary>
    public static async Task<Guid> Entry(this TestApp app, Guid obligation, Guid owner, DateOnly? nextReview = null)
    {
        var id = Guid.CreateVersion7();
        await app.Sql("""
            INSERT INTO tenant_obligation (id, applicability, applicability_reason, status_note, process, system, evidence_location, version, updated_at,
                compliance_status_id, first_line_owner_id, obligation_id, next_review_date)
            VALUES ($1, 'applies', '', '', '', '', '', 1, now(), (SELECT id FROM compliance_status WHERE key = 'gap'), $2, $3, $4)
            """, null, id, owner, obligation, nextReview);
        return id;
    }

    /// <summary>A role holding only the named permissions, for the refusal tests.</summary>
    public static async Task<string> Role(this TestApp app, params string[] permissions)
    {
        var key = Taxonomy.Unique("role");
        await app.Sql("INSERT INTO tenant_role (id, key, usage_note, sort_order, active, is_system, is_default, created, permissions) VALUES ($1, $2, '', 99, true, false, false, now(), $3)",
            null, Guid.CreateVersion7(), key, permissions);
        return key;
    }
}

/// <summary>A model that answers with fixed text, so an answer's citations can be asserted.</summary>
internal sealed class ScriptedLlm(string text) : ILlm
{
    public Task<LlmResult> Generate(LlmRequest request, CancellationToken ct) => Task.FromResult(new LlmResult(text, "scripted", 0, 0));

    public async IAsyncEnumerable<string> Stream(LlmRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var piece in text.Split(' ')) { await Task.Yield(); yield return piece + " "; }
    }
}

/// <summary>SRC scenarios of backend/apps/search/app.md, on the SEB edition.</summary>
public sealed class SearchTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Word() => "w" + Guid.NewGuid().ToString("N")[..10];

    private static Task<HttpResponseMessage> Search(Person p, object body) => p.Client.PostAsJsonAsync("/api/v1/search", body, Ct);

    private static async Task<JsonElement?> Hit(Person p, Guid obligation, object body)
    {
        var page = await (await Search(p, body)).Json();
        return page.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("id").GetGuid() == obligation).Select(i => (JsonElement?)i).FirstOrDefault();
    }

    private static async Task<List<JsonElement>> Events(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(e => JsonElement.Parse(e["data: ".Length..])).ToList();
    }

    [Fact]
    public async Task SRC_S1_an_identifier_is_won_by_keyword_and_a_concept_by_vector()
    {
        var code = Word();
        var words = $"banks verify the identity of every customer before onboarding {Word()}";
        var obligation = await app.Obligation($"{words} under rule {code}");
        await app.Index(obligation);
        var reader = await app.Person("reader");

        var byCode = await Hit(reader, obligation, new { q = code });
        Assert.Equal("keyword", byCode?.GetProperty("matchKind").GetString());
        Assert.Equal("obligation", byCode?.GetProperty("type").GetString());

        var byConcept = await Hit(reader, obligation, new { q = $"{words} {Word()}" });
        Assert.Equal("concept", byConcept?.GetProperty("matchKind").GetString());
    }

    [Fact]
    public async Task SRC_S2_chunks_are_indexed_per_language_with_its_text_search_configuration()
    {
        var swedish = Word();
        var obligation = await app.Obligation("Know your customer", false,
            (new DateOnly(2020, 1, 1), [("en", $"Banks verify customers {Word()}"), ("sv", $"Bankerna kontrollerar kunderna {swedish}")]));
        await app.Index(obligation);
        var langs = await app.Db(db => db.Database.SqlQuery<string>($"""
            SELECT c.lang AS "Value" FROM search_chunk c JOIN obligation_version v ON v.id = c.source_id WHERE v.obligation_id = {obligation} ORDER BY c.lang
            """).ToListAsync(Ct));
        Assert.Equal(["en", "sv"], langs);
        Assert.Equal(1, await app.Db(db => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM search_chunk c JOIN obligation_version v ON v.id = c.source_id
            WHERE v.obligation_id = {obligation} AND c.tsv @@ to_tsquery('swedish', 'kontrollera')
            """).SingleAsync(Ct)));
        var reader = await app.Person("reader");
        Assert.NotNull(await Hit(reader, obligation, new { q = swedish, lang = "sv" }));
        Assert.Equal("unknown_key", await (await Search(reader, new { q = swedish, lang = "xx" })).Code());
    }

    [Fact]
    public async Task SRC_S3_as_of_picks_the_version_and_an_unknown_filter_term_is_refused()
    {
        var old = Word();
        var future = Word();
        var obligation = await app.Obligation("Know your customer", false,
            (new DateOnly(2020, 1, 1), [("en", $"Banks keep records {old}")]),
            (new DateOnly(2099, 1, 1), [("en", $"Banks keep records longer {future}")]));
        await app.Index(obligation);
        var reader = await app.Person("reader");

        Assert.Equal(1, (await Hit(reader, obligation, new { q = old }))?.GetProperty("versionNo").GetInt32());
        Assert.Null(await Hit(reader, obligation, new { q = future }));
        var then = await Hit(reader, obligation, new { q = future, asOf = "2099-06-01" });
        Assert.Equal(2, then?.GetProperty("versionNo").GetInt32());
        Assert.Equal("2099-01-01", then?.GetProperty("validFrom").GetString());

        var unknown = await Search(reader, new { q = old, filters = new { term = new[] { "nope:nothing" } } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
    }

    [Fact]
    public async Task SRC_S4_an_answer_cites_every_statement_logs_the_call_and_is_rated_by_its_asker_only()
    {
        var topic = Word();
        var obligation = await app.Obligation($"Banks must verify the identity of each customer {topic}");
        await app.Index(obligation);
        var asker = await app.Person("reader");
        using var scripted = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<ILlm>(new ScriptedLlm("Banks must verify each customer [1]. They keep the records."))));
        var client = scripted.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, asker.Id.ToString());

        var question = $"must banks verify the identity of each customer {topic}";
        var events = await Events(await client.PostAsJsonAsync("/api/v1/ask", new { question }, Ct));
        Assert.Equal(["start", "statement", "answer"], events.Select(e => e.GetProperty("event").GetString()));
        var answer = events[^1].GetProperty("answer");
        Assert.False(answer.GetProperty("noAnswer").GetBoolean());
        Assert.True(answer.GetProperty("aiGenerated").GetBoolean());
        var statement = Assert.Single(answer.GetProperty("statements").EnumerateArray());
        Assert.Equal("Banks must verify each customer.", statement.GetProperty("text").GetString());
        Assert.Equal(obligation, answer.GetProperty("citations")[0].GetProperty("obligationId").GetGuid());

        var id = answer.GetProperty("id").GetGuid();
        var logged = await app.Db(db => db.AiGenerations.SingleAsync(g => g.Id == id, Ct));
        Assert.Equal("answer", logged.Purpose);
        Assert.Equal(asker.Id, logged.AskerId);
        Assert.Equal("draft", logged.Status);
        Assert.DoesNotContain(topic, logged.PromptHash, StringComparison.Ordinal);

        var other = await app.Person("reader");
        Assert.Equal(HttpStatusCode.NotFound, (await other.Post($"/api/v1/answers/{id}/feedback", new { feedback = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await asker.Post($"/api/v1/answers/{id}/feedback", new { feedback = "helpful", note = $"secret {topic}" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await asker.Post($"/api/v1/answers/{id}/feedback", new { feedback = "helpful", note = $"secret {topic}" })).StatusCode);
        var audits = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == id && a.Action == "answer.rated").ToListAsync(Ct));
        var audit = Assert.Single(audits);
        Assert.DoesNotContain(topic, audit.After + audit.Summary, StringComparison.Ordinal);
        Assert.Equal("helpful", (await app.Db(db => db.AiGenerations.SingleAsync(g => g.Id == id, Ct))).Feedback);
    }

    [Fact]
    public async Task SRC_S5_a_question_without_support_returns_no_answer_without_a_model_call()
    {
        var reader = await app.Person("reader");
        var events = await Events(await reader.Post("/api/v1/ask", new { question = $"{Word()} {Word()}" }));
        Assert.Equal(["start", "answer"], events.Select(e => e.GetProperty("event").GetString()));
        var answer = events[^1].GetProperty("answer");
        Assert.True(answer.GetProperty("noAnswer").GetBoolean());
        Assert.Equal("", answer.GetProperty("model").GetString());
        var id = answer.GetProperty("id").GetGuid();
        Assert.False(await app.Db(db => db.AiGenerations.AnyAsync(g => g.Id == id, Ct)));
    }

    [Fact]
    public async Task SRC_S6_with_AI_switched_off_Ask_is_refused_and_search_reads_keywords_only()
    {
        var code = Word();
        var obligation = await app.Obligation($"Banks report large exposures {code}");
        await app.Index(obligation);
        var reader = await app.Person("reader");
        await app.Sql("UPDATE organisation SET ai_enabled = false");
        try
        {
            var ask = await reader.Post("/api/v1/ask", new { question = "What must banks report?" });
            Assert.Equal(HttpStatusCode.Forbidden, ask.StatusCode);
            Assert.Equal("feature_off", await ask.Code());
            Assert.Equal("keyword", (await Hit(reader, obligation, new { q = code }))?.GetProperty("matchKind").GetString());
        }
        finally
        {
            await app.Sql("UPDATE organisation SET ai_enabled = true");
        }
    }

    [Fact]
    public async Task SRC_S8_the_evaluation_set_is_kept_by_library_editors_with_an_audit_row()
    {
        var editor = await app.Person("library_editor");
        var key = $"q-{Guid.NewGuid():N}"[..30];
        var created = await editor.Post("/api/v1/eval/questions", new { key, lang = "en", question = $"Which rule covers onboarding {Word()}?", matchKind = "keyword", expected = new[] { "ob-1" } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Json();
        Assert.False(body.GetProperty("inGate").GetBoolean());
        var id = body.GetProperty("id").GetGuid();
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.SubjectId == id, Ct));
        Assert.Equal("eval_question.created", audit.Action);
        Assert.DoesNotContain("onboarding", audit.After, StringComparison.Ordinal);

        var again = await editor.Post("/api/v1/eval/questions", new { key, lang = "en", question = "Again?", matchKind = "keyword" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("duplicate_key", await again.Code());
        Assert.Equal("unknown_key", await (await editor.Post("/api/v1/eval/questions", new { key = key + "x", lang = "xx", question = "Q?", matchKind = "both" })).Code());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await editor.Post("/api/v1/eval/questions", new { key = "Bad Key", lang = "en", question = "Q?", matchKind = "both" })).StatusCode);

        Assert.Contains((await editor.Get("/api/v1/eval/questions?limit=100")).GetProperty("items").EnumerateArray(), q => q.GetProperty("key").GetString() == key);
        Assert.Equal(0, (await editor.Get("/api/v1/eval/runs")).GetProperty("total").GetInt32());
        var baseline = await editor.Get("/api/v1/eval/baseline");
        Assert.False(baseline.GetProperty("recorded").GetBoolean());
        Assert.Equal(JsonValueKind.Null, baseline.GetProperty("recallAt10").ValueKind);

        var reader = await app.Person("reader");
        var refused = await reader.Client.GetAsync("/api/v1/eval/questions", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("eval.manage", (await refused.Json()).GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task SRC_S9_search_is_rate_limited_per_person_and_refused_without_search_use()
    {
        var reader = await app.Person("reader");
        for (var i = 0; i < 60; i++) Assert.Equal(HttpStatusCode.OK, (await Search(reader, new { q = "kyc" })).StatusCode);
        var limited = await Search(reader, new { q = "kyc" });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", await limited.Code());

        var nobody = await app.Person();
        var refused = await Search(nobody, new { q = "kyc" });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await nobody.Post("/api/v1/ask", new { question = "kyc?" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Search(await app.Person("reader"), new { q = new string('x', 501) })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Post("/api/v1/search/similar", new { text = "kyc" })).StatusCode);
    }

    [Fact]
    public async Task SRC_S11_only_the_shared_library_is_indexed_and_a_private_record_never_is()
    {
        var code = Word();
        var mine = await app.Obligation("Our own rule", true, (new DateOnly(2020, 1, 1), [("en", $"Our own rule {code}")]));
        await app.Index(mine);
        Assert.Equal(0, await app.Db(db => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM search_chunk c JOIN obligation_version v ON v.id = c.source_id WHERE v.obligation_id = {mine}
            """).SingleAsync(Ct)));
        Assert.Null(await Hit(await app.Person("reader"), mine, new { q = code }));
    }

    [Fact]
    public async Task The_index_is_written_only_through_its_door()
    {
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => app.Sql("""
            INSERT INTO search_chunk (id, source_type, source_id, title, body, hierarchy_path, metadata, embedding_model, embedding_version, lang, private)
            VALUES (gen_random_uuid(), 'obligation_version', gen_random_uuid(), 't', 'b', '', '{}', '', '', 'en', false)
            """));
        Assert.Contains("library", refused.Message, StringComparison.OrdinalIgnoreCase);
    }
}
