using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Search;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ComplianceWatch.Tests;

/// <summary>Library rows for the search, home and collaboration tests, written through the seed door, and the index built over them.</summary>
internal static class Seeded
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>An obligation under a new act, with one summary version per (from, texts) and its English title.</summary>
    public static Task<Guid> Obligation(this TestApp app, string title, bool isPrivate = false, params (DateOnly From, (string Lang, string Text)[] Texts)[] versions) =>
        ObligationIn(app.AppUrl, title, isPrivate, versions);

    /// <summary>The same in the database at the URL.</summary>
    public static async Task<Guid> ObligationIn(string url, string title, bool isPrivate, params (DateOnly From, (string Lang, string Text)[] Texts)[] versions)
    {
        var instrument = Guid.CreateVersion7();
        var id = Guid.CreateVersion7();
        await Taxonomy.SqlIn(url, """
            INSERT INTO instrument (id, stable_key, short_name, official_ref, eli_uri, source_url, binding, in_force_from_precision, in_force_to_precision,
                implements_note, status, created_origin, verified_origin, created_at, authority_id, jurisdiction_id, level_id, regime_id, private)
            VALUES ($1, $2, 'FFFS 2017:11', 'FFFS 2017:11', '', 'https://example.test/act', true, 'day', '', '', 'active', 'seed', '', now(),
                (SELECT id FROM authority WHERE key = 'fi'), (SELECT id FROM jurisdiction WHERE key = 'se'), (SELECT id FROM instrument_level WHERE key = 'act'),
                (SELECT t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id WHERE d.key = 'regime' AND t.key = 'banking'), $3)
            """, "seed", instrument, Taxonomy.Unique("sfs"), isPrivate);
        await Taxonomy.SqlIn(url, """
            INSERT INTO obligation (id, stable_key, ref_label, product_scope, trigger_frequency, retention, sanction_exposure, status, created_origin, created_model,
                source_url, source_label, verified_origin, created_at, instrument_id, duty_type_id, private)
            VALUES ($1, $2, '4 kap. 2 §', '', '', '', '', 'active', 'seed', '', 'https://example.test/obligation', 'The act', '', now(), $3,
                (SELECT id FROM duty_type WHERE key = 'conduct'), $4)
            """, "seed", id, Taxonomy.Unique("ob"), instrument, isPrivate);
        await Taxonomy.SqlIn(url, "INSERT INTO obligation_title (id, text, is_original, is_machine, language_id, obligation_id) VALUES ($1, $2, true, false, 'en', $3)",
            "seed", Guid.CreateVersion7(), title, id);
        var number = 0;
        foreach (var (from, texts) in versions)
        {
            var version = Guid.CreateVersion7();
            await Taxonomy.SqlIn(url, """
                INSERT INTO obligation_version (id, version_number, effective_from, effective_from_precision, verified_origin, created_at, obligation_id)
                VALUES ($1, $2, $3, 'day', '', now(), $4)
                """, "seed", version, ++number, from, id);
            foreach (var (lang, text) in texts)
                await Taxonomy.SqlIn(url, "INSERT INTO obligation_summary (id, text, is_original, is_machine, language_id, version_id) VALUES ($1, $2, $3, false, $4, $5)",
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

/// <summary>The stand-in embedder, which a test can take down, slow, or ask what it was given.</summary>
internal sealed class TestEmbedder(IEmbedder inner) : IEmbedder
{
    public bool Down { get; set; }
    public TimeSpan Delay { get; set; }
    /// <summary>Runs on every call, before it answers.</summary>
    public Func<Task>? OnEmbed { get; set; }
    public List<string> Asked { get; } = [];
    public string Model => inner.Model;

    public async Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, string taskType, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("The embedding model is down.");
        await Task.Delay(Delay, ct);
        if (OnEmbed is not null) await OnEmbed();
        lock (Asked) Asked.AddRange(texts);
        return await inner.Embed(texts, taskType, ct);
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

    /// <summary>The person's client on another host over the same database.</summary>
    private static HttpClient On(WebApplicationFactory<Program> host, Person p)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, p.Id.ToString());
        return client;
    }

    /// <summary>A host whose embedder the test controls, in the shared database or in one of its own.</summary>
    private (WebApplicationFactory<Program> Host, TestEmbedder Embedder) WithEmbedder(string? database = null, TimeProvider? clock = null, params (string Key, string Value)[] settings)
    {
        var embedder = new TestEmbedder(new MockEmbedder(app.Services.GetRequiredService<Settings>()));
        return (app.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(settings.ToDictionary(x => x.Key, x => (string?)x.Value)));
            b.ConfigureTestServices(services =>
            {
                services.AddSingleton<IEmbedder>(embedder);
                if (clock is not null) services.AddSingleton(clock);
                if (database is null) return;
                var own = Database.DataSource($"postgres://cw_app:cw-app-dev-only@localhost:5432/{database}", iamAuth: false);
                services.AddSingleton(own);
                services.ConfigureDbContext<AppDb>(o => o.UseNpgsql(own, n => n.UseVector()));
            });
        }), embedder);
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
    public async Task The_stand_in_model_answers_from_the_passages_it_was_given_so_a_journey_sees_a_cited_answer()
    {
        var topic = Word();
        var obligation = await app.Obligation($"Banks must report each large exposure {topic}. They keep the working papers.");
        await app.Index(obligation);
        var asker = await app.Person("reader");

        var events = await Events(await asker.Client.PostAsJsonAsync("/api/v1/ask", new { question = $"must banks report each large exposure {topic}" }, Ct));
        var answer = events.Last(e => e.GetProperty("event").GetString() == "answer").GetProperty("answer");
        Assert.False(answer.GetProperty("noAnswer").GetBoolean());
        Assert.Equal("mock-llm", answer.GetProperty("model").GetString());
        Assert.Contains(answer.GetProperty("statements").EnumerateArray(), s => s.GetProperty("text").GetString() == $"Banks must report each large exposure {topic}.");
        Assert.Contains(answer.GetProperty("citations").EnumerateArray(), c => c.GetProperty("obligationId").GetGuid() == obligation);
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
        // A small limit, so the searches fall inside one minute of the limiter's clock however busy the machine is.
        using (var strict = app.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
            c.AddInMemoryCollection(new Dictionary<string, string?> { ["SEARCH_RATE_PER_USER_PER_MINUTE"] = "5" }))))
        {
            var limitedReader = On(strict, reader);
            for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.OK, (await limitedReader.PostAsJsonAsync("/api/v1/search", new { q = "kyc" }, Ct)).StatusCode);
            var limited = await limitedReader.PostAsJsonAsync("/api/v1/search", new { q = "kyc" }, Ct);
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.Equal("rate_limited", await limited.Code());
        }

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

    [Fact]
    public async Task SRC_S1_a_search_answers_by_keyword_when_the_embedder_is_down_or_slow()
    {
        var code = Word();
        var obligation = await app.Obligation($"Banks report large exposures {code}");
        await app.Index(obligation);
        var reader = await app.Person("reader");
        var (host, embedder) = WithEmbedder(settings: ("SEARCH_EMBED_DEADLINE_MS", "50"));
        using var _ = host;
        var client = On(host, reader);

        async Task<JsonElement> Found()
        {
            var response = await client.PostAsJsonAsync("/api/v1/search", new { q = code }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return Assert.Single((await response.Json()).GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetGuid() == obligation);
        }

        embedder.Down = true;
        Assert.Equal("keyword", (await Found()).GetProperty("matchKind").GetString());

        // A model that hangs has the search's deadline, not the request's patience.
        (embedder.Down, embedder.Delay) = (false, TimeSpan.FromSeconds(30));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("keyword", (await Found()).GetProperty("matchKind").GetString());
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"the search waited {watch.Elapsed} for the embedder");
        Assert.Empty(embedder.Asked);
    }

    [Fact]
    public async Task The_index_is_rebuilt_from_the_library_by_command_and_a_failed_embedding_is_left_to_the_sweep_which_asks_for_the_same_words_once()
    {
        var database = $"cw_test_{Guid.NewGuid():N}";
        var url = $"postgres://cw_app:cw-app-dev-only@localhost:5432/{database}";
        await TestApp.CreateDatabase(database);
        try
        {
            // One obligation whose English and Swedish chunks read alike, and one provision.
            var text = "Banks verify the identity of every customer";
            var obligation = await Seeded.ObligationIn(url, "Know your customer", false, (new DateOnly(2020, 1, 1), [("en", text), ("sv", text)]));
            var (provision, version) = (Guid.CreateVersion7(), Guid.CreateVersion7());
            await Taxonomy.SqlIn(url, """
                INSERT INTO provision (id, stable_key, ref_label, heading, path, sort_order, status, instrument_id, parent_id, kind_id)
                SELECT $1, 'prov-1', '4 kap. 2 §', 'Customer due diligence', '', 1, 'active', o.instrument_id, NULL, (SELECT id FROM provision_kind WHERE key = 'section')
                FROM obligation o WHERE o.id = $2
                """, "seed", provision, obligation);
            await Taxonomy.SqlIn(url, """
                INSERT INTO provision_version (id, version_number, effective_from, effective_from_precision, effective_to_precision, transitional_note, created_at, provision_id)
                VALUES ($1, 1, '2020-01-01', 'day', '', '', now(), $2)
                """, "seed", version, provision);
            await Taxonomy.SqlIn(url, "INSERT INTO provision_text (id, text, is_original, is_machine, language_id, version_id) VALUES ($1, 'A bank shall identify its customer.', true, false, 'en', $2)",
                "seed", Guid.CreateVersion7(), version);
            var (host, embedder) = WithEmbedder(database);
            await using var _ = host;

            var said = new StringWriter();
            Assert.Equal(0, await ReindexLibraryCommand.Run(host.Services, said, Ct));
            Assert.Equal("search index rebuilt: 3 written, 0 rewritten, 0 unchanged, 0 removed", said.ToString().Trim());
            said = new StringWriter();
            await ReindexLibraryCommand.Run(host.Services, said, Ct);
            Assert.Equal("search index rebuilt: 0 written, 0 rewritten, 3 unchanged, 0 removed", said.ToString().Trim());

            async Task<T> In<T>(Func<IServiceProvider, Task<T>> work)
            {
                await using var scope = host.Services.CreateAsyncScope();
                return await work(scope.ServiceProvider);
            }
            Task<int> Owed() => In(sp => sp.GetRequiredService<AppDb>().Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM search_chunk WHERE embedding IS NULL").SingleAsync(Ct));
            var audits = await In(sp => sp.GetRequiredService<AppDb>().AuditEvents.Where(a => a.Action == SearchIndex.Rebuilt).OrderBy(a => a.Created).ToListAsync(Ct));
            Assert.Equal(2, audits.Count);
            Assert.Equal(3, JsonElement.Parse(audits[0].After).GetProperty("created").GetInt32());
            Assert.DoesNotContain("customer", audits[0].After, StringComparison.OrdinalIgnoreCase);
            var rebuilt = await In(sp => sp.GetRequiredService<AppDb>().OutboxEvents.SingleAsync(o => o.AuditEventId == audits[0].Id, Ct));
            Assert.Equal(SearchIndex.Rebuilt, rebuilt.Topic);

            // The model is down: the delivery still succeeds, and the chunks stay owed.
            embedder.Down = true;
            await In(async sp => { await sp.GetServices<IOutboxHandler>().OfType<IndexHandler>().Single().Handle(rebuilt, Ct); return 0; });
            Assert.Equal(3, await Owed());

            // The sweep asks again. The two chunks that read alike cost one call's worth of text.
            embedder.Down = false;
            await In(async sp => { await sp.GetServices<IScheduledJob>().OfType<EmbedSweep>().Single().Run(Ct); return 0; });
            Assert.Equal(0, await Owed());
            Assert.Equal(2, embedder.Asked.Count);
            Assert.Single(embedder.Asked, t => t.Contains(text, StringComparison.Ordinal));
        }
        finally
        {
            await TestApp.DropDatabase(database);
        }
    }

    [Fact]
    public async Task The_embedding_sweep_stops_once_its_time_is_up_and_leaves_the_rest_to_its_next_run()
    {
        var database = $"cw_test_{Guid.NewGuid():N}";
        var url = $"postgres://cw_app:cw-app-dev-only@localhost:5432/{database}";
        await TestApp.CreateDatabase(database);
        try
        {
            for (var i = 0; i < 3; i++)
                await Seeded.ObligationIn(url, "Know your customer", false, (new DateOnly(2020, 1, 1), [("en", $"Banks verify customers {Word()}")]));
            var clock = new MovingClock();
            var (host, embedder) = WithEmbedder(database, clock, ("SEARCH_EMBED_BATCH_SIZE", "1"), ("SEARCH_EMBED_SWEEP_MAX_S", "60"));
            await using var _ = host;
            // Each call takes half a minute on the test's clock: two fit in the sweep's minute, the third waits.
            embedder.OnEmbed = () => { clock.Now += TimeSpan.FromSeconds(30); return Task.CompletedTask; };
            async Task<T> In<T>(Func<IServiceProvider, Task<T>> work)
            {
                await using var scope = host.Services.CreateAsyncScope();
                return await work(scope.ServiceProvider);
            }
            Task<int> Owed() => In(sp => sp.GetRequiredService<AppDb>().Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM search_chunk WHERE embedding IS NULL").SingleAsync(Ct));
            Task Sweep() => In(async sp => { await sp.GetServices<IScheduledJob>().OfType<EmbedSweep>().Single().Run(Ct); return 0; });
            await ReindexLibraryCommand.Run(host.Services, new StringWriter(), Ct);
            Assert.Equal(3, await Owed());

            await Sweep();
            Assert.Equal(1, await Owed());
            await Sweep();
            Assert.Equal(0, await Owed());
        }
        finally
        {
            await TestApp.DropDatabase(database);
        }
    }

    [Fact]
    public async Task The_embedding_sweep_waits_for_a_delivery_that_is_embedding_and_then_fills_the_backlog()
    {
        // Before, the sweep read a lock another embedder held as "nothing owed" and left the backlog for its
        // next interval; at the worker's start, a delivery and the sweep always meet.
        var database = $"cw_test_{Guid.NewGuid():N}";
        var url = $"postgres://cw_app:cw-app-dev-only@localhost:5432/{database}";
        await TestApp.CreateDatabase(database);
        try
        {
            for (var i = 0; i < 3; i++)
                await Seeded.ObligationIn(url, "Know your customer", false, (new DateOnly(2020, 1, 1), [("en", $"Banks verify customers {Word()}")]));
            var (host, _) = WithEmbedder(database, new MovingClock(), ("SEARCH_EMBED_BATCH_SIZE", "1"));
            await using var _ = host;
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            Task<int> Owed() => db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM search_chunk WHERE embedding IS NULL").SingleAsync(Ct);
            await ReindexLibraryCommand.Run(host.Services, new StringWriter(), Ct);

            await using var delivery = new Npgsql.NpgsqlConnection(new Npgsql.NpgsqlConnectionStringBuilder { Host = "localhost", Port = 5432, Database = database, Username = "cw_app", Password = "cw-app-dev-only" }.ConnectionString);
            await delivery.OpenAsync(Ct);
            await using (var hold = new Npgsql.NpgsqlCommand("SELECT pg_advisory_lock(hashtext('search.embed'))", delivery)) await hold.ExecuteNonQueryAsync(Ct);
            await using var sweepScope = host.Services.CreateAsyncScope();
            var sweep = sweepScope.ServiceProvider.GetServices<IScheduledJob>().OfType<EmbedSweep>().Single().Run(Ct);
            await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);
            Assert.False(sweep.IsCompleted, "the sweep gave up while a delivery held the lock");
            Assert.Equal(3, await Owed());

            await using (var release = new Npgsql.NpgsqlCommand("SELECT pg_advisory_unlock(hashtext('search.embed'))", delivery)) await release.ExecuteNonQueryAsync(Ct);
            await sweep.WaitAsync(TimeSpan.FromSeconds(30), Ct);
            Assert.Equal(0, await Owed());
        }
        finally
        {
            await TestApp.DropDatabase(database);
        }
    }

    [Fact]
    public async Task SRC_S1_a_rebuild_commits_each_piece_so_what_it_wrote_is_neither_held_nor_lost_while_it_goes_on()
    {
        var database = $"cw_test_{Guid.NewGuid():N}";
        var url = $"postgres://cw_app:cw-app-dev-only@localhost:5432/{database}";
        await TestApp.CreateDatabase(database);
        try
        {
            await Seeded.ObligationIn(url, "Know your customer", false, (new DateOnly(2020, 1, 1), [("en", "Banks verify the identity of every customer")]));
            // A withdrawn change that still has a chunk: the rebuild removes it, after the obligations.
            var change = Guid.CreateVersion7();
            await Taxonomy.SqlIn(url, "INSERT INTO regulatory_change (id, stable_key, title, change_type_suggested, authority_label, published_precision, summary, so_what_draft, " +
                "key_date_precision, key_date_label, recurrence_rule, source_label, source_url, status, origin, model, first_seen_at, change_type_id) " +
                "VALUES ($1, $2, 'A withdrawn change', true, 'FI', 'day', '', '', 'day', '', '', 'FI', 'https://www.fi.se/', 'withdrawn', 'manual', '', now(), (SELECT id FROM change_type WHERE key = 'proposal'))",
                "watch", change, Taxonomy.Unique("chg"));
            await Taxonomy.SqlIn(url, "INSERT INTO search_chunk (id, source_type, source_id, lang, title, body, hierarchy_path, metadata, embedding_model, embedding_version) " +
                "VALUES ($1, 'change', $2, 'en', 'A withdrawn change', '', '', '{}', '', '')", "index", Guid.CreateVersion7(), change);
            var (host, _) = WithEmbedder(database);
            await using var _ = host;

            // Another transaction holds the change's chunk, as an approval moving the same record would, so the rebuild waits there.
            await using var holder = new NpgsqlConnection(Database.ToConnectionString(url));
            await holder.OpenAsync(Ct);
            var holding = await holder.BeginTransactionAsync(Ct);
            await using (var hold = new NpgsqlCommand("SELECT id FROM search_chunk WHERE source_type = 'change' FOR UPDATE", holder, holding))
                await hold.ExecuteNonQueryAsync(Ct);
            var rebuild = ReindexLibraryCommand.Run(host.Services, new StringWriter(), Ct);
            bool written;
            try
            {
                // What the rebuild wrote before it reached the held row is committed, and anyone can read it now.
                await using var reader = new NpgsqlConnection(Database.ToConnectionString(url));
                await reader.OpenAsync(Ct);
                var waited = System.Diagnostics.Stopwatch.StartNew();
                do
                {
                    await using var count = new NpgsqlCommand("SELECT count(*) FROM search_chunk WHERE source_type = 'obligation_version'", reader);
                    written = (long)(await count.ExecuteScalarAsync(Ct))! > 0;
                    if (!written) await Task.Delay(100, Ct);
                }
                while (!written && waited.Elapsed < TimeSpan.FromSeconds(10));
                Assert.False(rebuild.IsCompleted);
            }
            finally
            {
                await holding.CommitAsync(Ct);
            }
            Assert.True(written, "the obligation's chunks were not committed while the rebuild went on");
            Assert.Equal(0, await rebuild);
            async Task<T> In<T>(Func<AppDb, Task<T>> work)
            {
                await using var scope = host.Services.CreateAsyncScope();
                return await work(scope.ServiceProvider.GetRequiredService<AppDb>());
            }
            Assert.False(await In(db => db.SearchChunks.AnyAsync(c => c.SourceType == "change", Ct)));
            var audit = await In(db => db.AuditEvents.SingleAsync(a => a.Action == SearchIndex.Rebuilt, Ct));
            Assert.Equal((1, 1), (JsonElement.Parse(audit.After).GetProperty("created").GetInt32(), JsonElement.Parse(audit.After).GetProperty("deleted").GetInt32()));
        }
        finally
        {
            await TestApp.DropDatabase(database);
        }
    }

    [Fact]
    public async Task SRC_S1_owed_chunks_are_not_locked_while_the_model_embeds_them_and_a_text_changed_meanwhile_stays_owed()
    {
        var database = $"cw_test_{Guid.NewGuid():N}";
        var url = $"postgres://cw_app:cw-app-dev-only@localhost:5432/{database}";
        await TestApp.CreateDatabase(database);
        try
        {
            await Seeded.ObligationIn(url, "Know your customer", false, (new DateOnly(2020, 1, 1), [("en", "Banks verify the identity of every customer"), ("sv", "Bankerna kontrollerar kunderna")]));
            var (host, embedder) = WithEmbedder(database);
            await using var _ = host;
            await ReindexLibraryCommand.Run(host.Services, new StringWriter(), Ct);
            var lockedDuringCall = true;
            embedder.OnEmbed = async () =>
            {
                // An approval rewriting an owed chunk while the model answers: it does not wait, and the Swedish text changes.
                await using var other = new NpgsqlConnection(Database.ToConnectionString(url));
                await other.OpenAsync(Ct);
                await using var tx = await other.BeginTransactionAsync(Ct);
                await using (var door = new NpgsqlCommand("SELECT set_config('cw.library_door', 'index', true)", other, tx)) await door.ExecuteNonQueryAsync(Ct);
                await using var rewrite = new NpgsqlCommand("SET LOCAL lock_timeout = '1s'; UPDATE search_chunk SET body = 'Bankerna kontrollerar varje kund' WHERE lang = 'sv'", other, tx);
                try
                {
                    await rewrite.ExecuteNonQueryAsync(Ct);
                    await tx.CommitAsync(Ct);
                    lockedDuringCall = false;
                }
                catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.LockNotAvailable)
                {
                    lockedDuringCall = true;
                }
            };
            await using (var scope = host.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<SearchIndex>().EmbedBatch(Ct);
            embedder.OnEmbed = null;

            Assert.False(lockedDuringCall, "the owed chunks were locked while the model answered");
            await using var verify = host.Services.CreateAsyncScope();
            var owed = await verify.ServiceProvider.GetRequiredService<AppDb>().SearchChunks.Where(c => c.Embedding == null).Select(c => c.Lang).ToListAsync(Ct);
            // The vector made from the old Swedish words is not stored on the new ones; the English one is.
            Assert.Equal(["sv"], owed);
        }
        finally
        {
            await TestApp.DropDatabase(database);
        }
    }

    [Fact]
    public async Task SRC_S3_an_approval_moves_the_index_with_the_library_in_one_transaction()
    {
        var code = Word();
        var obligation = await app.Obligation($"Banks verify customers {Word()}");
        await app.Index(obligation);
        var officer = await app.Person("compliance_officer");
        var editor = await app.Person("library_editor");
        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var filed = await officer.Post("/api/v1/proposals", new
        {
            kind = "new_obligation_version", title = "Sharpen the duty", targetType = "obligation", targetId = obligation,
            payload = new { summaries = new Dictionary<string, string> { ["en"] = $"Banks verify customers and keep the records {code}" }, originalLanguage = "en", effectiveFrom = today },
            fieldSources = new Dictionary<string, string> { ["summaries.en"] = "https://example.test/act#4-2", ["effectiveFrom"] = "https://example.test/act" },
            sourceLabel = "The act as amended",
        });
        Assert.Equal(HttpStatusCode.Created, filed.StatusCode);
        await editor.StepUp();
        Assert.Equal(HttpStatusCode.OK, (await editor.Post($"/api/v1/proposals/{(await filed.Json()).GetProperty("id").GetGuid()}/approve", new { })).StatusCode);

        // No worker runs here: the new version is found by its words as soon as the approval answers.
        var hit = await Hit(await app.Person("reader"), obligation, new { q = code });
        Assert.Equal(2, hit?.GetProperty("versionNo").GetInt32());
    }

    [Fact]
    public async Task A_door_opened_inside_another_puts_the_first_back()
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        Task<string> Open() => db.Database.SqlQuery<string>($"SELECT coalesce(current_setting('cw.library_door', true), '') AS \"Value\"").SingleAsync(Ct);
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT set_config('cw.library_door', 'proposal', true)", Ct);
        Assert.Equal("index", await Door.Through(db, "index", Open, Ct));
        Assert.Equal("proposal", await Open());
    }

    [Fact]
    public async Task A_call_to_the_embedding_model_that_hangs_ends_as_a_timeout_and_a_cancelled_caller_stays_cancelled()
    {
        static async Task<int> Hangs(CancellationToken stop)
        {
            await Task.Delay(Timeout.Infinite, stop);
            return 0;
        }
        Assert.Equal(7, await GeminiEmbedder.Within(5000, _ => Task.FromResult(7), Ct));
        await Assert.ThrowsAsync<TimeoutException>(() => GeminiEmbedder.Within(50, Hangs, Ct));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var call = GeminiEmbedder.Within(60_000, Hangs, caller.Token);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }
}
