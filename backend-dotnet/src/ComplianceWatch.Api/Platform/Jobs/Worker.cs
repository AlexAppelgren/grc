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
/// Delivers outbox events (playbook 4.3). Rows are claimed with SKIP LOCKED, so several worker
/// instances never deliver one row twice at once. A handler that fails leaves the row for a
/// retry with its attempt count and the error's type, never its message, which may hold content.
/// </summary>
public sealed class OutboxDispatcher(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OutboxDispatcher> log) : BackgroundService
{
    public const int MaxAttempts = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delivered = await DeliverBatch(stoppingToken);
            if (delivered == 0) await Task.Delay(TimeSpan.FromSeconds(2), clock, stoppingToken);
        }
    }

    public async Task<int> DeliverBatch(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var handlers = scope.ServiceProvider.GetServices<IOutboxHandler>()
            .SelectMany(h => h.Topics.Select(t => (Topic: t, Handler: h)))
            .ToLookup(x => x.Topic, x => x.Handler, StringComparer.Ordinal);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.OutboxEvents
            .FromSql($"SELECT * FROM outbox_event WHERE published_at IS NULL AND attempts < {MaxAttempts} ORDER BY created, id LIMIT 50 FOR UPDATE SKIP LOCKED")
            .AsTracking()
            .ToListAsync(ct);
        foreach (var evt in batch)
        {
            try
            {
                foreach (var handler in handlers[evt.Topic]) await handler.Handle(evt, ct);
                evt.PublishedAt = clock.GetUtcNow().UtcDateTime;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                evt.Attempts += 1;
                evt.LastError = e.GetType().Name;
                log.LogWarning("Outbox event {Id} on {Topic} failed with {Error}, attempt {Attempt}", evt.Id, evt.Topic, e.GetType().Name, evt.Attempts);
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return batch.Count;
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
            using (var scope = scopes.CreateScope())
            {
                foreach (var job in scope.ServiceProvider.GetServices<IScheduledJob>())
                    await RunIfDue(job, stoppingToken);
            }
            await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken);
        }
    }

    private async Task RunIfDue(IScheduledJob job, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var locked = await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtext({job.Name})) AS \"Value\"").SingleAsync(ct);
        if (!locked) return;
        var now = clock.GetUtcNow().UtcDateTime;
        var cursor = await db.OutboxCursors.AsTracking().FirstOrDefaultAsync(c => c.Name == job.Name, ct);
        if (cursor is not null && cursor.Updated + job.Every > now) return;
        try
        {
            await job.Run(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogError("Scheduled job {Job} failed with {Error}", job.Name, e.GetType().Name);
        }
        if (cursor is null) db.OutboxCursors.Add(new OutboxCursor { Id = Guid.CreateVersion7(), Name = job.Name, Updated = now });
        else cursor.Updated = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
