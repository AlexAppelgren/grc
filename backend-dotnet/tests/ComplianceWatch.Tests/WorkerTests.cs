using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;

namespace ComplianceWatch.Tests;

/// <summary>
/// The worker's delivery and scheduling on a database of their own, because the dispatcher
/// claims every unpublished event and the shared database holds other tests' events.
/// </summary>
public sealed class WorkerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Fails : IOutboxHandler, IScheduledJob
    {
        public IReadOnlyCollection<string> Topics => ["test.fails"];
        public string Name => "test.fails";
        public TimeSpan Every => TimeSpan.FromMinutes(1);
        public required AppDb Db { get; init; }

        public Task Handle(OutboxEvent evt, CancellationToken ct) => WriteThenThrow($"fails-{evt.Id}", ct);
        public Task Run(CancellationToken ct) => WriteThenThrow("job-fails", ct);

        private async Task WriteThenThrow(string name, CancellationToken ct)
        {
            Db.OutboxCursors.Add(new OutboxCursor { Id = Guid.CreateVersion7(), Name = name + "-tracked", Updated = DateTime.UtcNow });
            await Db.Database.ExecuteSqlAsync($"INSERT INTO outbox_cursor (id, name, updated) VALUES ({Guid.CreateVersion7()}, {name + "-sql"}, now())", ct);
            await Db.SaveChangesAsync(ct);
            throw new InvalidOperationException("content that must not be logged");
        }
    }

    private sealed class Works(AppDb db) : IOutboxHandler
    {
        public IReadOnlyCollection<string> Topics => ["test.works"];

        public Task Handle(OutboxEvent evt, CancellationToken ct)
        {
            db.OutboxCursors.Add(new OutboxCursor { Id = Guid.CreateVersion7(), Name = $"works-{evt.Id}", Updated = DateTime.UtcNow });
            return Task.CompletedTask;
        }
    }

    private static async Task<(ServiceProvider Services, string Database)> Worker()
    {
        var name = $"cw_test_{Guid.NewGuid():N}";
        await TestApp.CreateDatabase(name);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        var dataSource = Database.DataSource($"postgres://cw_app:cw-app-dev-only@localhost:5432/{name}", iamAuth: false);
        services.AddSingleton(dataSource);
        services.AddDbContext<AppDb>(o => o.UseNpgsql(dataSource, n => n.UseVector()).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        services.AddScoped(sp => new Fails { Db = sp.GetRequiredService<AppDb>() });
        services.AddScoped<IOutboxHandler>(sp => sp.GetRequiredService<Fails>());
        services.AddScoped<IScheduledJob>(sp => sp.GetRequiredService<Fails>());
        services.AddScoped<IOutboxHandler, Works>();
        services.AddSingleton<OutboxDispatcher>();
        services.AddSingleton<Scheduler>();
        return (services.BuildServiceProvider(), name);
    }

    private static async Task<Guid> Event(AppDb db, string topic)
    {
        var audit = new AuditEvent
        {
            Id = Guid.CreateVersion7(), ActorType = "system", ActorLabel = "test", Action = "test.event", SubjectType = "test",
            SubjectTitle = "", Summary = "", Before = "{}", After = "{}", RequestId = "", Created = DateTime.UtcNow,
        };
        var evt = new OutboxEvent { Id = Guid.CreateVersion7(), Topic = topic, Payload = "{}", Created = DateTime.UtcNow, LastError = "", AuditEventId = audit.Id };
        db.AuditEvents.Add(audit);
        db.OutboxEvents.Add(evt);
        await db.SaveChangesAsync(Ct);
        return evt.Id;
    }

    [Fact]
    public async Task A_failed_handler_takes_back_what_it_wrote_and_the_rest_of_the_batch_is_delivered()
    {
        var (services, name) = await Worker();
        try
        {
            Guid failing, working;
            using (var scope = services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                failing = await Event(db, "test.fails");
                working = await Event(db, "test.works");
            }

            Assert.Equal(2, await services.GetRequiredService<OutboxDispatcher>().DeliverBatch(Ct));

            using (var scope = services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var cursors = await db.OutboxCursors.Select(c => c.Name).ToListAsync(Ct);
                Assert.DoesNotContain(cursors, c => c.StartsWith("fails-", StringComparison.Ordinal));
                Assert.Contains($"works-{working}", cursors);
                var failed = await db.OutboxEvents.SingleAsync(e => e.Id == failing, Ct);
                Assert.Null(failed.PublishedAt);
                Assert.Equal(1, failed.Attempts);
                Assert.Equal(nameof(InvalidOperationException), failed.LastError);
                Assert.NotNull((await db.OutboxEvents.SingleAsync(e => e.Id == working, Ct)).PublishedAt);
            }
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public async Task A_failed_scheduled_job_writes_nothing_and_its_interval_still_starts()
    {
        var (services, name) = await Worker();
        try
        {
            await services.GetRequiredService<Scheduler>().RunIfDue(typeof(Fails), Ct);

            using var scope = services.CreateScope();
            var cursors = await scope.ServiceProvider.GetRequiredService<AppDb>().OutboxCursors.Select(c => c.Name).ToListAsync(Ct);
            Assert.Equal(["test.fails"], cursors);
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public void A_log_line_carries_Cloud_Loggings_severity_and_never_an_exceptions_message()
    {
        var writer = new StringWriter();
        var state = new List<KeyValuePair<string, object?>> { new("Topic", "case.moved"), new("{OriginalFormat}", "Event on {Topic} failed") };
        var entry = new LogEntry<List<KeyValuePair<string, object?>>>(
            LogLevel.Error, "ComplianceWatch.Worker", new EventId(0), state, new InvalidOperationException("Board minutes for Q3"), (_, _) => "Event on case.moved failed");

        new CloudLogFormatter().Write(entry, null, writer);

        var line = JsonElement.Parse(writer.ToString());
        Assert.Equal("ERROR", line.GetProperty("severity").GetString());
        Assert.Equal("Event on case.moved failed", line.GetProperty("message").GetString());
        Assert.Equal("case.moved", line.GetProperty("Topic").GetString());
        Assert.Equal(nameof(InvalidOperationException), line.GetProperty("error").GetString());
        Assert.DoesNotContain("Board minutes", writer.ToString(), StringComparison.Ordinal);
    }
}
