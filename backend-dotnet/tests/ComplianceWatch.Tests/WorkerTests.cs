using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Npgsql;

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

        /// <summary>Commits one piece of work, then fails inside the transaction of the next.</summary>
        public async Task Run(CancellationToken ct)
        {
            await Db.InTransaction(() => Db.Database.ExecuteSqlAsync($"INSERT INTO outbox_cursor (id, name, updated) VALUES ({Guid.CreateVersion7()}, 'job-committed', now()) ON CONFLICT (name) DO NOTHING", ct), ct);
            await Db.InTransaction(() => WriteThenThrow("job-fails", ct), ct);
        }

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

    /// <summary>A job the scheduler cannot record: its name does not fit the cursor's column.</summary>
    private sealed class Unrecordable : IScheduledJob
    {
        public string Name => new('x', 51);
        public TimeSpan Every => TimeSpan.FromMinutes(1);
        public Task Run(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Runs
    {
        public int Count { get; set; }
    }

    /// <summary>Counts its runs and clears its change tracker, as a job does after a refusal.</summary>
    private sealed class Counts(AppDb db, Runs runs) : IScheduledJob
    {
        public string Name => "test.counts";
        public TimeSpan Every => TimeSpan.FromMinutes(1);

        public Task Run(CancellationToken ct)
        {
            if (db.Database.CurrentTransaction is not null) throw new InvalidOperationException("a job runs with no transaction around it");
            db.ChangeTracker.Clear();
            runs.Count++;
            return Task.CompletedTask;
        }
    }

    /// <summary>Holds its event until the test lets it go, as a mass approval holds its own for minutes.</summary>
    private sealed class Slow : IOutboxHandler
    {
        public IReadOnlyCollection<string> Topics => ["test.slow"];
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Handle(OutboxEvent evt, CancellationToken ct)
        {
            Entered.TrySetResult();
            return Release.Task.WaitAsync(ct);
        }
    }

    /// <summary>A clock the test moves, so a wait of minutes takes no time.</summary>
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>The service scopes of a worker whose database connection fails a number of times.</summary>
    private sealed class Flaky(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        public int Failures { get; set; }

        public IServiceScope CreateScope()
        {
            if (Failures <= 0) return inner.CreateScope();
            Failures--;
            throw new NpgsqlException("the connection was lost, with content that must not be logged");
        }
    }

    private sealed record Line(LogLevel Level, string Message, Exception? Error);

    private sealed class Lines : ILoggerProvider, ILogger
    {
        public System.Collections.Concurrent.ConcurrentQueue<Line> Written { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Enqueue(new Line(logLevel, formatter(state, exception), exception));
        public void Dispose() { }
    }

    private static async Task<(ServiceProvider Services, string Database)> Worker(params (string Key, string Value)[] settings)
    {
        var name = $"cw_test_{Guid.NewGuid():N}";
        await TestApp.CreateDatabase(name);
        var url = $"postgres://cw_app:cw-app-dev-only@localhost:5432/{name}";
        var config = new Dictionary<string, string?> { ["CW_ENVIRONMENT"] = "test", ["DATABASE_URL"] = url, ["WORKER_ERROR_WAIT_SECONDS"] = "1" };
        foreach (var (key, value) in settings) config[key] = value;
        var services = new ServiceCollection();
        services.AddSingleton<Lines>();
        services.AddLogging(logging => logging.Services.AddSingleton<ILoggerProvider>(sp => sp.GetRequiredService<Lines>()));
        services.AddSingleton(Settings.Load(new ConfigurationBuilder().AddInMemoryCollection(config).Build()));
        services.AddSingleton<Clock>();
        services.AddSingleton<TimeProvider>(sp => sp.GetRequiredService<Clock>());
        var dataSource = Database.DataSource(url, iamAuth: false);
        services.AddSingleton(dataSource);
        services.AddDbContext<AppDb>(o => o.UseNpgsql(dataSource, n => n.UseVector()).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        services.AddScoped(sp => new Fails { Db = sp.GetRequiredService<AppDb>() });
        services.AddScoped<IOutboxHandler>(sp => sp.GetRequiredService<Fails>());
        services.AddScoped<IScheduledJob>(sp => sp.GetRequiredService<Fails>());
        services.AddScoped<IOutboxHandler, Works>();
        services.AddScoped<IScheduledJob, Unrecordable>();
        services.AddSingleton<Runs>();
        services.AddScoped<IScheduledJob, Counts>();
        services.AddSingleton<Slow>();
        services.AddSingleton<IOutboxHandler>(sp => sp.GetRequiredService<Slow>());
        services.AddSingleton(sp => new Flaky(sp.GetRequiredService<IServiceScopeFactory>()));
        services.AddSingleton(sp => new OutboxDispatcher(sp.GetRequiredService<Flaky>(), sp.GetRequiredService<Settings>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<OutboxDispatcher>>()));
        services.AddSingleton(sp => new Scheduler(sp.GetRequiredService<Flaky>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<Scheduler>>()));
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

    private static async Task<T> On<T>(ServiceProvider services, Func<AppDb, Task<T>> work)
    {
        using var scope = services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    private static Task<OutboxEvent> Read(ServiceProvider services, Guid id) => On(services, db => db.OutboxEvents.SingleAsync(e => e.Id == id, Ct));

    private static Task<DateTime?> NextAttempt(ServiceProvider services, Guid id) => On(services, db =>
        db.Database.SqlQuery<DateTime?>($"SELECT next_attempt_at AS \"Value\" FROM outbox_event WHERE id = {id}").SingleAsync(Ct));

    [Fact]
    public async Task A_failed_handler_takes_back_what_it_wrote_and_another_event_is_delivered_all_the_same()
    {
        var (services, name) = await Worker();
        try
        {
            var failing = await On(services, db => Event(db, "test.fails"));
            var working = await On(services, db => Event(db, "test.works"));
            var dispatcher = services.GetRequiredService<OutboxDispatcher>();

            Assert.True(await dispatcher.DeliverNext(Ct));
            Assert.True(await dispatcher.DeliverNext(Ct));
            Assert.False(await dispatcher.DeliverNext(Ct));

            var cursors = await On(services, db => db.OutboxCursors.Select(c => c.Name).ToListAsync(Ct));
            Assert.DoesNotContain(cursors, c => c.StartsWith("fails-", StringComparison.Ordinal));
            Assert.Contains($"works-{working}", cursors);
            var failed = await Read(services, failing);
            Assert.Null(failed.PublishedAt);
            Assert.Equal(1, failed.Attempts);
            Assert.Equal(nameof(InvalidOperationException), failed.LastError);
            Assert.NotNull((await Read(services, working)).PublishedAt);
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public async Task A_failed_event_waits_twice_as_long_after_each_failure_and_is_given_up_with_an_error_line_at_the_cap()
    {
        var (services, name) = await Worker(("OUTBOX_RETRY_BACKOFF_S", "60"), ("OUTBOX_MAX_ATTEMPTS", "3"));
        try
        {
            var clock = services.GetRequiredService<Clock>();
            var dispatcher = services.GetRequiredService<OutboxDispatcher>();
            var failing = await On(services, db => Event(db, "test.fails"));
            var start = clock.Now;

            // First failure: the event waits 60 seconds, and nothing claims it before.
            Assert.True(await dispatcher.DeliverNext(Ct));
            Assert.Equal(start.UtcDateTime.AddSeconds(60), (await NextAttempt(services, failing))!.Value, TimeSpan.FromMilliseconds(1));
            Assert.False(await dispatcher.DeliverNext(Ct));
            clock.Now = start.AddSeconds(59);
            Assert.False(await dispatcher.DeliverNext(Ct));

            // Second failure: 120 seconds from then.
            clock.Now = start.AddSeconds(60);
            Assert.True(await dispatcher.DeliverNext(Ct));
            Assert.Equal(2, (await Read(services, failing)).Attempts);
            clock.Now = start.AddSeconds(60 + 119);
            Assert.False(await dispatcher.DeliverNext(Ct));
            Assert.DoesNotContain(services.GetRequiredService<Lines>().Written, l => l.Level == LogLevel.Error);

            // Third failure is the cap: an Error line names the event, and it is never claimed again.
            clock.Now = start.AddSeconds(60 + 120);
            Assert.True(await dispatcher.DeliverNext(Ct));
            Assert.Equal(3, (await Read(services, failing)).Attempts);
            var error = Assert.Single(services.GetRequiredService<Lines>().Written, l => l.Level == LogLevel.Error);
            Assert.Contains(failing.ToString(), error.Message, StringComparison.Ordinal);
            Assert.Contains("test.fails", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("content that must not be logged", error.Message, StringComparison.Ordinal);
            clock.Now = start.AddDays(365);
            Assert.False(await dispatcher.DeliverNext(Ct));
            Assert.Null((await Read(services, failing)).PublishedAt);
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public async Task A_handler_that_runs_for_minutes_holds_its_own_event_and_no_other()
    {
        var (services, name) = await Worker();
        try
        {
            var dispatcher = services.GetRequiredService<OutboxDispatcher>();
            var slow = services.GetRequiredService<Slow>();
            var held = await On(services, db => Event(db, "test.slow"));
            var holding = dispatcher.DeliverNext(Ct);
            await slow.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

            // A second loop delivers and commits the next event while the first is still held.
            var working = await On(services, db => Event(db, "test.works"));
            Assert.True(await dispatcher.DeliverNext(Ct));
            Assert.NotNull((await Read(services, working)).PublishedAt);
            Assert.Contains($"works-{working}", await On(services, db => db.OutboxCursors.Select(c => c.Name).ToListAsync(Ct)));
            Assert.Null((await Read(services, held)).PublishedAt);
            Assert.False(await dispatcher.DeliverNext(Ct));

            slow.Release.SetResult();
            Assert.True(await holding);
            Assert.NotNull((await Read(services, held)).PublishedAt);
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public async Task A_lost_connection_does_not_stop_the_outbox_loop()
    {
        var (services, name) = await Worker(("OUTBOX_CONCURRENCY", "1"));
        try
        {
            var working = await On(services, db => Event(db, "test.works"));
            services.GetRequiredService<Flaky>().Failures = 2;
            var dispatcher = services.GetRequiredService<OutboxDispatcher>();

            await dispatcher.StartAsync(Ct);
            var until = DateTime.UtcNow.AddSeconds(30);
            while ((await Read(services, working)).PublishedAt is null && DateTime.UtcNow < until) await Task.Delay(100, Ct);
            await dispatcher.StopAsync(Ct);

            Assert.NotNull((await Read(services, working)).PublishedAt);
            Assert.True(dispatcher.ExecuteTask!.IsCompletedSuccessfully);
            var errors = services.GetRequiredService<Lines>().Written.Where(l => l.Level == LogLevel.Error).ToList();
            Assert.Equal(2, errors.Count);
            Assert.All(errors, e => Assert.DoesNotContain("content that must not be logged", e.Message, StringComparison.Ordinal));
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    private sealed record Cursor(string Name, DateTime Updated, DateTime? LastOkAt, string LastError, DateTime? LastErrorAt);

    private static Task<List<Cursor>> Cursors(ServiceProvider services) => On(services, db => db.Database.SqlQuery<Cursor>(
        $"SELECT name AS \"Name\", updated AS \"Updated\", last_ok_at AS \"LastOkAt\", last_error AS \"LastError\", last_error_at AS \"LastErrorAt\" FROM outbox_cursor ORDER BY name").ToListAsync(Ct));

    [Fact]
    public async Task A_failed_scheduled_job_keeps_what_it_committed_takes_back_its_open_transaction_and_its_interval_still_starts()
    {
        var (services, name) = await Worker();
        try
        {
            var clock = services.GetRequiredService<Clock>();
            var scheduler = services.GetRequiredService<Scheduler>();

            await scheduler.RunIfDue(typeof(Fails), Ct);

            var cursors = await Cursors(services);
            Assert.Equal(["job-committed", "test.fails"], cursors.Select(c => c.Name));
            var cursor = cursors.Single(c => c.Name == "test.fails");
            Assert.Equal(clock.Now.UtcDateTime, cursor.Updated, TimeSpan.FromMilliseconds(1));
            Assert.Null(cursor.LastOkAt);
            Assert.Equal(nameof(InvalidOperationException), cursor.LastError);
            Assert.NotNull(cursor.LastErrorAt);
            var line = Assert.Single(services.GetRequiredService<Lines>().Written, l => l.Level == LogLevel.Error);
            Assert.Contains("test.fails", line.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("content that must not be logged", line.Message, StringComparison.Ordinal);

            // Its interval started with the failed run: it is not run again before a minute has passed.
            await scheduler.RunIfDue(typeof(Fails), Ct);
            Assert.Single(services.GetRequiredService<Lines>().Written, l => l.Level == LogLevel.Error);
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public async Task A_job_that_fails_and_a_job_the_scheduler_cannot_record_do_not_stop_the_next_and_its_cursor_moves()
    {
        var (services, name) = await Worker();
        try
        {
            var clock = services.GetRequiredService<Clock>();
            var scheduler = services.GetRequiredService<Scheduler>();
            var runs = services.GetRequiredService<Runs>();
            var start = clock.Now;

            // One turn: the first job throws, the second cannot be recorded, the third runs all the same.
            await scheduler.RunDueJobs(Ct);
            Assert.Equal(1, runs.Count);
            var errors = services.GetRequiredService<Lines>().Written.Where(l => l.Level == LogLevel.Error).Select(l => l.Message).ToList();
            Assert.Single(errors, e => e.StartsWith("Scheduled job test.fails failed", StringComparison.Ordinal));
            Assert.Single(errors, e => e.StartsWith("The scheduler could not run Unrecordable", StringComparison.Ordinal));
            var first = (await Cursors(services)).Single(c => c.Name == "test.counts");
            Assert.Equal(start.UtcDateTime, first.Updated, TimeSpan.FromMilliseconds(1));
            Assert.NotNull(first.LastOkAt);
            Assert.Equal(("", null), (first.LastError, first.LastErrorAt));

            // Not due again within its minute.
            clock.Now = start.AddSeconds(59);
            await scheduler.RunDueJobs(Ct);
            Assert.Equal(1, runs.Count);

            // Due after it, and the cursor moves although the job cleared its change tracker, so the turn after finds it not due.
            clock.Now = start.AddSeconds(60);
            await scheduler.RunDueJobs(Ct);
            Assert.Equal(2, runs.Count);
            Assert.Equal(start.UtcDateTime.AddSeconds(60), (await Cursors(services)).Single(c => c.Name == "test.counts").Updated, TimeSpan.FromMilliseconds(1));
            clock.Now = start.AddSeconds(90);
            await scheduler.RunDueJobs(Ct);
            Assert.Equal(2, runs.Count);

            // The failing job keeps when it last failed; a job keeps its last error after a later success.
            var failing = (await Cursors(services)).Single(c => c.Name == "test.fails");
            Assert.Equal(nameof(InvalidOperationException), failing.LastError);
            Assert.Null(failing.LastOkAt);
        }
        finally
        {
            await services.DisposeAsync();
            await TestApp.DropDatabase(name);
        }
    }

    [Fact]
    public void A_log_line_carries_Cloud_Loggings_severity_where_it_was_written_and_an_exceptions_frames_but_never_its_message()
    {
        var writer = new StringWriter();
        var state = new List<KeyValuePair<string, object?>> { new("Topic", "case.moved"), new("{OriginalFormat}", "Event on {Topic} failed") };
        Exception thrown;
        try { throw new InvalidOperationException("Board minutes for Q3", Thrown("duplicate key (title)=(Board minutes)")); }
        catch (InvalidOperationException e) { thrown = e; }
        var entry = new LogEntry<List<KeyValuePair<string, object?>>>(
            LogLevel.Error, "ComplianceWatch.Worker", new EventId(0), state, thrown, (_, _) => "Event on case.moved failed");
        var scopes = new LoggerExternalScopeProvider();
        using var request = scopes.Push(new Dictionary<string, object?> { ["requestId"] = "req-1", ["RequestPath"] = "/api/v1/cases/Board minutes" });
        using var job = scopes.Push(new Dictionary<string, object?> { ["job"] = "collab.reminders", ["Topic"] = "a scope never replaces the entry's own value" });
        using var words = scopes.Push("Board minutes");

        new CloudLogFormatter().Write(entry, scopes, writer);

        var line = JsonElement.Parse(writer.ToString());
        Assert.Equal("ERROR", line.GetProperty("severity").GetString());
        Assert.Equal("Event on case.moved failed", line.GetProperty("message").GetString());
        Assert.Equal("case.moved", line.GetProperty("Topic").GetString());
        Assert.Equal("req-1", line.GetProperty("requestId").GetString());
        Assert.Equal("collab.reminders", line.GetProperty("job").GetString());
        Assert.Equal(nameof(InvalidOperationException), line.GetProperty("error").GetString());
        var frames = line.GetProperty("stack_trace").GetString()!;
        Assert.StartsWith("System.InvalidOperationException\n   at ComplianceWatch.Tests.WorkerTests.", frames, StringComparison.Ordinal);
        Assert.Contains("System.FormatException\n   at ComplianceWatch.Tests.WorkerTests.Thrown", frames, StringComparison.Ordinal);
        Assert.DoesNotContain("Board minutes", writer.ToString(), StringComparison.Ordinal);
        Assert.False(line.TryGetProperty("RequestPath", out _));
    }

    private static FormatException Thrown(string message)
    {
        try { throw new FormatException(message); }
        catch (FormatException e) { return e; }
    }
}
