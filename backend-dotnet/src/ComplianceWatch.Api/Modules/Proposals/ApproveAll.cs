using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// Approve all (PRO-02, D-128): one reviewer's decision to approve every proposal waiting in the shared
/// queue under their filters, carried out by the worker. The reviewer steps up once; `Start` reads the ids
/// waiting at that moment and records the decision with that step-up, whose outbox row starts the worker.
/// Each id is approved through `ProposalLogic.Approve`, the one door, in its own transaction, four eyes
/// checked row by row. Proposals filed during the run, the reviewer's own, flagged ones and batches wait.
/// Progress lives in `proposal_approve_all_run`, one row per reviewer.
/// </summary>
internal sealed class ProposalApproveAllRuns(AppDb db, ProposalLogic logic, Auditor auditor, ProposalsSettings settings, TimeProvider clock)
{
    public const string Topic = "proposal.approve_all_started";
    public const int RefusalsKept = 20;
    public const int ProgressEvery = 10;

    private sealed record RunRow(string Status, int Total, int Approved, int Refused, string Refusals, DateTime StartedAt, DateTime UpdatedAt);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static ProposalApproveAll Idle => new("idle", 0, 0, 0, [], null, null);

    private async Task<RunRow?> Row(Guid userId, CancellationToken ct) =>
        (await db.Database.SqlQuery<RunRow>(
            $"SELECT status AS \"Status\", total AS \"Total\", approved AS \"Approved\", refused AS \"Refused\", refusals::text AS \"Refusals\", started_at AS \"StartedAt\", updated_at AS \"UpdatedAt\" FROM proposal_approve_all_run WHERE user_id = {userId}")
            .ToListAsync(ct)).FirstOrDefault();

    /// <summary>The reviewer's latest run as the worker last wrote it; idle when none ran in the last `PROPOSALS_APPROVE_ALL_KEEP_S` seconds.</summary>
    public async Task<ProposalApproveAll> State(Guid userId, CancellationToken ct)
    {
        var row = await Row(userId, ct);
        if (row is null || row.UpdatedAt < clock.GetUtcNow().UtcDateTime.AddSeconds(-settings.ApproveAllKeepSeconds)) return Idle;
        return new ProposalApproveAll(row.Status, row.Total, row.Approved, row.Refused,
            JsonSerializer.Deserialize<List<ProposalApproveAllRefusal>>(row.Refusals, Web) ?? [], Iso(row.StartedAt), Iso(row.UpdatedAt));
    }

