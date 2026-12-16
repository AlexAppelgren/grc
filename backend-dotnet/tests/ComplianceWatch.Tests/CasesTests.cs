using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Cases;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ComplianceWatch.Tests;

/// <summary>
/// CAS-S1 to CAS-S13, CAS-S18 and CAS-S19 (backend/apps/cases/app.md), the so-what, the
/// obligation links, the footprint recompute, reminders, escalation and the /me counts.
/// CAS-S16 (another tenant) no longer applies with one organisation; CAS-S17 is the
/// participants routes' (collaboration module); CAS-S14 and CAS-S15 are end-to-end journeys.
/// </summary>
public sealed class CasesTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF\n");

    // --- Arranging ---

    /// <summary>A registered change, its case opened by the change.registered handler as the worker would.</summary>
    private async Task<Guid> Change(string draft = "Reporting changes for us.", Guid? term = null, Guid? suggestedUrgency = null)
    {
        var id = Guid.CreateVersion7();
        await app.Db(db => db.InTransaction(async () =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT set_config('cw.library_door', 'watch', true)", Ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO regulatory_change (id, stable_key, title, change_type_suggested, authority_label, published_on, published_precision,
                    summary, so_what_draft, key_date, key_date_precision, key_date_label, recurrence_rule, source_label, source_url, status,
                    origin, model, first_seen_at, authority_id, change_type_id, suggested_urgency_id)
                VALUES ({id}, {"CH-" + id.ToString("N")[..12]}, 'FI amends the reporting rules', true, 'FI', '2026-11-02', 'day',
                    '', {draft}, '2027-03-01', 'day', 'Applies from', '', 'FI', 'https://www.fi.se/rules', 'published',
                    'agent', '', now(), (SELECT id FROM authority WHERE key = 'fi'), (SELECT id FROM change_type WHERE key = 'adopted'), {suggestedUrgency})
                """, Ct);
            if (term is { } t)
                await db.Database.ExecuteSqlAsync($"INSERT INTO change_term (id, suggested, change_id, term_id) VALUES ({Guid.CreateVersion7()}, true, {id}, {t})", Ct);
            return true;
        }, Ct));
        await Handle<CaseCreation>(await Record(new AuditEntry("change.registered", "regulatory_change", id, "FI amends the reporting rules",
            "A change was registered.", Actor: Actor.System("watch"))));
        return id;
    }

    private async Task<Guid> Record(AuditEntry entry)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var auditor = scope.ServiceProvider.GetRequiredService<Auditor>();
        return (await db.InTransaction(() => auditor.Record(entry, Ct), Ct)).Id;
    }

    /// <summary>Delivers the outbox event of that audit row to one handler, in a transaction, as the worker does.</summary>
    private async Task Handle<THandler>(Guid auditEventId) where THandler : IOutboxHandler
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().OfType<THandler>().Single();
        var evt = await db.OutboxEvents.SingleAsync(o => o.AuditEventId == auditEventId, Ct);
        await db.InTransaction(() => handler.Handle(evt, Ct), Ct);
    }

    private static async Task<HttpResponseMessage> Call(Person p, HttpMethod method, string path, object? body = null, int? version = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1" + path) { Content = body is null ? null : JsonContent.Create(body) };
        if (version is { } v) request.WithIfMatch(v);
        return await p.Client.SendAsync(request, Ct);
    }

    /// <summary>A workflow call that must succeed; answers its body.</summary>
    private static async Task<JsonElement> Ok(Person p, HttpMethod method, string path, object? body = null, int? version = null)
    {
        var response = await Call(p, method, path, body, version);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    private Task<int> Version(Guid changeId) => app.Db(db => db.ChangeCases.Where(c => c.ChangeId == changeId).Select(c => c.Version).SingleAsync(Ct));

    private static Task<HttpResponseMessage> Attach(Person p, Guid changeId, string kind, string name, string? url = null, byte[]? file = null,
        string fileName = "memo.pdf", string type = "application/pdf")
    {
        var form = new MultipartFormDataContent { { new StringContent(kind), "kind" }, { new StringContent(name), "name" } };
        if (url is not null) form.Add(new StringContent(url), "url");
        if (file is not null)
        {
            var part = new ByteArrayContent(file);
            part.Headers.ContentType = new MediaTypeHeaderValue(type);
            form.Add(part, "file", fileName);
        }
        return p.Client.PostAsync($"/api/v1/changes/{changeId}/evidence", form, Ct);
    }

    private sealed record Cast(Person Officer, Person Owner, Person Approver);

    private async Task<Cast> People() => new(await app.Person("compliance_officer"), await app.Person("owner"), await app.Person("approver"));

    private async Task<Guid> Assigned(Cast cast)
    {
        var change = await Change();
        await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "within_3_months", ownerId = cast.Owner.Id }, await Version(change));
        return change;
    }

    private async Task<Guid> Assessing(Cast cast)
    {
        var change = await Assigned(cast);
        await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/assessment/start", version: await Version(change));
        await Ok(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "We report under these rules." }, await Version(change));
        return change;
    }

    /// <summary>An implementing case with one action; answers the change and the action.</summary>
    private async Task<(Guid Change, Guid Action)> Implementing(Cast cast)
    {
        var change = await Assessing(cast);
        var action = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "Update the report template", dueDate = "2027-02-01" }, await Version(change));
        return (change, action.GetProperty("id").GetGuid());
    }

    private async Task<(Guid Change, Guid Action)> WaitingForSignoff(Cast cast)
    {
        var (change, action) = await Implementing(cast);
        await Ok(cast.Owner, HttpMethod.Patch, $"/actions/{action}", new { done = true }, 1);
        Assert.Equal(HttpStatusCode.Created, (await Attach(cast.Owner, change, "link", "Board memo", "https://intranet.seb.test/memo/42")).StatusCode);
        await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change));
        return (change, action);
    }

    // --- Scenarios ---

    [Fact]
    public async Task CAS_S1_a_registered_change_opens_one_case_in_needs_triage_with_its_footprint_match()
    {
        var change = await Change(draft: "The draft wording.");
        var c = await app.Db(db => db.ChangeCases.Include(x => x.Urgency).SingleAsync(x => x.ChangeId == change, Ct));
        Assert.Equal("new", c.Status);
        Assert.Equal("monitor", c.Urgency.Key);
        Assert.False(c.UrgencyConfirmed);
        Assert.True(c.FootprintMatch);
        Assert.Equal("The draft wording.", c.SoWhatText);
        Assert.InRange(c.TriageDueAt!.Value, DateTime.UtcNow.AddHours(47), DateTime.UtcNow.AddHours(49));
        var created = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "case.created" && a.SubjectId == c.Id, Ct));
        Assert.Equal("system", created.ActorType);

        // A replay opens no second case and writes no second row.
        var registered = await app.Db(db => db.AuditEvents.Where(a => a.Action == "change.registered" && a.SubjectId == change).Select(a => a.Id).SingleAsync(Ct));
        await Handle<CaseCreation>(registered);
        Assert.Equal(1, await app.Db(db => db.ChangeCases.CountAsync(x => x.ChangeId == change, Ct)));
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "case.created" && a.SubjectId == c.Id, Ct)));

        // The agent's suggested urgency is kept unconfirmed.
        var actNow = await app.Db(db => db.Urgencies.Where(u => u.Key == "act_now").Select(u => u.Id).SingleAsync(Ct));
        var suggested = await Change(suggestedUrgency: actNow);
        Assert.Equal(actNow, await app.Db(db => db.ChangeCases.Where(x => x.ChangeId == suggested).Select(x => x.UrgencyId).SingleAsync(Ct)));
    }

    [Fact]
    public async Task CAS_S2_triage_needs_an_urgency_and_an_owner_who_works_cases_and_tells_the_owner()
    {
        var cast = await People();
        var change = await Change();
        var version = await Version(change);

        var noOwner = await Problem(await Call(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "within_3_months" }, version),
            HttpStatusCode.UnprocessableEntity, "validation_error");
        Assert.Equal("ownerId", noOwner.GetProperty("errors")[0].GetProperty("field").GetString());
        var reader = await app.Person("reader");
        await Problem(await Call(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "within_3_months", ownerId = reader.Id }, version),
            HttpStatusCode.UnprocessableEntity, "owner_required");
        var unknown = await Problem(await Call(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "soon", ownerId = cast.Owner.Id }, version),
            HttpStatusCode.UnprocessableEntity, "unknown_key");
        Assert.Equal("urgency", unknown.GetProperty("vocabulary").GetString());
        Assert.Contains("within_3_months", unknown.GetProperty("validKeys").EnumerateArray().Select(k => k.GetString()));
        var forbidden = await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "within_3_months", ownerId = cast.Owner.Id }, version);
        Assert.Equal("cases.triage", (await Problem(forbidden, HttpStatusCode.Forbidden, "permission_denied")).GetProperty("requiredPermission").GetString());

        var triaged = await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "within_3_months", ownerId = cast.Owner.Id, ownerTeam = "compliance" }, version);
        Assert.Equal("assigned", triaged.GetProperty("status").GetString());
        Assert.Equal("within_3_months", triaged.GetProperty("urgency").GetProperty("key").GetString());
        Assert.Equal(JsonValueKind.Null, triaged.GetProperty("urgency").GetProperty("kind").ValueKind);
        Assert.True(triaged.GetProperty("urgencyConfirmed").GetBoolean());
        Assert.Equal(cast.Owner.Id, triaged.GetProperty("owner").GetProperty("id").GetGuid());
        Assert.Equal("compliance", triaged.GetProperty("ownerTeam").GetProperty("key").GetString());
        Assert.Equal(version + 1, triaged.GetProperty("version").GetInt32());

        var moved = await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.moved" && a.SubjectId == triaged.GetProperty("id").GetGuid())
            .Select(a => a.Id).SingleAsync(Ct));
        var payload = JsonElement.Parse(await app.Db(db => db.OutboxEvents.Where(o => o.AuditEventId == moved).Select(o => o.Payload).SingleAsync(Ct)));
        var notify = payload.GetProperty("notify");
        Assert.Equal("assigned", notify.GetProperty("kind").GetString());
        Assert.Equal(cast.Owner.Id, notify.GetProperty("candidates")[0].GetProperty("userId").GetGuid());
    }

    [Fact]
    public async Task CAS_S3_VOC_S10_dismissal_needs_a_reason_from_its_list_and_can_be_restored()
    {
        var cast = await People();
        var change = await Change();
        await Problem(await Call(cast.Officer, HttpMethod.Post, $"/changes/{change}/dismiss", new { }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "validation_error");
        var unknown = await Problem(await Call(cast.Officer, HttpMethod.Post, $"/changes/{change}/dismiss", new { reasonKey = "not_a_reason" }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "unknown_key");
        Assert.Equal("dismissal_reason", unknown.GetProperty("vocabulary").GetString());
        Assert.Contains("out_of_scope", unknown.GetProperty("validKeys").EnumerateArray().Select(k => k.GetString()));
        var dismissed = await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/dismiss", new { reasonKey = "out_of_scope" }, await Version(change));
        Assert.Equal("dismissed", dismissed.GetProperty("status").GetString());
        Assert.Equal("out_of_scope", dismissed.GetProperty("dismissedReason").GetProperty("key").GetString());
        Assert.Equal("Out of scope", dismissed.GetProperty("dismissedReason").GetProperty("label").GetString());
        Assert.Equal("out_of_scope", await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.DismissedReason!.Key).SingleAsync(Ct)));
        Assert.Equal(new[] { "new" }, dismissed.GetProperty("allowedTransitions").EnumerateArray().Select(x => x.GetString()!).ToArray());

        var restored = await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/restore", version: await Version(change));
        Assert.Equal("new", restored.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, restored.GetProperty("dismissedReason").ValueKind);
        var caseId = restored.GetProperty("id").GetGuid();
        var moves = await app.Db(db => db.CaseTransitions.Where(t => t.CaseId == caseId).OrderBy(t => t.At).Select(t => t.FromStatus + ">" + t.ToStatus).ToListAsync(Ct));
        Assert.Equal(new[] { "new>dismissed", "dismissed>new" }, moves);
        Assert.Equal(2, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "case.moved" && a.SubjectId == caseId, Ct)));
    }

    [Fact]
    public async Task CAS_S4_the_assessment_records_what_applies_and_applies_no_closes_for_someone_who_works_cases()
    {
        var cast = await People();
        var change = await Assigned(cast);
        var started = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/assessment/start", version: await Version(change));
        Assert.Equal("assessing", started.GetProperty("status").GetString());
        Assert.Equal(1, started.GetProperty("assessment").GetProperty("version").GetInt32());
        Assert.False(started.GetProperty("assessment").GetProperty("saved").GetBoolean());

        var saved = await Ok(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment",
            new { applies = "partly", why = "We report quarterly.", whatMustChange = "The template.", internalDeadline = "2027-02-15", effort = "m" }, await Version(change));
        Assert.Equal("assessing", saved.GetProperty("status").GetString());
        var assessment = saved.GetProperty("assessment");
        Assert.Equal("partly", assessment.GetProperty("applies").GetString());
        Assert.Equal("m", assessment.GetProperty("effort").GetProperty("key").GetString());
        Assert.Equal("2027-02-15", assessment.GetProperty("internalDeadline").GetString());
        Assert.Equal(cast.Owner.Id, assessment.GetProperty("savedBy").GetProperty("id").GetGuid());
        var audit = await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.assessment_saved" && a.SubjectId == saved.GetProperty("id").GetGuid()).Select(a => a.After).SingleAsync(Ct));
        Assert.DoesNotContain("quarterly", audit, StringComparison.Ordinal);

        await Problem(await Call(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "" }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "validation_error");
        var contributor = await app.Person("contributor");
        var refused = await Call(contributor, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "no", why = "Not ours." }, await Version(change));
        Assert.Equal("cases.work", (await Problem(refused, HttpStatusCode.Forbidden, "permission_denied")).GetProperty("requiredPermission").GetString());

        var closed = await Ok(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "no", why = "Not ours." }, await Version(change));
        Assert.Equal("closed", closed.GetProperty("status").GetString());
        Assert.Equal("not_applicable", closed.GetProperty("closeReason").GetProperty("kind").GetString());
        var restored = await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/restore", version: await Version(change));
        Assert.Equal("new", restored.GetProperty("status").GetString());
    }

    [Fact]
    public async Task CAS_S5_the_second_save_from_the_same_version_is_stale()
    {
        var cast = await People();
        var change = await Assessing(cast);
        var loaded = await Version(change);
        await Ok(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "First." }, loaded);
        var stale = await Problem(await Call(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "Second." }, loaded),
            HttpStatusCode.Conflict, "stale_write");
        Assert.Equal(loaded + 1, stale.GetProperty("currentVersion").GetInt32());
        await Problem(await Call(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "No version." }),
            HttpStatusCode.Conflict, "stale_write");
    }

    [Fact]
    public async Task CAS_S6_actions_have_an_owner_and_a_due_date_are_locked_in_signoff_and_removed_softly()
    {
        var cast = await People();
        var change = await Assessing(cast);
        var outsider = Guid.NewGuid();
        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "", dueDate = "2027-02-01" }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "validation_error");
        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "Ask legal", dueDate = "2027-02-01", ownerId = outsider }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "unknown_member");

        var added = await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "Update the template", dueDate = "2027-02-01" }, await Version(change));
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var action = await added.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(cast.Owner.Id, action.GetProperty("owner").GetProperty("id").GetGuid());
        Assert.Equal("2027-02-01", action.GetProperty("dueDate").GetString());
        var actionId = action.GetProperty("id").GetGuid();
        Assert.Equal("implementing", await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.Status).SingleAsync(Ct)));
        var second = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "Brief the desk", dueDate = "2027-01-15" }, await Version(change));
        var list = await Ok(cast.Owner, HttpMethod.Get, $"/changes/{change}/actions");
        Assert.Equal(2, list.GetProperty("total").GetInt32());
        Assert.Equal(second.GetProperty("id").GetGuid(), list.GetProperty("items")[0].GetProperty("id").GetGuid());

        await Ok(cast.Owner, HttpMethod.Patch, $"/actions/{actionId}", new { done = true }, 1);
        await Problem(await Call(cast.Owner, HttpMethod.Patch, $"/actions/{actionId}", new { title = "Late edit" }, 1), HttpStatusCode.Conflict, "stale_write");
        await Ok(cast.Owner, HttpMethod.Patch, $"/actions/{second.GetProperty("id").GetGuid()}", new { done = true }, 1);
        Assert.Equal(HttpStatusCode.Created, (await Attach(cast.Owner, change, "reference", "Policy 12")).StatusCode);
        await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change));

        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "One more", dueDate = "2027-02-01" }, await Version(change)),
            HttpStatusCode.Conflict, "actions_locked");
        await Problem(await Call(cast.Owner, HttpMethod.Patch, $"/actions/{actionId}", new { done = false }, 2), HttpStatusCode.Conflict, "actions_locked");
        await Problem(await Call(cast.Owner, HttpMethod.Delete, $"/actions/{actionId}", version: 2), HttpStatusCode.Conflict, "actions_locked");
        Assert.Equal(2, (await Ok(cast.Owner, HttpMethod.Get, $"/changes/{change}/actions")).GetProperty("total").GetInt32());

        await Ok(cast.Approver, HttpMethod.Post, $"/changes/{change}/signoff/send-back", new { note = "Add the second desk." }, await Version(change));
        Assert.Equal(HttpStatusCode.NoContent, (await Call(cast.Owner, HttpMethod.Delete, $"/actions/{actionId}", version: 2)).StatusCode);
        Assert.Equal(1, (await Ok(cast.Owner, HttpMethod.Get, $"/changes/{change}/actions")).GetProperty("total").GetInt32());
        var row = await app.Db(db => db.CaseActions.SingleAsync(a => a.Id == actionId, Ct));
        Assert.Equal(cast.Owner.Id, row.RemovedById);
        Assert.Equal(HttpStatusCode.NotFound, (await Call(cast.Owner, HttpMethod.Delete, $"/actions/{actionId}", version: 3)).StatusCode);
        Assert.Contains("It is no longer part of the plan.", await cast.Owner.Client.GetStringAsync($"/api/v1/changes/{change}/case-file", Ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_removal_tells_the_new_owner_of_each_case_and_action_it_moved_as_a_triage_tells_an_owner()
    {
        var cast = await People();
        var (change, action) = await Implementing(cast);
        var heir = await app.Person("owner");
        var admin = await app.Person("admin");
        await admin.StepUp();
        var caseId = await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.Id).SingleAsync(Ct));

        var removed = await admin.Client.PostAsJsonAsync($"/api/v1/tenant/members/{cast.Owner.Id}/remove",
            new { owners = new object[] { new { kind = "case", userId = heir.Id }, new { kind = "action", userId = heir.Id } } }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        foreach (var (verb, subject) in new[] { ("case.reassigned", caseId), ("action.reassigned", action) })
            await Handle<ComplianceWatch.Modules.Collab.CaseNotices>(await app.Db(db => db.AuditEvents.Where(a => a.Action == verb && a.SubjectId == subject).Select(a => a.Id).SingleAsync(Ct)));

        var told = await app.Db(db => db.Notifications.Where(n => n.UserId == heir.Id).OrderBy(n => n.SubjectType).Select(n => new { n.Kind, n.SubjectType, n.SubjectId, n.Title }).ToListAsync(Ct));
        Assert.Equal([("assigned", "action", action), ("assigned", "change_case", caseId)], told.Select(n => (n.Kind, n.SubjectType, n.SubjectId)));
        // Titled by the case's change, never by the action's typed title.
        Assert.All(told, n => Assert.Equal("FI amends the reporting rules", n.Title));
        Assert.False(await app.Db(db => db.Notifications.AnyAsync(n => n.UserId == admin.Id, Ct)));
    }

    [Fact]
    public async Task CAS_S7_evidence_is_checked_hashed_scanned_and_streamed_with_an_audit_row_per_download()
    {
        var cast = await People();
        var (change, _) = await Implementing(cast);
        var created = await Attach(cast.Owner, change, "file", "Board memo", file: Pdf);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var evidence = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("evidence");
        Assert.Equal("pending", evidence.GetProperty("scanState").GetString());
        Assert.StartsWith("sha256:", evidence.GetProperty("contentHash").GetString(), StringComparison.Ordinal);
        Assert.Equal(Pdf.Length, evidence.GetProperty("sizeBytes").GetInt64());
        var id = evidence.GetProperty("id").GetGuid();
        var reader = await app.Person("reader");
        await Problem(await reader.Client.GetAsync($"/api/v1/evidence/{id}/download", Ct), HttpStatusCode.Conflict, "scan_pending");

        await Handle<EvidenceScan>(await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.evidence_attached" && a.SubjectId == id).Select(a => a.Id).SingleAsync(Ct)));
        var download = await reader.Client.GetAsync($"/api/v1/evidence/{id}/download", Ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("application/pdf", download.Content.Headers.ContentType!.MediaType);
        Assert.True(download.Headers.CacheControl!.NoStore);
        Assert.Equal("Board memo.pdf", download.Content.Headers.ContentDisposition!.FileNameStar ?? download.Content.Headers.ContentDisposition.FileName?.Trim('"'));
        var downloaded = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "case.evidence_downloaded" && a.SubjectId == id, Ct));
        Assert.Equal(reader.Id, downloaded.ActorId);

        // Refused before a byte is stored: a wrong type, a name that lies, a link that is not https.
        await Problem(await Attach(cast.Owner, change, "file", "Script", file: Pdf, fileName: "run.exe", type: "application/octet-stream"),
            HttpStatusCode.UnprocessableEntity, "validation_error");
        await Problem(await Attach(cast.Owner, change, "file", "Page", file: "<html></html>"u8.ToArray(), fileName: "page.txt", type: "text/plain"),
            HttpStatusCode.UnprocessableEntity, "validation_error");
        await Problem(await Attach(cast.Owner, change, "link", "Plain", url: "http://intranet.seb.test/x"), HttpStatusCode.UnprocessableEntity, "validation_error");
        await Problem(await Attach(cast.Owner, change, "reference", "Policy", file: Pdf), HttpStatusCode.UnprocessableEntity, "validation_error");

        // An infected file is never served and its bytes are deleted once the verdict commits.
        var eicar = Encoding.ASCII.GetBytes("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*");
        var bad = (await (await Attach(cast.Owner, change, "file", "Notes", file: eicar, fileName: "notes.txt", type: "text/plain"))
            .Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("evidence").GetProperty("id").GetGuid();
        await Handle<EvidenceScan>(await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.evidence_attached" && a.SubjectId == bad).Select(a => a.Id).SingleAsync(Ct)));
        Assert.Equal("infected", await app.Db(db => db.Evidences.Where(e => e.Id == bad).Select(e => e.ScanState).SingleAsync(Ct)));
        await Problem(await reader.Client.GetAsync($"/api/v1/evidence/{bad}/download", Ct), HttpStatusCode.UnprocessableEntity, "scan_failed");
        await Handle<InfectedBytes>(await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.evidence_scanned" && a.SubjectId == bad).Select(a => a.Id).SingleAsync(Ct)));
        var key = await app.Db(db => db.Evidences.Where(e => e.Id == bad).Select(e => e.StorageKey).SingleAsync(Ct));
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "cw-storage", key)));

        // Removal keeps the row and its hash; the list leaves it out.
        Assert.Equal(HttpStatusCode.NoContent, (await Call(cast.Owner, HttpMethod.Delete, $"/evidence/{bad}")).StatusCode);
        Assert.Equal(1, (await Ok(reader, HttpMethod.Get, $"/changes/{change}/evidence")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await Call(cast.Owner, HttpMethod.Delete, $"/evidence/{bad}")).StatusCode);
    }

    [Fact]
    public async Task CAS_S7_a_file_is_attached_on_an_API_that_has_no_scanner_and_waits_for_the_worker()
    {
        var cast = await People();
        var (change, _) = await Implementing(cast);
        // The api service as it is deployed: real adapters and no SCANNER_HOST, which only the worker has.
        await using var api = app.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            services.AddSingleton(app.Services.GetRequiredService<Settings>() with { MockAdapters = false, ScannerHost = "" })));
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(TestSignIn.UserHeader, cast.Owner.Id.ToString());

        var created = await Attach(cast.Owner with { Client = client }, change, "file", "Board memo", file: Pdf);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var evidence = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("evidence");
        Assert.Equal("pending", evidence.GetProperty("scanState").GetString());
        var id = evidence.GetProperty("id").GetGuid();
        Assert.True(await app.Db(db => db.OutboxEvents.AnyAsync(o => o.Topic == CaseEvidence.Attached && o.AuditEvent.SubjectId == id && o.PublishedAt == null, Ct)));
    }

    private sealed class ScannerDown : IVirusScanner
    {
        public Task<ScanResult> Scan(Stream content, CancellationToken ct) => throw new SocketException();
    }

    /// <summary>Delivers an attachment's event to the scan with the scanner down, as the delivery after `failedBefore` failed ones.</summary>
    private async Task ScanWithTheScannerDown(Guid evidenceId, int failedBefore)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var evt = await db.OutboxEvents.SingleAsync(o => o.Topic == CaseEvidence.Attached && o.AuditEvent.SubjectId == evidenceId, Ct);
        evt.Attempts = failedBefore;
        var scan = ActivatorUtilities.CreateInstance<EvidenceScan>(scope.ServiceProvider, new ScannerDown());
        await db.InTransaction(() => scan.Handle(evt, Ct), Ct);
    }

    [Fact]
    public async Task CAS_S7_a_scan_that_fails_is_not_a_verdict_and_only_the_last_delivery_ends_the_file_as_error()
    {
        var cast = await People();
        var (change, _) = await Implementing(cast);
        var id = (await (await Attach(cast.Owner, change, "file", "Board memo", file: Pdf)).Content.ReadFromJsonAsync<JsonElement>(Ct))
            .GetProperty("evidence").GetProperty("id").GetGuid();

        // The scanner is down: the handler fails, so the outbox delivers the event again, and nothing is decided.
        await Assert.ThrowsAsync<SocketException>(() => ScanWithTheScannerDown(id, failedBefore: 0));
        Assert.Equal("pending", await app.Db(db => db.Evidences.Where(e => e.Id == id).Select(e => e.ScanState).SingleAsync(Ct)));
        Assert.False(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == EvidenceScan.Scanned && a.SubjectId == id, Ct)));
        await Problem(await cast.Owner.Client.GetAsync($"/api/v1/evidence/{id}/download", Ct), HttpStatusCode.Conflict, "scan_pending");

        // The outbox's last delivery: the file ends as error, never as infected, and its bytes stay.
        await ScanWithTheScannerDown(id, failedBefore: app.Services.GetRequiredService<Settings>().OutboxMaxAttempts - 1);
        var row = await app.Db(db => db.Evidences.SingleAsync(e => e.Id == id, Ct));
        Assert.Equal("error", row.ScanState);
        Assert.True(File.Exists(Path.Combine(Path.GetTempPath(), "cw-storage", row.StorageKey)));
        await Problem(await cast.Owner.Client.GetAsync($"/api/v1/evidence/{id}/download", Ct), HttpStatusCode.UnprocessableEntity, "scan_failed");
    }

    private sealed class Bucket(Exception onDelete) : IObjectStorage
    {
        public Task Put(string key, Stream content, string contentType, CancellationToken ct) => throw new NotSupportedException();
        public Task<Stream> Get(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task Delete(string key, CancellationToken ct) => throw onDelete;
    }

    [Fact]
    public async Task CAS_S7_removing_an_infected_files_bytes_again_finds_them_gone_in_the_bucket_and_goes_on()
    {
        var cast = await People();
        var (change, _) = await Implementing(cast);
        var eicar = Encoding.ASCII.GetBytes("X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*");
        var id = (await (await Attach(cast.Owner, change, "file", "Notes", file: eicar, fileName: "notes.txt", type: "text/plain"))
            .Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("evidence").GetProperty("id").GetGuid();
        await Handle<EvidenceScan>(await app.Db(db => db.AuditEvents.Where(a => a.Action == CaseEvidence.Attached && a.SubjectId == id).Select(a => a.Id).SingleAsync(Ct)));
        var scanned = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == EvidenceScan.Scanned && a.SubjectId == id, Ct));
        Assert.Contains("\"signature\": \"Eicar-Test-Signature\"", scanned.After, StringComparison.Ordinal);

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var evt = await db.OutboxEvents.SingleAsync(o => o.AuditEventId == scanned.Id, Ct);
        // Cloud Storage answers 404 for an object that is already deleted.
        await new InfectedBytes(db, new Bucket(new Google.GoogleApiException("storage", "No such object") { HttpStatusCode = HttpStatusCode.NotFound })).Handle(evt, Ct);
        // Any other answer is a failure, so the outbox delivers the event again.
        await Assert.ThrowsAsync<Google.GoogleApiException>(() =>
            new InfectedBytes(db, new Bucket(new Google.GoogleApiException("storage", "Backend error") { HttpStatusCode = HttpStatusCode.ServiceUnavailable })).Handle(evt, Ct));
    }

    [Fact]
    public void CAS_S7_the_upload_route_reads_no_more_than_the_file_limit_and_its_form()
    {
        var settings = app.Services.GetRequiredService<CasesSettings>();
        var upload = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Single(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "addEvidence");
        Assert.Equal(settings.EvidenceMaxBytes + 1024 * 1024, upload.Metadata.GetMetadata<IRequestSizeLimitMetadata>()!.MaxRequestBodySize);

        // Cloud Run carries at most 32 MiB a request, so a larger limit is refused at boot.
        static CasesSettings With(long bytes) => CasesSettings.Load(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["EVIDENCE_MAX_BYTES"] = bytes.ToString(CultureInfo.InvariantCulture) }).Build());
        Assert.Equal(30 * 1024 * 1024, With(30 * 1024 * 1024).EvidenceMaxBytes);
        Assert.Throws<InvalidOperationException>(() => With(30 * 1024 * 1024 + 1));
    }

    [Fact]
    public async Task CAS_S8_signoff_is_refused_while_an_action_is_open_or_no_evidence_passed()
    {
        var cast = await People();
        var (change, action) = await Implementing(cast);
        var open = await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change)), HttpStatusCode.Conflict, "open_actions");
        Assert.Equal(1, open.GetProperty("openActionCount").GetInt32());
        Assert.Equal(0, open.GetProperty("cleanEvidenceCount").GetInt32());
        await Ok(cast.Owner, HttpMethod.Patch, $"/actions/{action}", new { done = true }, 1);
        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change)), HttpStatusCode.Conflict, "evidence_missing");
        Assert.Equal(HttpStatusCode.Created, (await Attach(cast.Owner, change, "link", "Memo", "https://intranet.seb.test/memo")).StatusCode);
        var requested = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change));
        Assert.Equal("signoff", requested.GetProperty("status").GetString());
        Assert.Equal(cast.Owner.Id, requested.GetProperty("signoffRequestedBy").GetProperty("id").GetGuid());

        var moved = await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.moved" && a.SubjectId == requested.GetProperty("id").GetGuid())
            .OrderByDescending(a => a.Created).Select(a => a.Id).FirstAsync(Ct));
        var notify = JsonElement.Parse(await app.Db(db => db.OutboxEvents.Where(o => o.AuditEventId == moved).Select(o => o.Payload).SingleAsync(Ct))).GetProperty("notify");
        Assert.Equal("signoff_requested", notify.GetProperty("kind").GetString());
        var candidates = notify.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("userId").GetGuid()).ToList();
        Assert.Contains(cast.Approver.Id, candidates);
        Assert.DoesNotContain(cast.Owner.Id, candidates);
    }

    [Fact]
    public async Task CAS_S9_and_S10_ID_S15_a_second_person_signs_off_with_a_fresh_step_up_and_never_the_requester()
    {
        var officer = await app.Person("compliance_officer");
        var both = await app.Person("owner", "approver");
        var approver = await app.Person("approver");
        var change = await Change();
        await Ok(officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "act_now", ownerId = both.Id }, await Version(change));
        await Ok(both, HttpMethod.Post, $"/changes/{change}/assessment/start", version: await Version(change));
        await Ok(both, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "Ours." }, await Version(change));
        Assert.Equal(HttpStatusCode.Created, (await Attach(both, change, "link", "Memo", "https://intranet.seb.test/memo")).StatusCode);
        await Ok(both, HttpMethod.Post, $"/changes/{change}/actions", new { title = "Do it", dueDate = "2027-01-01" }, await Version(change));
        var actionId = await app.Db(db => db.CaseActions.Where(a => a.Case.ChangeId == change).Select(a => a.Id).SingleAsync(Ct));
        await Ok(both, HttpMethod.Patch, $"/actions/{actionId}", new { done = true }, 1);
        await Ok(both, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change));

        await both.StepUp();
        await Problem(await Call(both, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { }, await Version(change)), HttpStatusCode.Conflict, "four_eyes_violation");
        await Problem(await Call(approver, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { }, await Version(change)), HttpStatusCode.Forbidden, "step_up_required");
        await approver.StepUp(TimeSpan.FromMinutes(30));
        await Problem(await Call(approver, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { }, await Version(change)), HttpStatusCode.Forbidden, "step_up_required");

        var stepUp = await approver.StepUp();
        var closed = await Ok(approver, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { note = "Checked." }, await Version(change));
        Assert.Equal("closed", closed.GetProperty("status").GetString());
        Assert.Equal("signed_off", closed.GetProperty("closeReason").GetProperty("key").GetString());
        Assert.Equal(approver.Id, closed.GetProperty("signedOffBy").GetProperty("id").GetGuid());
        var audit = await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.moved" && a.SubjectId == closed.GetProperty("id").GetGuid())
            .OrderByDescending(a => a.Created).FirstAsync(Ct));
        Assert.Equal(stepUp, audit.StepUpEventId);
        Assert.DoesNotContain("Checked", audit.After, StringComparison.Ordinal);

        // A signed-off close is final: restoring it is refused.
        await Problem(await Call(officer, HttpMethod.Post, $"/changes/{change}/restore", version: await Version(change)), HttpStatusCode.Conflict, "invalid_transition");
    }

    [Fact]
    public async Task CAS_S10_a_delegate_signs_off_on_behalf_of_an_absent_approver()
    {
        var cast = await People();
        var absent = await app.Person("approver");
        await app.Db(async db =>
        {
            var membership = await db.Memberships.AsTracking().SingleAsync(m => m.UserId == absent.Id, Ct);
            membership.OutOfOfficeUntil = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);
            membership.DelegateId = cast.Approver.Id;
            return await db.SaveChangesAsync(Ct);
        });
        var (change, _) = await WaitingForSignoff(cast);
        await cast.Approver.StepUp();
        var closed = await Ok(cast.Approver, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { }, await Version(change));
        var after = await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.moved" && a.SubjectId == closed.GetProperty("id").GetGuid())
            .OrderByDescending(a => a.Created).Select(a => a.After).FirstAsync(Ct));
        Assert.Contains(absent.Id.ToString(), after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CAS_S11_the_case_file_exports_as_the_same_text_and_its_download_is_permission_checked()
    {
        var cast = await People();
        var change = await Assigned(cast);
        var caseId = await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.Id).SingleAsync(Ct));
        // The file is in the asker's language, also in the worker, where nobody is signed in.
        await app.Db(db => db.Database.ExecuteSqlAsync($"UPDATE app_user SET locale_id = (SELECT id FROM language WHERE key = 'sv') WHERE id = {cast.Officer.Id}", Ct));
        await cast.Officer.StepUp();

        await Problem(await Call(cast.Officer, HttpMethod.Post, "/exports", new { kind = "case_file", subjectId = caseId, format = "pdf" }), HttpStatusCode.UnprocessableEntity, "format_not_offered");
        await Problem(await Call(cast.Officer, HttpMethod.Post, "/exports", new { kind = "case_file", subjectId = Guid.NewGuid(), format = "txt" }), HttpStatusCode.NotFound, "not_found");
        await Problem(await Call(cast.Officer, HttpMethod.Post, "/exports", new { kind = "case_file", format = "txt" }), HttpStatusCode.UnprocessableEntity, "validation_error");
        Assert.False(await app.Db(db => db.ExportJobs.AnyAsync(j => j.RequestedById == cast.Officer.Id, Ct)));

        var job = await Ok(cast.Officer, HttpMethod.Post, "/exports", new { kind = "case_file", subjectId = caseId, format = "txt" });
        var id = job.GetProperty("id").GetGuid();
        var requested = await app.Db(db => db.AuditEvents.SingleAsync(a => a.SubjectId == id && a.Action == "export.requested", Ct));
        Assert.NotNull(requested.StepUpEventId);
        using (var scope = app.Services.CreateScope()) // no transaction is open: the runner opens its own
        {
            var evt = await scope.ServiceProvider.GetRequiredService<AppDb>().OutboxEvents.SingleAsync(o => o.AuditEventId == requested.Id, Ct);
            await scope.ServiceProvider.GetServices<IOutboxHandler>().OfType<Modules.Reports.ExportRunner>().Single().Handle(evt, Ct);
        }
        Assert.Equal("succeeded", (await Ok(cast.Officer, HttpMethod.Get, $"/exports/{id}")).GetProperty("status").GetString());

        var download = await Call(cast.Officer, HttpMethod.Get, $"/exports/{id}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("text/plain; charset=utf-8", download.Content.Headers.ContentType!.ToString());
        Assert.EndsWith(".txt", download.Content.Headers.ContentDisposition!.FileName!.Trim('"'), StringComparison.Ordinal);
        var onScreen = await cast.Officer.Client.GetByteArrayAsync($"/api/v1/changes/{change}/case-file", Ct);
        Assert.Equal(onScreen, await download.Content.ReadAsByteArrayAsync(Ct));
        Assert.StartsWith("Ärendeakt: ", Encoding.UTF8.GetString(onScreen), StringComparison.Ordinal);

        // Someone who may export but not read cases neither asks for the file nor downloads it, and nothing is written.
        var roleKey = $"exports-only-{Guid.NewGuid():N}";
        await app.Db(async db =>
        {
            db.TenantRoles.Add(new Data.Entities.TenantRole { Id = Guid.CreateVersion7(), Key = roleKey, UsageNote = "", Active = true, Created = DateTime.UtcNow, Permissions = ["exports.create"] });
            return await db.SaveChangesAsync(Ct);
        });
        var exporter = await app.Person(roleKey);
        await exporter.StepUp();
        var auditBefore = await app.Db(db => db.AuditEvents.CountAsync(a => a.ActorId == exporter.Id, Ct));
        foreach (var refused in new[]
                 {
                     await Call(exporter, HttpMethod.Post, "/exports", new { kind = "case_file", subjectId = caseId, format = "txt" }),
                     await Call(exporter, HttpMethod.Get, $"/exports/{id}/download"),
                 })
            Assert.Equal("cases.read", (await Problem(refused, HttpStatusCode.Forbidden, "permission_denied")).GetProperty("requiredPermission").GetString());
        Assert.Equal(auditBefore, await app.Db(db => db.AuditEvents.CountAsync(a => a.ActorId == exporter.Id, Ct)));
        Assert.False(await app.Db(db => db.ExportJobs.AnyAsync(j => j.RequestedById == exporter.Id, Ct)));
    }

    [Fact]
    public async Task CAS_S11_the_case_file_stands_alone_as_text()
    {
        var cast = await People();
        var (change, _) = await WaitingForSignoff(cast);
        var file = await Attach(cast.Owner, change, "file", "Evidence", file: Pdf);
        Assert.Equal(HttpStatusCode.Conflict, file.StatusCode); // locked while waiting for sign-off
        var stepUp = await cast.Approver.StepUp();
        await Ok(cast.Approver, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { note = "Fine." }, await Version(change));

        var auditor = await app.Person("auditor");
        var response = await auditor.Client.GetAsync($"/api/v1/changes/{change}/case-file", Ct);
        Assert.Equal("text/plain", response.Content.Headers.ContentType!.MediaType);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.StartsWith("Case file: FI amends the reporting rules\n", text, StringComparison.Ordinal);
        foreach (var expected in new[]
                 {
                     "Stage: Closed", "Urgency: Within 3 months", "Reporting changes for us.", "Draft written by an AI agent.", "Does it apply: Yes",
                     "- Update the report template", "  Done by ", "- Board memo (link)", "  Address: https://intranet.seb.test/memo/42",
                     $"Signed off by Person {cast.Approver.Id.ToString()[..8]}", $"reference {stepUp}", "Reason: Signed off", "Note: Fine.",
                     "Implementing to Waiting for sign-off", " UTC+01:00",
                 })
            Assert.Contains(expected, text, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await cast.Owner.Client.GetAsync($"/api/v1/changes/{Guid.NewGuid()}/case-file", Ct)).StatusCode);
    }

    [Fact]
    public async Task CAS_S12_every_answer_lists_the_allowed_moves_and_a_move_the_machine_does_not_draw_is_refused()
    {
        var cast = await People();
        var change = await Assigned(cast);
        var assessing = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/assessment/start", version: await Version(change));
        // Implementing waits for a saved why; a one-person close is offered.
        Assert.Equal(new[] { "closed" }, assessing.GetProperty("allowedTransitions").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.False(assessing.GetProperty("canRequestSignoff").GetBoolean());
        await cast.Approver.StepUp();
        await Problem(await Call(cast.Approver, HttpMethod.Post, $"/changes/{change}/signoff/approve", new { }, await Version(change)), HttpStatusCode.Conflict, "invalid_transition");
        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/actions", new { title = "Too soon", dueDate = "2027-01-01" }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "why_required");
    }

    [Fact]
    public async Task CAS_S13_a_sub_status_sits_inside_its_category_and_leaves_the_guards_untouched()
    {
        var cast = await People();
        var change = await Change();
        await Problem(await Call(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "monitor", ownerId = cast.Owner.Id, subStatus = "assessing" }, await Version(change)),
            HttpStatusCode.UnprocessableEntity, "unknown_key");
        var triaged = await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/triage", new { urgency = "monitor", ownerId = cast.Owner.Id, subStatus = "assigned" }, await Version(change));
        Assert.Equal("assigned", triaged.GetProperty("subStatus").GetProperty("kind").GetString());
        await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/assessment/start", version: await Version(change));
        var saved = await Ok(cast.Owner, HttpMethod.Put, $"/changes/{change}/assessment", new { applies = "yes", why = "Ours.", subStatus = "assessing" }, await Version(change));
        Assert.Equal("assessing", saved.GetProperty("status").GetString());
        Assert.Equal("assessing", saved.GetProperty("subStatus").GetProperty("key").GetString());
        Assert.Contains("implementing", saved.GetProperty("allowedTransitions").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task CAS_S18_send_back_returns_the_case_to_implementing_and_a_fresh_request_is_possible()
    {
        var cast = await People();
        var (change, action) = await WaitingForSignoff(cast);
        var back = await Ok(cast.Approver, HttpMethod.Post, $"/changes/{change}/signoff/send-back", new { note = "Name the second desk." }, await Version(change));
        Assert.Equal("implementing", back.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, back.GetProperty("signoffRequestedBy").ValueKind);
        Assert.True(back.GetProperty("canRequestSignoff").GetBoolean());
        var caseId = back.GetProperty("id").GetGuid();
        Assert.Equal("Name the second desk.", await app.Db(db => db.CaseTransitions.Where(t => t.CaseId == caseId && t.FromStatus == "signoff").Select(t => t.Note).SingleAsync(Ct)));
        await Ok(cast.Owner, HttpMethod.Patch, $"/actions/{action}", new { title = "Update both templates" }, 2);
        var again = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/signoff/request", version: await Version(change));
        Assert.Equal("signoff", again.GetProperty("status").GetString());
    }

    [Fact]
    public async Task CAS_S19_one_person_closes_a_case_that_needs_no_work_and_can_restore_it()
    {
        var cast = await People();
        var change = await Assigned(cast);
        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/close", new { reasonKey = "signed_off" }, await Version(change)),
            HttpStatusCode.Conflict, "four_eyes_violation");
        var closed = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/close", new { reasonKey = "no_action", note = "Covered by policy 7." }, await Version(change));
        Assert.Equal("closed", closed.GetProperty("status").GetString());
        Assert.Equal("Covered by policy 7.", closed.GetProperty("closedNote").GetString());
        var audit = await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.moved" && a.SubjectId == closed.GetProperty("id").GetGuid())
            .OrderByDescending(a => a.Created).FirstAsync(Ct));
        Assert.Equal(cast.Owner.Id, audit.ActorId);
        Assert.Contains("no_action", audit.After, StringComparison.Ordinal);
        Assert.DoesNotContain("policy 7", audit.After, StringComparison.Ordinal);
        var restored = await Ok(cast.Officer, HttpMethod.Post, $"/changes/{change}/restore", version: await Version(change));
        Assert.Equal("new", restored.GetProperty("status").GetString());

        var (waiting, _) = await WaitingForSignoff(cast);
        await Problem(await Call(cast.Owner, HttpMethod.Post, $"/changes/{waiting}/close", new { reasonKey = "no_action" }, await Version(waiting)),
            HttpStatusCode.Conflict, "invalid_transition");
    }

    // --- The organisation's judgement ---

    [Fact]
    public async Task The_so_what_is_saved_or_confirmed_by_a_person_and_a_new_draft_reaches_only_untouched_copies()
    {
        var cast = await People();
        var change = await Change(draft: "Model words.");
        var confirmed = await Ok(cast.Owner, HttpMethod.Post, $"/changes/{change}/so-what/confirm");
        Assert.True(confirmed.GetProperty("confirmed").GetBoolean());
        Assert.False(confirmed.GetProperty("isAiDraft").GetBoolean());
        Assert.Equal("Model words.", confirmed.GetProperty("text").GetString());

        var empty = await Change(draft: "");
        Assert.Equal(HttpStatusCode.NotFound, (await Call(cast.Owner, HttpMethod.Post, $"/changes/{empty}/so-what/confirm")).StatusCode);
        var saved = await Ok(cast.Owner, HttpMethod.Put, $"/changes/{empty}/so-what", new { text = "Our own words." });
        Assert.Equal("Our own words.", saved.GetProperty("text").GetString());
        var audit = await app.Db(db => db.AuditEvents.SingleAsync(a => a.Action == "case.so_what_saved" && a.SubjectId == saved.GetProperty("caseId").GetGuid(), Ct));
        Assert.DoesNotContain("Our own", audit.After, StringComparison.Ordinal);
        Assert.Equal(14, JsonElement.Parse(audit.After).GetProperty("characters").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await Call(await app.Person("contributor"), HttpMethod.Put, $"/changes/{empty}/so-what", new { text = "x" })).StatusCode);

        // A new draft reaches the untouched copy only.
        var untouched = await Change(draft: "Old draft.");
        foreach (var id in new[] { change, untouched })
        {
            await app.Db(db => db.InTransaction(async () =>
            {
                await db.Database.ExecuteSqlAsync($"SELECT set_config('cw.library_door', 'watch', true)", Ct);
                return await db.Database.ExecuteSqlAsync($"UPDATE regulatory_change SET so_what_draft = 'Better draft.' WHERE id = {id}", Ct);
            }, Ct));
            await Handle<SoWhatDraftApplied>(await Record(new AuditEntry("regulatory_change.so_what_drafted", "regulatory_change", id, "t", "Drafted.", Actor: Actor.System("watch"))));
        }
        Assert.Equal("Model words.", await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.SoWhatText).SingleAsync(Ct)));
        Assert.Equal("Better draft.", await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == untouched).Select(c => c.SoWhatText).SingleAsync(Ct)));
        Assert.Equal(1, await app.Db(db => db.AuditEvents.CountAsync(a => a.Action == "case.so_what_draft_applied" && a.SubjectId == untouched, Ct)));
    }

    [Fact]
    public async Task An_obligation_link_decision_is_stored_for_the_organisation_and_an_unknown_obligation_is_404()
    {
        var cast = await People();
        var change = await Change();
        var obligation = Guid.CreateVersion7();
        await app.Db(db => db.InTransaction(async () =>
        {
            var instrument = Guid.CreateVersion7();
            await db.Database.ExecuteSqlAsync($"SELECT set_config('cw.library_door', 'seed', true)", Ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO instrument (id, stable_key, short_name, official_ref, eli_uri, source_url, binding, in_force_from_precision, in_force_to_precision,
                    implements_note, status, created_origin, verified_origin, created_at, jurisdiction_id, level_id, regime_id)
                VALUES ({instrument}, {"I-" + instrument.ToString("N")[..10]}, 'Bekendtgørelse om god skik for finansielle virksomheder', 'BEK nr 330 af 07/04/2016', '', '', true, '', '',
                    '', 'active', 'seed', '', now(), (SELECT id FROM jurisdiction LIMIT 1), (SELECT id FROM instrument_level LIMIT 1),
                    (SELECT t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id WHERE d.key = 'regime' LIMIT 1))
                """, Ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO obligation (id, stable_key, ref_label, product_scope, trigger_frequency, retention, sanction_exposure, status, created_origin,
                    created_model, source_url, source_label, verified_origin, created_at, instrument_id, duty_type_id)
                VALUES ({obligation}, {"O-" + obligation.ToString("N")[..10]}, '§ 4', '', '', '', '', 'active', 'seed', '', '', '', '', now(), {instrument},
                    (SELECT id FROM duty_type LIMIT 1))
                """, Ct);
            return await db.Database.ExecuteSqlAsync($"INSERT INTO obligation_title (id, text, is_original, is_machine, language_id, obligation_id) VALUES ({Guid.CreateVersion7()}, 'Fair dealing', true, false, 'en', {obligation})", Ct);
        }, Ct));

        var accepted = await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/case/obligation-links", new { obligationId = obligation });
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var body = await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("accepted", body.GetProperty("decision").GetString());
        Assert.Equal("Fair dealing", body.GetProperty("title").GetString());
        Assert.Equal("BEK 330/2016", body.GetProperty("instrumentShortName").GetString());
        var removed = await Ok(cast.Owner, HttpMethod.Delete, $"/changes/{change}/case/obligation-links/{obligation}");
        Assert.Equal("removed", removed.GetProperty("decision").GetString());
        Assert.Equal(1, await app.Db(db => db.CaseObligationLinks.CountAsync(l => l.ObligationId == obligation, Ct)));
        var decisions = (await app.Db(db => db.AuditEvents.Where(a => a.Action == "case.obligation_link_decided").OrderBy(a => a.Created).ToListAsync(Ct)))
            .Where(a => a.After.Contains(obligation.ToString(), StringComparison.Ordinal)).Select(a => a.Before).ToList();
        Assert.Equal(2, decisions.Count);
        Assert.False(JsonElement.Parse(decisions[0]).TryGetProperty("decision", out _));
        Assert.Equal("accepted", JsonElement.Parse(decisions[1]).GetProperty("decision").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Call(cast.Owner, HttpMethod.Post, $"/changes/{change}/case/obligation-links", new { obligationId = Guid.NewGuid() })).StatusCode);
    }

    [Theory]
    [InlineData("MiFID II", "Directive 2014/65/EU", "MiFID II")]
    [InlineData("Commission Delegated Regulation supplementing MiFID", "Commission Delegated Regulation (EU) 2016/167", "EU 2016/167")]
    [InlineData("Council Directive on administrative cooperation", "Council Directive 2014/107/EU", "EU 2014/107")]
    [InlineData("A regulation with a long name", "CELEX 32017L0593", "EU 2017/593")]
    [InlineData("Lag om värdepappersmarknaden i Sverige", "SFS 2007:528", "SFS 2007:528")]
    [InlineData("A long name with nothing to shorten", "", "A long name with nothing to shorten")]
    public void An_instruments_shown_short_name_is_at_most_three_words(string shortName, string officialRef, string shown) =>
        Assert.Equal(shown, CaseJudgement.ShownShortName(shortName, officialRef, 3));

    // --- Background work ---

    [Fact]
    public async Task The_footprint_verdict_of_open_cases_follows_the_regulatory_scope()
    {
        // A standard of this test's own: the scope is shared by every class, and other tests count on the seeded standards staying out of it.
        var iso = Guid.CreateVersion7();
        await app.Db(db => db.InTransaction(async () =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT set_config('cw.library_door', 'seed', true)", Ct);
            return await db.Database.ExecuteSqlAsync($"""
                INSERT INTO taxonomy_term (id, key, usage_note, sort_order, active, is_system, version, verified_origin, created, dimension_id)
                SELECT {iso}, {"test_standard_" + iso.ToString("N")[..12]}, 'A standard that only one test names.', 99, true, false, 1, '', now(), d.id
                FROM term_dimension d WHERE d.key = 'standard'
                """, Ct);
        }, Ct));
        var change = await Change(term: iso);
        Assert.False(await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.FootprintMatch).SingleAsync(Ct)));
        var added = Guid.CreateVersion7();
        await app.Db(async db =>
        {
            db.FootprintTerms.Add(new Data.Entities.FootprintTerm { Id = added, AddedAt = DateTime.UtcNow, TermId = iso });
            return await db.SaveChangesAsync(Ct);
        });
        try
        {
            var organisation = await app.Db(db => db.Organisations.Select(o => o.Id).SingleAsync(Ct));
            await Handle<FootprintMatching>(await Record(new AuditEntry("footprint.change_approved", "footprint", organisation, "Regulatory scope", "Approved.")));
            Assert.True(await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == change).Select(c => c.FootprintMatch).SingleAsync(Ct)));
            Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.Action == "case.footprint_match_recomputed", Ct)));
        }
        finally
        {
            // The scope is shared by every test: leave it as it was found.
            await app.Db(db => db.FootprintTerms.Where(f => f.Id == added).ExecuteDeleteAsync(Ct));
        }
    }

    private async Task RunJob<TJob>() where TJob : IScheduledJob
    {
        using var scope = app.Services.CreateScope();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var hour = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).Hour;
        await ActivatorUtilities.CreateInstance<TJob>(scope.ServiceProvider, new CasesSettings { ReminderSendHour = hour }).Run(Ct);
    }

    [Fact]
    public async Task Reminders_go_out_once_a_day_at_the_send_hour_for_triage_and_actions()
    {
        var cast = await People();
        var (change, action) = await Implementing(cast);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        var fresh = await Change();
        var due = TimeZoneInfo.ConvertTimeToUtc(today.AddDays(1).ToDateTime(new TimeOnly(12, 0)), zone);
        await app.Db(db => db.Database.ExecuteSqlAsync($"UPDATE change_case SET triage_due_at = {due} WHERE change_id = {fresh}", Ct));
        await app.Db(db => db.Database.ExecuteSqlAsync($"UPDATE action SET due_date = {today.AddDays(-1)} WHERE id = {action}", Ct));

        await RunJob<CaseReminders>();
        await RunJob<CaseReminders>();
        var caseId = await app.Db(db => db.ChangeCases.Where(c => c.ChangeId == fresh).Select(c => c.Id).SingleAsync(Ct));
        var triage = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == caseId && a.Action.StartsWith("case.reminder")).ToListAsync(Ct));
        Assert.Equal("case.reminder_due_soon", Assert.Single(triage).Action);
        var notify = JsonElement.Parse(await app.Db(db => db.OutboxEvents.Where(o => o.AuditEventId == triage[0].Id).Select(o => o.Payload).SingleAsync(Ct))).GetProperty("notify");
        Assert.Contains(notify.GetProperty("candidates").EnumerateArray(), c => c.GetProperty("userId").GetGuid() == cast.Officer.Id);
        var overdue = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == action && a.Action.StartsWith("case.reminder")).ToListAsync(Ct));
        Assert.Equal("case.reminder_overdue", Assert.Single(overdue).Action);
        Assert.Contains($"/watch/{change}", await app.Db(db => db.OutboxEvents.Where(o => o.AuditEventId == overdue[0].Id).Select(o => o.Payload).SingleAsync(Ct)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_action_overdue_past_the_threshold_escalates_once_with_the_department_head()
    {
        var cast = await People();
        var (_, action) = await Implementing(cast);
        var head = await app.Person("reader");
        await app.Db(async db =>
        {
            var unit = new Data.Entities.OrgUnit { Id = Guid.CreateVersion7(), Kind = "department", Name = "Markets", OrgNumber = "", Lei = "", CountryCode = "SE", Active = true, Version = 1, HeadUserId = head.Id };
            db.OrgUnits.Add(unit);
            var team = await db.Teams.AsTracking().SingleAsync(t => t.Key == "compliance", Ct);
            team.OrgUnitId = unit.Id;
            db.TeamMembers.Add(new Data.Entities.TeamMember { Id = Guid.CreateVersion7(), TeamId = team.Id, UserId = cast.Owner.Id });
            return await db.SaveChangesAsync(Ct);
        });
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        await app.Db(db => db.Database.ExecuteSqlAsync($"UPDATE action SET due_date = {today.AddDays(-4)} WHERE id = {action}", Ct));

        await RunJob<CaseEscalation>();
        await RunJob<CaseEscalation>();
        var escalated = await app.Db(db => db.AuditEvents.Where(a => a.Action == "action.escalated" && a.SubjectId == action).ToListAsync(Ct));
        var row = Assert.Single(escalated);
        var after = JsonElement.Parse(row.After);
        Assert.Equal(4, after.GetProperty("daysOverdue").GetInt32());
        Assert.Equal(head.Id, after.GetProperty("departmentHeadIds")[0].GetGuid());
        Assert.False(after.GetProperty("departmentHeadMissing").GetBoolean());
        Assert.Equal("department_head", after.GetProperty("escalateToRole").GetString());
        Assert.Equal("system", row.ActorType);
    }

    [Fact]
    public async Task Me_counts_the_cases_to_triage_the_ones_owned_and_the_signoffs_waiting_for_someone_else()
    {
        var cast = await People();
        await WaitingForSignoff(cast);
        await Change();
        var officer = (await Ok(cast.Officer, HttpMethod.Get, "/me")).GetProperty("counts");
        Assert.True(officer.GetProperty("triage").GetInt32() >= 1);
        Assert.Equal(0, officer.GetProperty("signoffs").GetInt32());
        Assert.Equal(1, (await Ok(cast.Owner, HttpMethod.Get, "/me")).GetProperty("counts").GetProperty("assignedToMe").GetInt32());
        Assert.True((await Ok(cast.Approver, HttpMethod.Get, "/me")).GetProperty("counts").GetProperty("signoffs").GetInt32() >= 1);
    }
}
