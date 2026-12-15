using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Platform.Jobs;

/// <summary>Reacts to outbox events of the named topics: notifications, embeddings, webhooks, agent runs.</summary>
public interface IOutboxHandler
{
    IReadOnlyCollection<string> Topics { get; }
    Task Handle(OutboxEvent evt, CancellationToken ct);
}

/// <summary>A job the worker runs on a fixed interval: reminders, the digest, the purge, the agents' schedules.</summary>
public interface IScheduledJob
{
    string Name { get; }
    TimeSpan Every { get; }
    Task Run(CancellationToken ct);
}

public static class WorkerRegistration
{
    public static IServiceCollection AddWorker(this IServiceCollection services)
    {
        services.AddHostedService<OutboxDispatcher>();
        services.AddHostedService<Scheduler>();
        return services;
    }
}

/// <summary>
/// Delivers outbox events (playbook 4.3, 4.7). Each event is claimed, handled and marked in a
/// transaction and a service scope of its own, so one event's failure or length never touches
/// another: a long handler holds its own row and nothing else. Rows are claimed with SKIP
/// LOCKED, so several loops and several worker instances never deliver one row twice at once.
/// A handler that fails takes back every row it wrote. The event then waits
/// OUTBOX_RETRY_BACKOFF_S, doubled for each failure so far, and after OUTBOX_MAX_ATTEMPTS
/// failures it is left for a person to retry. Only the error's type is kept and logged, never
/// its message, which may hold content. Events are not delivered in order: a handler reads
/// the state it finds.
/// </summary>
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, Settings settings, TimeProvider clock, ILogger<OutboxDispatcher> log) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, settings.OutboxConcurrency).Select(_ => Loop(stoppingToken)));

    private async Task Loop(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                if (!await DeliverNext(stopping)) await Worker.Pause(TimeSpan.FromSeconds(2), clock, stopping);
            }
            catch (Exception e)
            {
                // Whatever the host cut short by stopping is delivered again at the next start.
                if (stopping.IsCancellationRequested) return;
                // An error outside a handler, such as a lost connection: the loop goes on.
                log.LogError(e, "The outbox loop failed with {Error} and goes on after {WaitSeconds} s", e.GetType().Name, settings.WorkerErrorWaitSeconds);
                await Worker.Pause(TimeSpan.FromSeconds(settings.WorkerErrorWaitSeconds), clock, stopping);
            }
        }
    }

    /// <summary>Delivers the oldest event that is due. False when none is.</summary>
    public async Task<bool> DeliverNext(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var evt = (await db.OutboxEvents.FromSql($"""
            SELECT * FROM outbox_event
            WHERE published_at IS NULL AND attempts < {settings.OutboxMaxAttempts} AND (next_attempt_at IS NULL OR next_attempt_at <= {now})
            ORDER BY created, id LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct)).SingleOrDefault();
        if (evt is null) return false;
        using var logScope = log.BeginScope(new Dictionary<string, object?> { ["outboxEventId"] = evt.Id });
        await tx.CreateSavepointAsync("handlers", ct);
        try
        {
            foreach (var handler in scope.ServiceProvider.GetServices<IOutboxHandler>().Where(h => h.Topics.Contains(evt.Topic)))
                await handler.Handle(evt, ct);
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlAsync($"UPDATE outbox_event SET published_at = {clock.GetUtcNow().UtcDateTime}, next_attempt_at = NULL WHERE id = {evt.Id}", ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // The handler's writes go and the claim on the row stays, so the failure is counted under the same lock.
            await tx.RollbackToSavepointAsync("handlers", ct);
            var attempts = evt.Attempts + 1;
            var wait = TimeSpan.FromSeconds(settings.OutboxRetryBackoffSeconds * Math.Pow(2, attempts - 1));
            var error = e.GetType().Name;
            await db.Database.ExecuteSqlAsync(
                $"UPDATE outbox_event SET attempts = {attempts}, last_error = {error}, next_attempt_at = {now + wait} WHERE id = {evt.Id}", ct);
            if (attempts >= settings.OutboxMaxAttempts)
                log.LogError(e, "Outbox event {OutboxEvent} on {Topic} failed {Attempts} times, the last time with {Error}. It is not delivered again until someone retries it",
                    evt.Id, evt.Topic, attempts, error);
            else
                log.LogWarning(e, "Outbox event {OutboxEvent} on {Topic} failed with {Error}, attempt {Attempts}. It is delivered again in {WaitSeconds} s",
                    evt.Id, evt.Topic, error, attempts, wait.TotalSeconds);
        }
        await tx.CommitAsync(ct);
        return true;
    }
}

public static class Worker
{
    /// <summary>Waits, and returns early without an error when the host stops.</summary>
    public static async Task Pause(TimeSpan time, TimeProvider clock, CancellationToken stopping)
    {
        try
        {
            await Task.Delay(time, clock, stopping);
        }
        catch (OperationCanceledException)
        {
            // The host is stopping.
        }
    }

    /// <summary>
    /// Drops what a failed job left in the change tracker after its savepoint was rolled back,
    /// so the next save cannot write it after all.
    /// </summary>
    internal static void Forget(AppDb db, IReadOnlyCollection<object> keep)
    {
        foreach (var entry in db.ChangeTracker.Entries().Where(e => !keep.Contains(e.Entity)).ToList())
            entry.State = EntityState.Detached;
    }
}

/// <summary>
/// Runs each <see cref="IScheduledJob"/> when its interval has passed since its last run,
/// recorded in outbox_cursor by name. A transaction-scoped advisory lock per job means one
/// worker instance runs a job at a time however many are up.
/// </summary>
public sealed class Scheduler(IServiceScopeFactory scopes, TimeProvider clock, ILogger<Scheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await RunDueJobs(stoppingToken);
            await Worker.Pause(TimeSpan.FromSeconds(30), clock, stoppingToken);
        }
    }

    /// <summary>One turn: every job that is due. An error around one job, such as a lost connection, never stops the jobs after it or the next turn.</summary>
    public async Task RunDueJobs(CancellationToken ct)
    {
        List<Type> jobs;
        using (var scope = scopes.CreateScope())
            jobs = scope.ServiceProvider.GetServices<IScheduledJob>().Select(j => j.GetType()).ToList();
        foreach (var job in jobs)
        {
            try
            {
                await RunIfDue(job, ct);
            }
            catch (Exception e)
            {
                if (ct.IsCancellationRequested) return;
                log.LogError(e, "The scheduler could not run {JobType}: {Error}. It tries again at its next turn", job.Name, e.GetType().Name);
            }
        }
    }

    /// <summary>Runs one job if it is due. The job is resolved on the same scope, so it writes through this transaction.</summary>
    public async Task RunIfDue(Type jobType, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var job = scope.ServiceProvider.GetServices<IScheduledJob>().First(j => j.GetType() == jobType);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var locked = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtext({job.Name})) AS \"Value\"").SingleAsync(ct);
        if (!locked) return;
        var now = clock.GetUtcNow().UtcDateTime;
        var cursor = await db.OutboxCursors.AsTracking().FirstOrDefaultAsync(c => c.Name == job.Name, ct);
        if (cursor is not null && cursor.Updated + job.Every > now) return;
        await tx.CreateSavepointAsync("scheduled_job", ct);
        try
        {
            await job.Run(ct);
            await db.SaveChangesAsync(ct);
            await tx.ReleaseSavepointAsync("scheduled_job", ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // A failed run writes nothing; it runs again at its next interval.
            await tx.RollbackToSavepointAsync("scheduled_job", ct);
            Worker.Forget(db, keep: cursor is null ? [] : [cursor]);
            log.LogError(e, "Scheduled job {Job} failed with {Error}", job.Name, e.GetType().Name);
        }
        if (cursor is null) db.OutboxCursors.Add(new OutboxCursor { Id = Guid.CreateVersion7(), Name = job.Name, Updated = now });
        else cursor.Updated = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
