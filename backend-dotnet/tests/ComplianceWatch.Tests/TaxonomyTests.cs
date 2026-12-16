using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ComplianceWatch.Modules.Taxonomy;
using ComplianceWatch.Platform.Db;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Tests;

/// <summary>Shared arrangements for the taxonomy tests: raw rows through a library door, and reading answers.</summary>
internal static class Taxonomy
{
    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Runs one statement as the app role, with the named library door open when it writes a library table.</summary>
    public static Task Sql(this TestApp app, string sql, string? door = null, params object?[] args) => SqlIn(app.AppUrl, sql, door, args);

    /// <summary>The same in the database at the URL, for a test that works in a database of its own.</summary>
    public static async Task SqlIn(string url, string sql, string? door = null, params object?[] args)
    {
        await using var connection = new NpgsqlConnection(Database.ToConnectionString(url));
        await connection.OpenAsync(Ct);
        await using var tx = await connection.BeginTransactionAsync(Ct);
        if (door is not null)
        {
            await using var open = new NpgsqlCommand("SELECT set_config('cw.library_door', $1, true)", connection, tx) { Parameters = { new() { Value = door } } };
            await open.ExecuteNonQueryAsync(Ct);
        }
        await using var command = new NpgsqlCommand(sql, connection, tx);
        foreach (var arg in args) command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        await command.ExecuteNonQueryAsync(Ct);
        await tx.CommitAsync(Ct);
    }

    public static async Task<JsonElement> Json(this HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Ct);

    public static async Task<string?> Code(this HttpResponseMessage response) => (await response.Json()).GetProperty("code").GetString();

    public static Task<HttpResponseMessage> Post(this Person p, string url, object? body = null, int? ifMatch = null) => p.Send(HttpMethod.Post, url, body, ifMatch);

    public static async Task<HttpResponseMessage> Send(this Person p, HttpMethod method, string url, object? body = null, int? ifMatch = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body ?? new { }) };
        return await p.Client.SendAsync(ifMatch is int v ? request.WithIfMatch(v) : request, Ct);
    }

    public static async Task<JsonElement> Get(this Person p, string url)
    {
        var response = await p.Client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Json();
    }

    public static string Unique(string stem) => $"{stem}_{Guid.NewGuid().ToString("N")[..8]}";

    /// <summary>A new change in the watch feed, written through the watch door the way the feed writes it.</summary>
    public static async Task<Guid> Change(this TestApp app)
    {
        var id = Guid.CreateVersion7();
        await app.Sql(
            "INSERT INTO regulatory_change (id, stable_key, title, change_type_suggested, authority_label, published_precision, summary, so_what_draft, " +
            "key_date_precision, key_date_label, recurrence_rule, source_label, source_url, status, origin, model, first_seen_at, change_type_id) " +
            "VALUES ($1, $2, 'A test change', true, 'FI', 'day', '', '', 'day', '', '', 'FI', 'https://www.fi.se/', 'new', 'manual', '', now(), (SELECT id FROM change_type WHERE key = 'proposal'))",
            "watch", id, Unique("chg"));
        return id;
    }

    /// <summary>Settles any request left waiting, so the one-pending rule does not tie tests together.</summary>
    public static Task SettlePending(this TestApp app) => app.Sql("UPDATE footprint_change_request SET status = 'withdrawn' WHERE status = 'pending'");
}

/// <summary>VOC-S1 to VOC-S14, FP-S1 to FP-S21 and TAG scenarios of backend/apps/taxonomy/app.md, on the SEB edition.</summary>
public sealed class TaxonomyTests(TestApp app)
{
    private static CancellationToken Ct => Taxonomy.Ct;

    private static object Labels(string en) => new Dictionary<string, string> { ["en"] = en };

    [Fact]
    public async Task VOC_S1_the_lists_include_the_feedback_vocabularies_managed_by_the_organisation()
    {
        var reader = await app.Person("reader");
        var lists = await reader.Get("/api/v1/vocab");
        var names = lists.GetProperty("items").EnumerateArray().ToDictionary(l => l.GetProperty("list").GetString()!);
        Assert.True(names.ContainsKey("feedback_category"));
        Assert.True(names.ContainsKey("feedback_status"));
        Assert.Equal(lists.GetProperty("total").GetInt32(), names.Count);
        var statuses = await reader.Get("/api/v1/vocab/feedback_status");
        Assert.Contains(statuses.GetProperty("items").EnumerateArray(), s => s.GetProperty("key").GetString() == "planned" && s.GetProperty("kind").GetString() == "open");
        Assert.Equal(HttpStatusCode.NotFound, (await reader.Client.GetAsync("/api/v1/vocab/no_such_list", Ct)).StatusCode);
    }

