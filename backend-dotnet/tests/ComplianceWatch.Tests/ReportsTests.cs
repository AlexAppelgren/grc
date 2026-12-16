using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Modules.Reports;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ComplianceWatch.Tests;

/// <summary>REP-S2 and REP-S3 (backend/apps/reports/app.md), and the stand-in mail outbox (backend/apps/shared).</summary>
public sealed class ReportsTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task REP_S3_an_export_needs_a_step_up_and_a_kind_nobody_built_answers_501_and_writes_nothing()
    {
        var officer = await app.Person("compliance_officer");
        var noStepUp = await officer.Client.PostAsJsonAsync("/api/v1/exports", new { kind = "cases", format = "csv" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, noStepUp.StatusCode);
        Assert.Equal("step_up_required", (await noStepUp.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());

        await officer.StepUp();
        var notBuilt = await officer.Client.PostAsJsonAsync("/api/v1/exports", new { kind = "cases", format = "csv" }, Ct);
        Assert.Equal(HttpStatusCode.NotImplemented, notBuilt.StatusCode);
        Assert.Equal("not_built", (await notBuilt.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        Assert.False(await app.Db(db => db.ExportJobs.AnyAsync(j => j.RequestedById == officer.Id, Ct)));

        var owner = await app.Person("owner");
        var denied = await owner.Client.GetAsync("/api/v1/exports", Ct);
        Assert.Equal("exports.create", (await denied.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task REP_S2_an_export_is_built_by_the_worker_downloaded_with_an_audit_row_and_refused_once_expired()
    {
        var officer = await app.Person("compliance_officer");
        await officer.StepUp();
        var host = ExtendedHost.For(app);
        var client = host.CreateClient();
        foreach (var header in officer.Client.DefaultRequestHeaders) client.DefaultRequestHeaders.Add(header.Key, header.Value);

        Assert.Equal("format_not_offered", (await (await client.PostAsJsonAsync("/api/v1/exports", new { kind = "inventory", format = "pdf" }, Ct))
            .Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        var accepted = await client.PostAsJsonAsync("/api/v1/exports", new { kind = "inventory", format = "json" }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var job = await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("queued", job.GetProperty("status").GetString());
        var id = job.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"/api/v1/exports/{id}/download", Ct)).StatusCode);

        var requested = await app.Db(db => db.AuditEvents.SingleAsync(a => a.SubjectId == id && a.Action == "export.requested", Ct));
        Assert.NotNull(requested.StepUpEventId);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var evt = await db.OutboxEvents.SingleAsync(o => o.AuditEventId == requested.Id && o.Topic == "export.requested", Ct);
            await using var tx = await db.Database.BeginTransactionAsync(Ct);
            foreach (var handler in scope.ServiceProvider.GetServices<IOutboxHandler>().Where(h => h.Topics.Contains(evt.Topic)))
                await handler.Handle(evt, Ct);
            await tx.CommitAsync(Ct);
        }

        var built = await client.GetFromJsonAsync<JsonElement>($"/api/v1/exports/{id}", Ct);
        Assert.Equal("succeeded", built.GetProperty("status").GetString());
        var file = await client.GetAsync($"/api/v1/exports/{id}/download", Ct);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("no-store", file.Headers.CacheControl?.ToString());
        var bytes = await file.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(built.GetProperty("contentHash").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        await client.GetAsync($"/api/v1/exports/{id}/download", Ct);
        var downloads = await app.Db(db => db.AuditEvents.Where(a => a.SubjectId == id && a.Action == "export.downloaded").Select(a => a.After).ToListAsync(Ct));
        Assert.Equal(2, downloads.Count);
        Assert.Single(downloads, d => d.Contains("\"firstDownload\": true", StringComparison.Ordinal) || d.Contains("\"firstDownload\":true", StringComparison.Ordinal));
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.SubjectId == id && a.Action == "export.succeeded" && a.ActorType == "system", Ct)));

        await app.Db(db => db.ExportJobs.Where(j => j.Id == id).ExecuteUpdateAsync(u => u.SetProperty(j => j.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)), Ct));
        var expired = await client.GetAsync($"/api/v1/exports/{id}/download", Ct);
        Assert.Equal("export_expired", (await expired.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task REP_S2_a_file_that_cannot_be_deleted_keeps_its_export_and_holds_up_no_other()
    {
        var (_, stuck) = await Built("inventory", "json");
        var (_, next) = await Built("inventory", "json");
        var keys = await app.Db(db => db.ExportJobs.Where(j => j.Id == stuck || j.Id == next).ToDictionaryAsync(j => j.Id, j => j.StorageKey!, Ct));
        // The undeletable file expired first, so the sweep comes to it first.
        await app.Db(db => db.ExportJobs.Where(j => j.Id == stuck).ExecuteUpdateAsync(u => u.SetProperty(j => j.ExpiresAt, DateTime.UtcNow.AddHours(-2)), Ct));
        await app.Db(db => db.ExportJobs.Where(j => j.Id == next).ExecuteUpdateAsync(u => u.SetProperty(j => j.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)), Ct));
        var storage = app.Services.GetRequiredService<IObjectStorage>();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IObjectStorage>(new Undeletable(storage, keys[stuck]))));

        using (var scope = host.Services.CreateScope())
            await scope.ServiceProvider.GetServices<IScheduledJob>().OfType<ExpiredExports>().Single().Run(Ct);

        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.SubjectId == next && a.Action == ExpiredExports.Deleted, Ct)));
        await Assert.ThrowsAsync<FileNotFoundException>(() => storage.Get(keys[next], Ct));
        // The file that would not go keeps its export: no audit row, and the next run tries it again.
        Assert.False(await app.Db(db => db.AuditEvents.AnyAsync(a => a.SubjectId == stuck && a.Action == ExpiredExports.Deleted, Ct)));
        await (await storage.Get(keys[stuck], Ct)).DisposeAsync();
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetServices<IScheduledJob>().OfType<ExpiredExports>().Single().Run(Ct);
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.SubjectId == stuck && a.Action == ExpiredExports.Deleted, Ct)));
    }

    /// <summary>Storage that refuses to delete one file, as a bucket's retention policy or a lost permission would.</summary>
    private sealed class Undeletable(IObjectStorage inner, string key) : IObjectStorage
    {
        public Task Put(string k, Stream content, string contentType, CancellationToken ct) => inner.Put(k, content, contentType, ct);
        public Task<Stream> Get(string k, CancellationToken ct) => inner.Get(k, ct);
        public Task Delete(string k, CancellationToken ct) =>
            k == key ? throw new Google.GoogleApiException("storage", "The object is under a retention policy.") { HttpStatusCode = HttpStatusCode.Forbidden } : inner.Delete(k, ct);
    }

    /// <summary>Asks for an export on the extended host and delivers its event to the runner, as the worker does.</summary>
    private async Task<(HttpClient Client, Guid Id)> Built(string kind, string format)
    {
        var officer = await app.Person("compliance_officer");
        await officer.StepUp();
        var host = ExtendedHost.For(app);
        var client = host.CreateClient();
        foreach (var header in officer.Client.DefaultRequestHeaders) client.DefaultRequestHeaders.Add(header.Key, header.Value);
        var accepted = await client.PostAsJsonAsync("/api/v1/exports", new { kind, format }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var id = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var evt = await db.OutboxEvents.SingleAsync(o => o.Topic == "export.requested" && o.AuditEvent.SubjectId == id, Ct);
        await scope.ServiceProvider.GetServices<IOutboxHandler>().OfType<ExportRunner>().Single().Handle(evt, Ct);
        return (client, id);
    }

    [Fact]
    public async Task REP_S2_a_build_that_breaks_fails_the_job_with_a_reason_and_never_leaves_it_queued()
    {
        // The builder's query fails, which aborts the transaction it ran in; the failure is written all the same.
        var (client, id) = await Built("configuration", "json");
        var job = await client.GetFromJsonAsync<JsonElement>($"/api/v1/exports/{id}", Ct);
        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal(ExportRunner.Unbuilt, job.GetProperty("error").GetString());
        Assert.NotEqual(JsonValueKind.Null, job.GetProperty("completedAt").ValueKind);
        Assert.True(await app.Db(db => db.AuditEvents.AnyAsync(a => a.SubjectId == id && a.Action == "export.failed" && a.ActorType == "system", Ct)));
        var download = await client.GetAsync($"/api/v1/exports/{id}/download", Ct);
        Assert.Equal("export_not_ready", (await download.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task REP_S2_an_expired_export_loses_its_file_once_and_keeps_its_row()
    {
        var (client, id) = await Built("inventory", "json");
        var storage = app.Services.GetRequiredService<Platform.Adapters.IObjectStorage>();
        var key = await app.Db(db => db.ExportJobs.Where(j => j.Id == id).Select(j => j.StorageKey).SingleAsync(Ct));
        async Task Sweep()
        {
            using var scope = app.Services.CreateScope();
            await scope.ServiceProvider.GetServices<IScheduledJob>().OfType<ExpiredExports>().Single().Run(Ct);
        }

        await Sweep();
        await (await storage.Get(key!, Ct)).DisposeAsync(); // not expired: the file stays

        await app.Db(db => db.ExportJobs.Where(j => j.Id == id).ExecuteUpdateAsync(u => u.SetProperty(j => j.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)), Ct));
        await Sweep();
        await Sweep();
        await Assert.ThrowsAsync<FileNotFoundException>(() => storage.Get(key!, Ct));
        var deleted = await app.Db(db => db.AuditEvents.SingleAsync(a => a.SubjectId == id && a.Action == ExpiredExports.Deleted, Ct));
        Assert.Equal("system", deleted.ActorType);
        var job = await client.GetFromJsonAsync<JsonElement>($"/api/v1/exports/{id}", Ct);
        Assert.Equal("succeeded", job.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, job.GetProperty("contentHash").ValueKind);
        var expired = await client.GetAsync($"/api/v1/exports/{id}/download", Ct);
        Assert.Equal("export_expired", (await expired.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_mail_outbox_is_not_found_outside_end_to_end_test_mode()
    {
        var anyone = app.CreateClient();
        var response = await anyone.GetAsync("/api/v1/e2e/mail-outbox", Ct);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }
}