    private static string Iso(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("O", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Read what waits under the filters, record the decision and queue the run. One run per reviewer: a
    /// second start while one is running and not silent past `PROPOSALS_APPROVE_ALL_STALE_S` is 409 `approval_running`.</summary>
    public async Task<ProposalApproveAll> Start(Reviewer reviewer, string? kind, string? origin, Guid stepUp, CancellationToken ct)
    {
        var userId = reviewer.UserId ?? throw Problems.Of("person_review_required", "A person approves every waiting proposal.");
        var current = await Row(userId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (current is { Status: "running" } && current.UpdatedAt >= now.AddSeconds(-settings.ApproveAllStaleSeconds))
            throw Problems.Of("approval_running", "Your approval of every waiting proposal is still running. Wait for it to finish.");
        var waiting = await logic.Queue(reviewer, "open", kind, null, origin, true, "oldest")
            .Where(p => !p.IsBatch).Select(p => new { p.Id, p.RiskFlags }).ToListAsync(ct);
        var ids = waiting.Where(p => p.RiskFlags.Count == 0).Select(p => p.Id).ToList();
        await auditor.Record(new AuditEntry(Topic, ProposalLogic.SubjectType, null, "", $"Started approving all {ids.Count} waiting proposals",
            After: new { count = ids.Count, kind = kind ?? "", origin = origin ?? "" },
            Payload: new { userId = userId.ToString(), ids = ids.Select(id => id.ToString()), stepUpEventId = stepUp.ToString() },
            Actor: reviewer.Actor, StepUpEventId: stepUp), ct);
        await Save(db, userId, ids.Count > 0 ? "running" : "finished", ids.Count, 0, 0, [], now, now, ct);
        return new ProposalApproveAll(ids.Count > 0 ? "running" : "finished", ids.Count, 0, 0, [], Iso(now), Iso(now));
    }

    internal static async Task Save(AppDb db, Guid userId, string status, int total, int approved, int refused,
        List<ProposalApproveAllRefusal> refusals, DateTime startedAt, DateTime now, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(refusals, Web);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO proposal_approve_all_run (user_id, status, total, approved, refused, refusals, started_at, updated_at)
            VALUES ({userId}, {status}, {total}, {approved}, {refused}, {json}::jsonb, {startedAt}, {now})
            ON CONFLICT (user_id) DO UPDATE SET status = EXCLUDED.status, total = EXCLUDED.total, approved = EXCLUDED.approved,
                refused = EXCLUDED.refused, refusals = EXCLUDED.refusals, started_at = EXCLUDED.started_at, updated_at = EXCLUDED.updated_at
            """, ct);
    }
}

/// <summary>
/// The worker's half of Approve all: each listed proposal approved through the one door, one transaction
/// each, as the reviewer who started the run and under the step-up they gave. A refusal is counted, the first
/// twenty with their reasons, and the run goes on. Before the first row and every ten rows it checks the
/// reviewer could still start it, and otherwise stops with `proposal.approve_all_stopped`.
/// </summary>
internal sealed class ApproveAllHandler(IServiceScopeFactory scopes, TimeProvider clock) : IOutboxHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [ProposalApproveAllRuns.Topic];

    private sealed record Started(string UserId, List<string> Ids, string StepUpEventId);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var started = JsonSerializer.Deserialize<Started>(evt.Payload, Web)
                      ?? throw new InvalidOperationException("An approve-all event without its payload.");
        var userId = Guid.Parse(started.UserId);
        var stepUp = Guid.Parse(started.StepUpEventId);
        string name;
        DateTime startedAt;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            name = await db.AppUsers.Where(u => u.Id == userId).Select(u => u.Name).FirstAsync(ct);
            startedAt = (await db.Database.SqlQuery<DateTime>($"SELECT started_at AS \"Value\" FROM proposal_approve_all_run WHERE user_id = {userId}").ToListAsync(ct))
                .DefaultIfEmpty(clock.GetUtcNow().UtcDateTime).First();
        }
        var reviewer = new Reviewer(new Actor(ActorType.User, userId, name), userId, null, null);
        var (approved, refused, refusals) = (0, 0, new List<ProposalApproveAllRefusal>());
        try
        {
            for (var done = 1; done <= started.Ids.Count; done++)
            {
                if ((done - 1) % ProposalApproveAllRuns.ProgressEvery == 0 && await NoLongerAllowed(userId, stepUp, ct) is { Length: > 0 } reason)
                {
                    await InTransaction(async sp => await sp.GetRequiredService<Auditor>().Record(new AuditEntry("proposal.approve_all_stopped",
                        ProposalLogic.SubjectType, null, "", $"Stopped approving all waiting proposals with {started.Ids.Count - done + 1} left",
                        After: new { reason, approved, refused, left = started.Ids.Count - done + 1 }, Actor: reviewer.Actor), ct), ct);
                    break;
                }
                var id = Guid.Parse(started.Ids[done - 1]);
                var title = "";
                try
                {
                    await InTransaction(async sp =>
                    {
                        var logic = sp.GetRequiredService<ProposalLogic>();
                        title = (await logic.ById(id, ct)).Title;
                        await logic.Approve(id, reviewer, "", null, null, stepUp, null, null, false, ct);
                    }, ct);
                    approved++;
                }
                catch (ProblemException problem)
                {
                    refused++;
                    if (refusals.Count < ProposalApproveAllRuns.RefusalsKept) refusals.Add(new ProposalApproveAllRefusal(id.ToString(), title, problem.Code, problem.Detail));
                }
                if (done % ProposalApproveAllRuns.ProgressEvery == 0) await Save("running", started.Ids.Count, approved, refused, refusals, startedAt, userId, ct);
            }
        }
        finally
        {
            await Save("finished", started.Ids.Count, approved, refused, refusals, startedAt, userId, ct);
        }
    }

    private async Task Save(string status, int total, int approved, int refused, List<ProposalApproveAllRefusal> refusals, DateTime startedAt, Guid userId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        await ProposalApproveAllRuns.Save(scope.ServiceProvider.GetRequiredService<AppDb>(), userId, status, total, approved, refused, refusals,
            startedAt, clock.GetUtcNow().UtcDateTime, ct);
    }

    private async Task InTransaction(Func<IServiceProvider, Task> work, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await work(scope.ServiceProvider);
        await tx.CommitAsync(ct);
    }

    /// <summary>Why the reviewer could not start this run now, or "" while they still could: the session they stepped up
    /// in is revoked (`session_revoked`), their account is not active (`account_inactive`), or they no longer hold
    /// `proposals.review` (`permission_revoked`). Read afresh each time.</summary>
    private async Task<string> NoLongerAllowed(Guid userId, Guid stepUp, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var session = await db.StepUpEvents.Where(s => s.Id == stepUp)
            .Join(db.UserSessions, s => s.SessionId, u => u.Id, (s, u) => new { u.UserId, u.RevokedAt }).FirstOrDefaultAsync(ct);
        if (session is null || session.UserId != userId || session.RevokedAt is not null) return "session_revoked";
        if (!await db.AppUsers.AnyAsync(u => u.Id == userId && u.Status == "active" && u.DeactivatedAt == null, ct)) return "account_inactive";
        var person = await CallerLoader.Person(db, userId);
        return person is { } held && held.Permissions.Contains(Permissions.ProposalsReview) ? "" : "permission_revoked";
    }
}