    [Fact]
    public async Task VOC_S2_TEN_S17_an_admin_adds_an_own_value_and_a_library_value_becomes_a_proposal()
    {
        var admin = await app.Person("admin");
        var key = Taxonomy.Unique("tag");
        var created = await admin.Post("/api/v1/vocab/tenant_tag", new { key, labels = Labels($"Board pack {key}"), usageNote = "For the board." });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var row = await created.Json();
        Assert.Equal(key, row.GetProperty("key").GetString());
        Assert.Equal(1, row.GetProperty("version").GetInt32());
        Assert.Equal(0, row.GetProperty("usageCount").GetInt32());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "vocabulary.created" && a.SubjectTitle.Contains(key) && a.ActorId == admin.Id, Ct)));
        // TEN-S17: the getting-started checklist follows it.
        var steps = (await admin.Get("/api/v1/tenant")).GetProperty("onboarding").GetProperty("steps").EnumerateArray();
        Assert.True(steps.Single(s => s.GetProperty("key").GetString() == "vocabularies").GetProperty("done").GetBoolean());

        var sub = await admin.Post("/api/v1/vocab/case_sub_status", new { labels = Labels($"Waiting on legal {key}"), kind = "assessing" });
        Assert.Equal(HttpStatusCode.Created, sub.StatusCode);
        Assert.Equal("assessing", (await sub.Json()).GetProperty("kind").GetString());

        var officer = await app.Person("compliance_officer");
        var before = await app.Db(db => db.ChangeTypes.CountAsync(Ct));
        var proposed = await officer.Post("/api/v1/vocab/change_type", new { key = Taxonomy.Unique("ct"), kind = "pre_adoption", labels = Labels($"Consultation {key}") });
        Assert.Equal(HttpStatusCode.Accepted, proposed.StatusCode);
        var proposal = (await proposed.Json()).GetProperty("proposal");
        Assert.Equal("open", proposal.GetProperty("status").GetString());
        var proposalId = proposal.GetProperty("id").GetGuid();
        Assert.Equal(officer.Id, await app.Db(db => db.Proposals.Where(p => p.Id == proposalId).Select(p => p.ProposedByUserId).SingleAsync(Ct)));
        Assert.Equal(before, await app.Db(db => db.ChangeTypes.CountAsync(Ct)));

        var reader = await app.Person("reader");
        var denied = await reader.Post("/api/v1/vocab/tenant_tag", new { labels = Labels("Not mine to add") });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("vocab.manage", (await denied.Json()).GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task VOC_S3_a_relabel_needs_the_current_version_and_reorder_is_audited()
    {
        var admin = await app.Person("admin");
        var a = Taxonomy.Unique("effort");
        var b = Taxonomy.Unique("effort");
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/effort_size", new { key = a, labels = Labels($"Tiny effort {a}") })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/effort_size", new { key = b, labels = Labels($"Huge effort {b}"), force = true })).StatusCode);

        var patched = await admin.Send(HttpMethod.Patch, $"/api/v1/vocab/effort_size/{a}", new { labels = new Dictionary<string, string> { ["sv"] = "Liten" } }, ifMatch: 1);
        Assert.Equal(HttpStatusCode.OK, patched.StatusCode);
        var row = await patched.Json();
        Assert.Equal(2, row.GetProperty("version").GetInt32());
        Assert.Equal("Liten", row.GetProperty("labels").GetProperty("sv").GetString());

        var stale = await admin.Send(HttpMethod.Patch, $"/api/v1/vocab/effort_size/{a}", new { usageNote = "Late." }, ifMatch: 1);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("stale_write", await stale.Code());

        var reordered = await admin.Post("/api/v1/vocab/effort_size/reorder", new { keys = new[] { b, a } });
        Assert.Equal(HttpStatusCode.OK, reordered.StatusCode);
        var keys = (await reordered.Json()).GetProperty("items").EnumerateArray().Select(r => r.GetProperty("key").GetString()).ToList();
        Assert.True(keys.IndexOf(b) < keys.IndexOf(a));
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "vocabulary.reordered" && e.ActorId == admin.Id, Ct)));
    }

    [Fact]
    public async Task VOC_S4_a_value_in_use_retires_only_when_confirmed_and_comes_back_on_restore()
    {
        var admin = await app.Person("admin");
        var key = Taxonomy.Unique("cat");
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/feedback_category", new { key, labels = Labels($"Praise {key}") })).StatusCode);
        var sender = await app.Person("reader");
        Assert.Equal(HttpStatusCode.Created, (await sender.Post("/api/v1/feedback", new { categoryKey = key, title = "Lovely", description = "Kind words.", appVersion = "1" })).StatusCode);

        var refused = await admin.Post($"/api/v1/vocab/feedback_category/{key}/retire", new { });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Json();
        Assert.Equal("in_use", problem.GetProperty("code").GetString());
        Assert.Equal(1, problem.GetProperty("usageCount").GetInt32());

        var retired = await admin.Post($"/api/v1/vocab/feedback_category/{key}/retire", new { confirm = true });
        Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
        Assert.True((await retired.Json()).GetProperty("retired").GetBoolean());
        var active = await admin.Get("/api/v1/vocab/feedback_category");
        Assert.DoesNotContain(active.GetProperty("items").EnumerateArray(), r => r.GetProperty("key").GetString() == key);
        var all = await admin.Get("/api/v1/vocab/feedback_category?includeRetired=true");
        Assert.Contains(all.GetProperty("items").EnumerateArray(), r => r.GetProperty("key").GetString() == key && !r.GetProperty("active").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await sender.Post("/api/v1/feedback", new { categoryKey = key, title = "Again", description = "Kind words.", appVersion = "1" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.Post($"/api/v1/vocab/feedback_category/{key}/restore")).StatusCode);
        var again = await admin.Post($"/api/v1/vocab/feedback_category/{key}/restore");
        Assert.Equal("invalid_transition", await again.Code());
    }

    [Fact]
    public async Task VOC_S5_a_merge_previews_on_a_dry_run_and_moves_every_record_when_committed()
    {
        var admin = await app.Person("admin");
        var from = Taxonomy.Unique("dup");
        var into = Taxonomy.Unique("keep");
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/feedback_category", new { key = from, labels = Labels($"Speed {from}") })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/feedback_category", new { key = into, labels = Labels($"Performance {into}") })).StatusCode);
        var sender = await app.Person("reader");
        var sent = await (await sender.Post("/api/v1/feedback", new { categoryKey = from, title = "Slow", description = "Kind words.", appVersion = "1" })).Json();
        var feedbackId = sent.GetProperty("id").GetGuid();

        var preview = await admin.Post($"/api/v1/vocab/feedback_category/{from}/merge?dryRun=true", new { into });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewed = await preview.Json();
        Assert.True(previewed.GetProperty("dryRun").GetBoolean());
        Assert.Equal(1, previewed.GetProperty("repointed").GetInt32());
        Assert.False(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "vocabulary.merged" && e.SubjectTitle.Contains(from), Ct)));

        var merged = await admin.Post($"/api/v1/vocab/feedback_category/{from}/merge", new { into });
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        Assert.False((await merged.Json()).GetProperty("dryRun").GetBoolean());
        var feedback = await app.Db(db => db.Feedbacks.Where(f => f.Id == feedbackId).Select(f => new { f.Category.Key, f.Version }).SingleAsync(Ct));
        Assert.Equal(into, feedback.Key);
        Assert.Equal(2, feedback.Version);
        Assert.False(await app.Db(db => db.FeedbackCategories.Where(c => c.Key == from).Select(c => c.Active).SingleAsync(Ct)));
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "vocabulary.merged" && e.ActorId == admin.Id, Ct)));

        var self = await admin.Post($"/api/v1/vocab/feedback_category/{into}/merge", new { into });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, self.StatusCode);
    }

    [Fact]
    public async Task VOC_S6_a_member_suggests_a_value_and_an_admin_adds_or_declines_it()
    {
        var reader = await app.Person("reader");
        var key = Taxonomy.Unique("sug");
        var suggested = await reader.Post("/api/v1/vocab/tenant_tag/suggest", new { key, labels = Labels($"Outsourcing register {key}") });
        Assert.Equal(HttpStatusCode.Created, suggested.StatusCode);
        Assert.Equal("pending", (await suggested.Json()).GetProperty("status").GetString());

        var admin = await app.Person("admin");
        var pending = await admin.Get("/api/v1/vocab/tenant_tag/suggestions");
        Assert.Contains(pending.GetProperty("items").EnumerateArray(), s => s.GetProperty("key").GetString() == key);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Client.GetAsync("/api/v1/vocab/tenant_tag/suggestions", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/tenant_tag", new { key, labels = Labels($"Outsourcing register {key}") })).StatusCode);
        Assert.Equal("accepted", await app.Db(db => db.VocabularySuggestions.Where(s => s.Key == key).Select(s => s.Status).SingleAsync(Ct)));

        var other = Taxonomy.Unique("sug");
        var second = await (await reader.Post("/api/v1/vocab/tenant_tag/suggest", new { key = other, labels = Labels($"Sanctions screening {other}") })).Json();
        var id = second.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await admin.Post($"/api/v1/vocab/tenant_tag/suggestions/{id}/decline")).StatusCode);
        Assert.Equal("invalid_transition", await (await admin.Post($"/api/v1/vocab/tenant_tag/suggestions/{id}/decline")).Code());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "vocabulary.suggestion_declined" && e.SubjectId == id, Ct)));
    }

    [Fact]
    public async Task VOC_S7_a_near_match_asks_for_force_and_a_taken_key_is_refused_with_candidates()
    {
        var admin = await app.Person("admin");
        var key = Taxonomy.Unique("ict");
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/tenant_tag", new { key, labels = Labels($"ICT third party risk {key}") })).StatusCode);

        var near = await admin.Post("/api/v1/vocab/tenant_tag", new { key = key + "_x", labels = Labels($"ICT third-party risk {key}") });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, near.StatusCode);
        var problem = await near.Json();
        Assert.Equal("near_duplicate", problem.GetProperty("code").GetString());
        Assert.Contains(problem.GetProperty("candidates").EnumerateArray(), c => c.GetProperty("key").GetString() == key);
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/tenant_tag", new { key = key + "_x", labels = Labels($"ICT third-party risk {key}"), force = true })).StatusCode);

        var taken = await admin.Post("/api/v1/vocab/tenant_tag", new { key, labels = Labels("Something else entirely") });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("duplicate_key", await taken.Code());
        var language = await admin.Post("/api/v1/vocab/tenant_tag", new { labels = new Dictionary<string, string> { ["xx"] = "Unknown tongue" } });
        Assert.Equal("unknown_key", await language.Code());
    }

    [Fact]
    public async Task VOC_S8_the_last_value_of_a_category_never_retires()
    {
        var admin = await app.Person("admin");
        var refused = await admin.Post("/api/v1/vocab/gap_status/closed/retire", new { confirm = true });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains(await refused.Code(), new[] { "category_empty", "system_row" });
        var key = Taxonomy.Unique("cs");
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/case_sub_status", new { key, kind = "implementing", labels = Labels($"Testing controls {key}") })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.Post($"/api/v1/vocab/case_sub_status/{key}/retire")).StatusCode);
    }

    [Fact]
    public async Task VOC_S9_a_list_with_categories_needs_a_kind_and_keeps_its_own_columns()
    {
        var admin = await app.Person("admin");
        var key = Taxonomy.Unique("risk");
        var noKind = await admin.Post("/api/v1/vocab/feedback_status", new { key, labels = Labels($"Parked {key}") });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noKind.StatusCode);
        var badKind = await admin.Post("/api/v1/vocab/feedback_status", new { key, kind = "sideways", labels = Labels($"Parked {key}") });
        Assert.Equal("unknown_key", await badKind.Code());
        var parked = await admin.Post("/api/v1/vocab/feedback_status", new { key, kind = "open", labels = Labels($"Parked {key}") });
        Assert.Equal(HttpStatusCode.Created, parked.StatusCode);

        var rating = await admin.Post("/api/v1/vocab/risk_rating", new { key, kind = "high", labels = Labels($"Severe {key}"), extra = new { ordinal = 7 } });
        Assert.Equal(HttpStatusCode.Created, rating.StatusCode);
        Assert.Equal(7, (await rating.Json()).GetProperty("extra").GetProperty("ordinal").GetInt32());
        var detail = await admin.Get($"/api/v1/vocab/risk_rating/{key}");
        Assert.Equal("en", detail.GetProperty("originalLanguage").GetString());
    }

    [Fact]
    public async Task VOC_S11_library_lists_and_terms_change_only_through_proposals()
    {
        var officer = await app.Person("compliance_officer");
        var before = await officer.Get("/api/v1/vocab/change_type/adopted");
        var relabel = await officer.Send(HttpMethod.Patch, "/api/v1/vocab/change_type/adopted", new { labels = Labels("Adopted act") });
        Assert.Equal(HttpStatusCode.Accepted, relabel.StatusCode);
        var proposalId = (await relabel.Json()).GetProperty("proposal").GetProperty("id").GetGuid();
        Assert.Equal(before.GetProperty("label").GetString(), (await officer.Get("/api/v1/vocab/change_type/adopted")).GetProperty("label").GetString());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "proposal.created" && e.SubjectId == proposalId, Ct)));

        var reader = await app.Person("reader");
        var denied = await reader.Send(HttpMethod.Patch, "/api/v1/vocab/change_type/adopted", new { labels = Labels("No") });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("proposals.create", (await denied.Json()).GetProperty("requiredPermission").GetString());
        var admin = await app.Person("admin");
        var reorder = await officer.Post("/api/v1/vocab/change_type/reorder", new { keys = new[] { "adopted" } });
        Assert.Equal(HttpStatusCode.Forbidden, reorder.StatusCode);
        Assert.Equal("library_vocab.manage", (await reorder.Json()).GetProperty("requiredPermission").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Post("/api/v1/vocab/change_type", new { labels = Labels("Admins hold no proposal right") })).StatusCode);

        Assert.Equal("validation_error", await (await officer.Post("/api/v1/vocab/jurisdiction", new { key = "xx", labels = Labels("Atlantis") })).Code());
        var mirrored = await officer.Post("/api/v1/taxonomy/terms", new { dimension = "jurisdiction", key = "xx", labels = Labels("Atlantis") });
        Assert.Equal("jurisdiction_term_mirrored", await mirrored.Code());
        var term = await officer.Post("/api/v1/taxonomy/terms", new { dimension = "service_type", key = Taxonomy.Unique("svc"), labels = Labels("Robo advice") });
        Assert.Equal(HttpStatusCode.Accepted, term.StatusCode);

        var terms = await reader.Get("/api/v1/taxonomy/terms?dimension=jurisdiction");
        Assert.All(terms.GetProperty("items").EnumerateArray(), t => Assert.True(t.GetProperty("mirrored").GetBoolean()));
        var jurisdictions = await reader.Get("/api/v1/reference/jurisdictions");
        Assert.Contains(jurisdictions.EnumerateArray(), j => j.GetProperty("key").GetString() == "se" && j.GetProperty("parentKey").GetString() == "eu");
    }

    [Fact]
    public async Task VOC_S11_a_library_editor_approves_a_new_flag_its_new_label_and_its_merge()
    {
        // A flag has no kind and a person's approval names no agent: both are written as null. The
        // relabel and the merge read the row under a lock and raise its version.
        var officer = await app.Person("compliance_officer");
        var editor = await app.Person("library_editor");
        var key = Taxonomy.Unique("flag");
        var proposed = await officer.Post("/api/v1/vocab/flag", new { key, labels = Labels($"Client money {key}") });
        Assert.Equal(HttpStatusCode.Accepted, proposed.StatusCode);
        var create = (await proposed.Json()).GetProperty("proposal").GetProperty("id").GetGuid();
        await editor.StepUp();
        Assert.Equal(HttpStatusCode.OK, (await editor.Post($"/api/v1/proposals/{create}/approve", new { note = "" })).StatusCode);
        var row = await officer.Get($"/api/v1/vocab/flag/{key}");
        Assert.Equal($"Client money {key}", row.GetProperty("label").GetString());

        var relabelled = await officer.Send(HttpMethod.Patch, $"/api/v1/vocab/flag/{key}", new { labels = Labels($"Segregated client money {key}") });
        Assert.Equal(HttpStatusCode.Accepted, relabelled.StatusCode);
        var relabel = (await relabelled.Json()).GetProperty("proposal").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await editor.Post($"/api/v1/proposals/{relabel}/approve", new { note = "" })).StatusCode);
        Assert.Equal($"Segregated client money {key}", (await officer.Get($"/api/v1/vocab/flag/{key}")).GetProperty("label").GetString());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "vocabulary.created" && e.SubjectTitle == $"flag:{key}", Ct)));

        var into = Taxonomy.Unique("flag");
        var second = await officer.Post("/api/v1/vocab/flag", new { key = into, labels = Labels($"Advice {into}") });
        var createSecond = (await second.Json()).GetProperty("proposal").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await editor.Post($"/api/v1/proposals/{createSecond}/approve", new { note = "" })).StatusCode);
        var merged = await officer.Post($"/api/v1/vocab/flag/{key}/merge", new { into });
        Assert.Equal(HttpStatusCode.Accepted, merged.StatusCode);
        var merge = (await merged.Json()).GetProperty("proposal").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await editor.Post($"/api/v1/proposals/{merge}/approve", new { note = "" })).StatusCode);
        Assert.False((await officer.Get($"/api/v1/vocab/flag/{key}")).GetProperty("active").GetBoolean());
        Assert.True((await officer.Get($"/api/v1/vocab/flag/{into}")).GetProperty("active").GetBoolean());
    }

    [Fact]
    public async Task TEN_S8_a_team_added_without_an_address_or_a_department_is_saved()
    {
        var admin = await app.Person("admin");
        var key = Taxonomy.Unique("team");
        var created = await admin.Post("/api/v1/vocab/team", new { key, labels = Labels($"Sanctions screening {key}") });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var extra = (await created.Json()).GetProperty("extra");
        Assert.Equal("", extra.GetProperty("email").GetString());
        Assert.Equal(JsonValueKind.Null, extra.GetProperty("orgUnitId").ValueKind);
    }

    [Fact]
    public async Task ADM_S18_an_approved_relabel_of_a_library_list_value_is_applied()
    {
        // The apply reads the row it relabels; that read was refused before it reached the database,
        // so every approved relabel of a library list answered 500.
        var officer = await app.Person("compliance_officer");
        var editor = await app.Person("library_editor");
        await editor.StepUp();
        async Task Approve(HttpResponseMessage proposed)
        {
            Assert.Equal(HttpStatusCode.Accepted, proposed.StatusCode);
            var id = (await proposed.Json()).GetProperty("proposal").GetProperty("id").GetGuid();
            Assert.Equal(HttpStatusCode.OK, (await editor.Post($"/api/v1/proposals/{id}/approve", new { })).StatusCode);
        }

        var key = Taxonomy.Unique("duty");
        await Approve(await officer.Post("/api/v1/vocab/duty_type", new { key, labels = Labels($"Report {key}") }));
        await Approve(await officer.Send(HttpMethod.Patch, $"/api/v1/vocab/duty_type/{key}", new { labels = Labels($"File {key}") }));
        Assert.Equal($"File {key}", (await officer.Get($"/api/v1/vocab/duty_type/{key}")).GetProperty("label").GetString());
    }

    [Fact]
    public async Task VOC_S12_bulk_tagging_previews_then_tags_with_one_audit_row()
    {
        var admin = await app.Person("admin");
        var tag = Taxonomy.Unique("bulk");
        Assert.Equal(HttpStatusCode.Created, (await admin.Post("/api/v1/vocab/tenant_tag", new { key = tag, labels = Labels($"Quarter close {tag}") })).StatusCode);
        var one = await app.Change();
        var two = await app.Change();
        Assert.Equal(HttpStatusCode.OK, (await admin.Post("/api/v1/taggings", new { tagKey = tag, subjectType = "change", subjectId = one })).StatusCode);

        var body = new { tagKey = tag, subjectType = "change", subjectIds = new[] { one, two, Guid.NewGuid() } };
        var preview = await (await admin.Post("/api/v1/taggings/batch?dryRun=true", body)).Json();
        Assert.Equal(1, preview.GetProperty("gained").GetProperty("count").GetInt32());
        Assert.Equal(1, preview.GetProperty("alreadyTagged").GetProperty("count").GetInt32());
        Assert.Equal(1, preview.GetProperty("skipped").GetProperty("count").GetInt32());
        Assert.Equal(1, await app.Db(db => db.Taggings.CountAsync(t => t.Tag.Key == tag, Ct)));

        Assert.Equal(HttpStatusCode.OK, (await admin.Post("/api/v1/taggings/batch", body)).StatusCode);
        Assert.Equal(2, await app.Db(db => db.Taggings.CountAsync(t => t.Tag.Key == tag, Ct)));
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(e => e.Action == "taggings.batch_added" && e.ActorId == admin.Id, Ct)));

        var removed = await admin.Post("/api/v1/taggings/remove", new { tagKey = tag, subjectType = "change", subjectId = one });
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        // A tag on a change is filed under the change's own record kind, so it reads in that change's history.
        Assert.Equal(["taggings.added", "taggings.removed"], await app.Db(db => db.AuditEvents
            .Where(e => e.SubjectType == "regulatory_change" && e.SubjectId == one && e.Action.StartsWith("taggings.")).OrderBy(e => e.Id).Select(e => e.Action).ToListAsync(Ct)));
        Assert.Equal("unsupported_subject", await (await admin.Post("/api/v1/taggings", new { tagKey = tag, subjectType = "gap", subjectId = one })).Code());
        var many = new { tagKey = tag, subjectType = "change", subjectIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray() };
        Assert.Equal("too_many_records", await (await admin.Post("/api/v1/taggings/batch", many)).Code());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await app.Person("reader")).Post("/api/v1/taggings", new { tagKey = tag, subjectType = "change", subjectId = two })).StatusCode);
    }

    [Fact]
    public async Task VOC_S14_a_system_value_relabels_but_never_retires()
    {
        var admin = await app.Person("admin");
        var current = await admin.Get("/api/v1/vocab/dismissal_reason/duplicate");
        var retire = await admin.Post("/api/v1/vocab/dismissal_reason/duplicate/retire", new { confirm = true });
        Assert.Equal("system_row", await retire.Code());
        var relabel = await admin.Send(HttpMethod.Patch, "/api/v1/vocab/dismissal_reason/duplicate", new { labels = Labels(current.GetProperty("label").GetString()!) },
            current.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, relabel.StatusCode);
    }

    [Fact]
    public void FP_S1_a_record_is_in_scope_when_every_restricting_dimension_it_names_overlaps()
    {
        static Dictionary<string, HashSet<string>> Of(params (string Dimension, string[] Keys)[] lines) => lines.ToDictionary(l => l.Dimension, l => l.Keys.ToHashSet());
        var restricting = (new HashSet<string> { "jurisdiction", "regime", "standard" }, new HashSet<string> { "standard" });
        var footprint = Of(("jurisdiction", ["se", "eu"]), ("regime", []));
        Assert.True(FootprintLogic.InFootprint(Of(("jurisdiction", ["se"])), footprint, restricting));
        Assert.False(FootprintLogic.InFootprint(Of(("jurisdiction", ["de"])), footprint, restricting));
        Assert.True(FootprintLogic.InFootprint(Of(("regime", ["banking"])), footprint, restricting));
        Assert.True(FootprintLogic.InFootprint(Of(("theme", ["esg"])), footprint, restricting));
        Assert.False(FootprintLogic.InFootprint(Of(("standard", ["iso27001"])), footprint, restricting));
        Assert.True(FootprintLogic.InFootprint(Of(("standard", ["iso27001"])), Of(("standard", ["iso27001"])), restricting));
        Assert.True(FootprintLogic.IsPublicHttps("https://www.fi.se/sv/"));
        Assert.False(FootprintLogic.IsPublicHttps("http://www.fi.se/"));
        Assert.False(FootprintLogic.IsPublicHttps("https://localhost/x"));
        Assert.False(FootprintLogic.IsPublicHttps("https://10.0.0.1/x"));
    }

    [Fact]
    public async Task FP_S2_a_scope_change_needs_a_second_person_with_a_step_up()
    {
        await app.SettlePending();
        var officer = await app.Person("compliance_officer");
        var body = new { adds = new[] { new { dimension = "jurisdiction", key = "se" }, new { dimension = "regime", key = "banking" } } };

        var dry = await officer.Post("/api/v1/tenant/footprint/requests?dryRun=true", body);
        Assert.Equal(HttpStatusCode.OK, dry.StatusCode);
        Assert.True((await dry.Json()).GetProperty("dryRun").GetBoolean());
        Assert.Equal(0, await app.Db(db => db.FootprintChangeRequests.CountAsync(r => r.Status == "pending", Ct)));

        var created = await officer.Post("/api/v1/tenant/footprint/requests", body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var request = await created.Json();
        var id = request.GetProperty("id").GetGuid();
        Assert.Equal("pending", request.GetProperty("status").GetString());
        Assert.Equal(2, request.GetProperty("adds").GetArrayLength());
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "footprint.change_requested" && e.SubjectId == id, Ct)));

        var second = await officer.Post("/api/v1/tenant/footprint/requests", new { adds = new[] { new { dimension = "jurisdiction", key = "dk" } } });
        Assert.Equal("request_pending", await second.Code());

        await officer.StepUp();
        var own = await officer.Post($"/api/v1/tenant/footprint/requests/{id}/approve");
        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);
        Assert.Equal("four_eyes_violation", await own.Code());

        var approver = await app.Person("approver");
        var noStepUp = await approver.Post($"/api/v1/tenant/footprint/requests/{id}/approve");
        Assert.Equal(HttpStatusCode.Forbidden, noStepUp.StatusCode);
        Assert.Equal("step_up_required", await noStepUp.Code());

        var stepUp = await approver.StepUp();
        Assert.Equal("stale_write", await (await approver.Post($"/api/v1/tenant/footprint/requests/{id}/approve", null, ifMatch: 7)).Code());
        var approved = await approver.Post($"/api/v1/tenant/footprint/requests/{id}/approve", new { note = "Agreed at the board." }, ifMatch: 1);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var decided = await approved.Json();
        Assert.Equal("approved", decided.GetProperty("status").GetString());
        Assert.Equal(2, decided.GetProperty("version").GetInt32());

        var se = await app.Db(db => db.TaxonomyTerms.Where(t => t.Key == "se" && t.Dimension.Key == "jurisdiction").Select(t => t.Id).SingleAsync(Ct));
        Assert.True(await app.Db(db => db.FootprintTerms.AnyAsync(f => f.TermId == se, Ct)));
        Assert.True(await app.Db(db => db.FootprintHistories.AnyAsync(h => h.TermId == se && h.RequestId == id && h.StepUpEventId == stepUp, Ct)));
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "footprint.term_added" && e.StepUpEventId == stepUp, Ct)));
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "footprint.change_approved" && e.SubjectId == id, Ct)));
        Assert.Equal("invalid_transition", await (await approver.Post($"/api/v1/tenant/footprint/requests/{id}/approve")).Code());

        var view = await officer.Get("/api/v1/tenant/footprint");
        Assert.Contains(view.GetProperty("markets").EnumerateArray(),
            m => m.GetProperty("jurisdiction").GetProperty("key").GetString() == "se" && m.GetProperty("level").GetString() == "operating");
        var page = await officer.Get("/api/v1/tenant/footprint/requests");
        Assert.Contains(page.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task FP_S3_the_requester_neither_approves_nor_rejects_their_own_request_and_may_withdraw_it()
    {
        await app.SettlePending();
        var officer = await app.Person("compliance_officer");
        var body = new { adds = new[] { new { dimension = "jurisdiction", key = "no" } } };
        var first = (await (await officer.Post("/api/v1/tenant/footprint/requests", body)).Json()).GetProperty("id").GetGuid();
        var other = await app.Person("compliance_officer");
        Assert.Equal(HttpStatusCode.Forbidden, (await other.Post($"/api/v1/tenant/footprint/requests/{first}/withdraw")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await officer.Post($"/api/v1/tenant/footprint/requests/{first}/withdraw")).StatusCode);
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "footprint.change_withdrawn" && e.SubjectId == first, Ct)));

        var second = (await (await officer.Post("/api/v1/tenant/footprint/requests", body)).Json()).GetProperty("id").GetGuid();
        await officer.StepUp();
        var own = await officer.Post($"/api/v1/tenant/footprint/requests/{second}/approve");
        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);
        Assert.Equal("four_eyes_violation", await own.Code());
        // The check constraint refuses the row on its own, whatever the code above it does.
        var constraint = await Assert.ThrowsAsync<PostgresException>(() => app.Sql(
            "UPDATE footprint_change_request SET status = 'approved', decided_by_id = requested_by_id, decided_at = now() WHERE id = $1", null, second));
        Assert.Equal("footprint_change_request_four_eyes", constraint.ConstraintName);
        Assert.Equal("pending", await app.Db(db => db.FootprintChangeRequests.Where(r => r.Id == second).Select(r => r.Status).SingleAsync(Ct)));
        Assert.Equal("four_eyes_violation", await (await officer.Post($"/api/v1/tenant/footprint/requests/{second}/reject")).Code());
        var approver = await app.Person("approver");
        var rejected = await approver.Post($"/api/v1/tenant/footprint/requests/{second}/reject", new { note = "Not yet." });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal("rejected", (await rejected.Json()).GetProperty("status").GetString());
        var no = await app.Db(db => db.TaxonomyTerms.Where(t => t.Key == "no" && t.Dimension.Key == "jurisdiction").Select(t => t.Id).SingleAsync(Ct));
        Assert.False(await app.Db(db => db.FootprintTerms.AnyAsync(f => f.TermId == no, Ct)));
        Assert.Equal(HttpStatusCode.NotFound, (await approver.Post($"/api/v1/tenant/footprint/requests/{Guid.NewGuid()}/reject")).StatusCode);
        Assert.Equal("unknown_key", await (await officer.Post("/api/v1/tenant/footprint/requests", new { adds = new[] { new { dimension = "regime", key = "nothing" } } })).Code());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await officer.Post("/api/v1/tenant/footprint/requests", new { })).StatusCode);
    }

    [Fact]
    public async Task FP_S10_a_country_is_watched_without_approval()
    {
        var officer = await app.Person("compliance_officer");
        Assert.Equal(HttpStatusCode.OK, (await officer.Post("/api/v1/tenant/footprint/watching", new { jurisdiction = "lt" })).StatusCode);
        Assert.Equal("already_watching", await (await officer.Post("/api/v1/tenant/footprint/watching", new { jurisdiction = "lt" })).Code());
        Assert.Equal("not_a_country", await (await officer.Post("/api/v1/tenant/footprint/watching", new { jurisdiction = "eu" })).Code());
        Assert.Equal("unknown_key", await (await officer.Post("/api/v1/tenant/footprint/watching", new { jurisdiction = "atlantis" })).Code());
        var view = await officer.Get("/api/v1/tenant/footprint");
        Assert.Contains(view.GetProperty("markets").EnumerateArray(),
            m => m.GetProperty("jurisdiction").GetProperty("key").GetString() == "lt" && m.GetProperty("level").GetString() == "watching");
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "markets.watch_added" && e.ActorId == officer.Id, Ct)));

        Assert.Equal(HttpStatusCode.OK, (await officer.Post("/api/v1/tenant/footprint/watching/remove", new { jurisdiction = "lt" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await officer.Post("/api/v1/tenant/footprint/watching/remove", new { jurisdiction = "lt" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await app.Person("approver")).Post("/api/v1/tenant/footprint/watching", new { jurisdiction = "lv" })).StatusCode);
    }

    [Fact]
    public async Task FP_S18_a_regulation_the_library_lacks_comes_in_as_a_scope_item()
    {
        await app.SettlePending();
        var officer = await app.Person("compliance_officer");
        var name = Taxonomy.Unique("Local rule");
        object Item(string url) => new { scopeItemAdds = new[] { new { name, jurisdiction = "se", regimeTerm = "banking", sourceUrl = url, officialReference = "FFFS 2026:1" } } };
        Assert.Equal("source_not_public", await (await officer.Post("/api/v1/tenant/footprint/requests", Item("http://www.fi.se/rule"))).Code());
        Assert.Equal("source_not_public", await (await officer.Post("/api/v1/tenant/footprint/requests", Item("https://127.0.0.1/rule"))).Code());

        var created = await (await officer.Post("/api/v1/tenant/footprint/requests", Item("https://www.fi.se/rule"))).Json();
        var item = created.GetProperty("scopeItemAdds")[0];
        Assert.Equal("requested", item.GetProperty("status").GetString());
        var approver = await app.Person("approver");
        await approver.StepUp();
        var approved = await (await approver.Post($"/api/v1/tenant/footprint/requests/{created.GetProperty("id").GetGuid()}/approve")).Json();
        var inScope = approved.GetProperty("scopeItemAdds")[0];
        Assert.Equal("in_scope", inScope.GetProperty("status").GetString());
        Assert.Equal("waiting_for_agent", inScope.GetProperty("research").GetString());
        var itemId = inScope.GetProperty("id").GetGuid();
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "scope_item.added" && e.SubjectId == itemId, Ct)));

        var removal = await (await officer.Post("/api/v1/tenant/footprint/requests", new { scopeItemRemoves = new[] { inScope.GetProperty("key").GetString() } })).Json();
        var rejected = await approver.Post($"/api/v1/tenant/footprint/requests/{removal.GetProperty("id").GetGuid()}/reject");
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.Equal("in_scope", await app.Db(db => db.ScopeItems.Where(s => s.Id == itemId).Select(s => s.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task FP_S21_a_legal_entity_narrows_its_own_scope_through_the_same_approval()
    {
        await app.SettlePending();
        var unit = Guid.CreateVersion7();
        await app.Sql("INSERT INTO org_unit (id, kind, name, org_number, lei, country_code, active, version, entity_term_id) " +
                      "VALUES ($1, 'legal_entity', 'Test Bank AB', '556000-0001', '', 'SE', true, 1, (SELECT t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id WHERE d.key = 'legal_entity' AND t.key = 'bank'))",
            null, unit);
        var officer = await app.Person("compliance_officer");
        Assert.Equal("not_a_legal_entity", await (await officer.Post("/api/v1/tenant/footprint/requests",
            new { entityExclusions = new[] { new { orgUnitId = Guid.NewGuid(), dimension = "regime", key = "banking" } } })).Code());
        Assert.Equal("dimension_not_narrowable", await (await officer.Post("/api/v1/tenant/footprint/requests",
            new { entityExclusions = new[] { new { orgUnitId = unit, dimension = "jurisdiction", key = "se" } } })).Code());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await officer.Post("/api/v1/tenant/footprint/requests",
            new { entityInclusions = new[] { new { orgUnitId = unit, dimension = "regime", key = "banking" } } })).StatusCode);

        var created = await (await officer.Post("/api/v1/tenant/footprint/requests",
            new { entityExclusions = new[] { new { orgUnitId = unit, dimension = "regime", key = "banking" } } })).Json();
        Assert.Equal("Test Bank AB", created.GetProperty("entityExclusions")[0].GetProperty("orgUnit").GetProperty("name").GetString());
        var approver = await app.Person("admin");
        await approver.StepUp();
        Assert.Equal(HttpStatusCode.OK, (await approver.Post($"/api/v1/tenant/footprint/requests/{created.GetProperty("id").GetGuid()}/approve")).StatusCode);
        Assert.True(await app.Db(db => db.EntityScopeExclusions.AnyAsync(e => e.OrgUnitId == unit, Ct)));
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(e => e.Action == "footprint.entity_term_excluded" && e.SubjectId == unit, Ct)));
        Assert.True(await app.Db(db => db.FootprintHistories.AnyAsync(h => h.OrgUnitId == unit, Ct)));
    }

    [Fact]
    public async Task FP_S20_register_facts_suggest_terms_and_change_nothing()
    {
        var unit = Guid.CreateVersion7();
        await app.Sql("INSERT INTO org_unit (id, kind, name, org_number, lei, country_code, active, version) VALUES ($1, 'legal_entity', 'Register Bank AB', '556000-0002', '', 'SE', true, 1)", null, unit);
        const string facts = """
            {"name": "Register Bank AB", "registrationNumber": "556000-0002", "lei": "", "mainBusiness": "Bankaktiebolag", "otherBusinesses": [],
             "licences": [{"text": "Bankrörelse", "grantedOn": "2001-01-01"}],
             "branches": [{"name": "Filial Danmark", "countryName": "Danmark", "jurisdiction": "dk"}], "branchesRead": true, "listed": true}
            """;
        await app.Sql("INSERT INTO register_entry (id, facts, source_url, read_at, changed_at, version, org_unit_id, authority_id) " +
                      "VALUES (gen_random_uuid(), $1::jsonb, 'https://www.fi.se/', now(), now(), 1, $2, (SELECT id FROM authority WHERE key = 'fi'))", null, facts, unit);
        var officer = await app.Person("compliance_officer");
        var before = await app.Db(db => db.FootprintChangeRequests.CountAsync(Ct));
        var suggestions = await officer.Get("/api/v1/tenant/footprint/suggestions");
        Assert.Contains(suggestions.GetProperty("adds").EnumerateArray(), l => l.GetProperty("term").GetProperty("key").GetString() == "dk");
        Assert.NotEqual(JsonValueKind.Null, suggestions.GetProperty("readAt").ValueKind);
        Assert.Equal(before, await app.Db(db => db.FootprintChangeRequests.CountAsync(Ct)));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await app.Person("reader")).Client.GetAsync("/api/v1/tenant/footprint/suggestions", Ct)).StatusCode);
    }
}

/// <summary>
/// D-125: the only person who may approve approves their own request, marked `sole_approver`. It runs
/// alone, after every other class, because it sets aside every other approver for its duration.
/// </summary>
[CollectionDefinition(nameof(SoleApproverCollection), DisableParallelization = true)]
public sealed class SoleApproverCollection;

[Collection(nameof(SoleApproverCollection))]
public sealed class FootprintSoleApproverTests(TestApp app)
{
    private static CancellationToken Ct => Taxonomy.Ct;

    [Fact]
    public async Task D125_the_only_approver_approves_their_own_request_with_a_step_up()
    {
        await app.SettlePending();
        var sole = await app.Person("compliance_officer");
        const string setAside = "'2001-01-01T00:00:01Z'";
        await app.Sql($"UPDATE membership SET deactivated_at = {setAside} WHERE user_id <> $1 AND deactivated_at IS NULL AND id IN (" +
                      "SELECT mr.membership_id FROM membership_role mr JOIN tenant_role r ON r.id = mr.role_id WHERE 'footprint.approve' = ANY (r.permissions))", null, sole.Id);
        try
        {
            var page = await sole.Get("/api/v1/tenant/footprint/requests");
            Assert.True(page.GetProperty("soleApprover").GetBoolean());
            var created = await (await sole.Post("/api/v1/tenant/footprint/requests", new { adds = new[] { new { dimension = "jurisdiction", key = "fi" } } })).Json();
            var id = created.GetProperty("id").GetGuid();
            await sole.StepUp();
            var approved = await sole.Post($"/api/v1/tenant/footprint/requests/{id}/approve");
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            Assert.True(await app.Db(db => db.FootprintChangeRequests.Where(r => r.Id == id).Select(r => r.SoleApprover).SingleAsync(Ct)));
            var audit = await app.Db(db => db.AuditEvents.SingleAsync(e => e.Action == "footprint.change_approved" && e.SubjectId == id, Ct));
            Assert.Equal(sole.Id, audit.ActorId);
            Assert.True(JsonElement.Parse(audit.After).GetProperty("soleApprover").GetBoolean());
        }
        finally
        {
            await app.Sql($"UPDATE membership SET deactivated_at = NULL WHERE deactivated_at = {setAside}");
        }

        var second = await app.Person("approver");
        var page2 = await second.Get("/api/v1/tenant/footprint/requests");
        Assert.False(page2.GetProperty("soleApprover").GetBoolean());
    }
}
