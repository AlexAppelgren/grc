using System.ComponentModel.DataAnnotations;
using System.ComponentModel;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Me;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Governance;

[Description("A request to switch tenant reach on, and its decision.")]
public sealed record TenantReachRequestRow(
    [property: Description("The request's id.")] Guid Id,
    [property: Description("pending, approved or rejected."), AllowedValues("pending", "approved", "rejected")] string Status,
    [property: Description("Who asked.")] NamedRef RequestedBy,
    [property: Description("When.")] DateTime RequestedAt,
    [property: Description("Who decided, or null while pending."), Optional] NamedRef? DecidedBy,
    [property: Description("When, or null while pending."), Optional] DateTime? DecidedAt,
    [property: Description("The version; send it in If-Match to approve or reject.")] int Version);

[Description("Whether the organisation's register may reach the agents it runs itself.")]
public sealed record TenantReachView(
    [property: Description("Whether reach is on.")] bool Enabled,
    [property: Description("Who last switched it, or null.")] NamedRef? ChangedBy = null,
    [property: Description("When, or null.")] DateTime? ChangedAt = null,
    [property: Description("The request waiting for a second person, or null.")] TenantReachRequestRow? Pending = null);

/// <summary>
/// Tenant reach (ACC-08, D-72, ADR 0057): whether the organisation's own register may reach
/// the agents it runs itself. Four eyes, each with a step-up: one security.manage holder
/// requests, another approves (the check constraint is the database's word). Off takes one.
/// </summary>
public sealed class ReachLogic(AppDb db, Caller caller, Auditor auditor, TimeProvider clock)
{
    private const string Title = "Tenant reach";

    public async Task<TenantReachView> View(CancellationToken ct)
    {
        var state = await db.TenantReaches.Include(r => r.ChangedBy).OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        var pending = await Requests().FirstOrDefaultAsync(r => r.Status == "pending", ct);
        return new TenantReachView(state?.Enabled ?? false, state?.ChangedBy is { } by ? new NamedRef(by.Id, by.Name) : null,
            state?.ChangedAt, pending is null ? null : Row(pending));
    }

    public async Task<TenantReachRequestRow> Request(CancellationToken ct)
    {
        if ((await State(ct)).Enabled) throw Problems.Of("invalid_transition", "Tenant reach is already on.");
        if (await db.TenantReachRequests.AnyAsync(r => r.Status == "pending", ct))
            throw Problems.Of("request_pending", "A request for tenant reach is already waiting for a decision.");
        var uid = caller.RequireUserId();
        var request = new TenantReachRequest
        {
            Id = Guid.CreateVersion7(), RequestedAt = clock.GetUtcNow().UtcDateTime, Status = "pending", Version = 0, RequestedById = uid,
        };
        db.TenantReachRequests.Add(request);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("tenant_reach.requested", "tenant_reach_request", request.Id, Title,
            "Asked to let the register reach the organisation's own agents.", After: new { status = "pending", requestedBy = uid.ToString() }), ct);
        return Row(await Requests().SingleAsync(r => r.Id == request.Id, ct));
    }

    public Task<TenantReachRequestRow> Approve(string requestId, int? expectedVersion, CancellationToken ct) =>
        Decide(requestId, expectedVersion, "approved", ct);

    public Task<TenantReachRequestRow> Reject(string requestId, int? expectedVersion, CancellationToken ct) =>
        Decide(requestId, expectedVersion, "rejected", ct);

    public async Task<TenantReachView> SwitchOff(CancellationToken ct)
    {
        var state = await State(ct);
        if (!state.Enabled) throw Problems.Of("invalid_transition", "Tenant reach is already off.");
        var uid = caller.RequireUserId();
        state.Enabled = false;
        state.ChangedById = uid;
        state.ChangedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("tenant_reach.switched_off", "tenant_reach", state.Id, Title,
            "Switched tenant reach off for every agent access entry.", new { enabled = true }, new { enabled = false, changedBy = uid.ToString() }), ct);
        return await View(ct);
    }

    private async Task<TenantReachRequestRow> Decide(string requestId, int? expectedVersion, string status, CancellationToken ct)
    {
        if (!Guid.TryParse(requestId, out var id)) throw Problems.NotFound();
        var state = await State(ct);
        // Locked, then checked under the lock, so two decisions queue and the second reads the first.
        var request = await db.TenantReachRequests.FromSql($"SELECT * FROM tenant_reach_request WHERE id = {id} FOR UPDATE").AsTracking()
            .SingleOrDefaultAsync(ct) ?? throw Problems.NotFound();
        if (request.Status != "pending") throw Problems.Of("invalid_transition", "This request for tenant reach has already been decided.");
        if (expectedVersion is { } expected) IfMatch.Check(expected, request.Version);
        var uid = caller.RequireUserId();
        if (request.RequestedById == uid)
            throw Problems.Of("four_eyes_violation", "Tenant reach is decided by someone other than the person who asked for it.");
        request.Status = status;
        request.DecidedById = uid;
        request.DecidedAt = clock.GetUtcNow().UtcDateTime;
        request.Version += 1;
        if (status == "approved")
        {
            state.Enabled = true;
            state.RequestId = request.Id;
            state.ChangedById = uid;
            state.ChangedAt = request.DecidedAt;
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry($"tenant_reach.{status}", "tenant_reach_request", request.Id, Title,
            $"Tenant reach request {status}.", new { status = "pending", version = request.Version - 1 },
            new { status, version = request.Version, requestedBy = request.RequestedById.ToString(), decidedBy = uid.ToString() }), ct);
        return Row(await Requests().SingleAsync(r => r.Id == request.Id, ct));
    }

    /// <summary>The one state row, created off on first use and locked, behind the organisation's lock so two first uses queue.</summary>
    private async Task<TenantReach> State(CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM organisation FOR UPDATE", ct);
        var state = await db.TenantReaches.FromSql($"SELECT * FROM tenant_reach FOR UPDATE").AsTracking().OrderBy(r => r.Id).FirstOrDefaultAsync(ct);
        if (state is not null) return state;
        state = new TenantReach { Id = Guid.CreateVersion7(), Enabled = false };
        db.TenantReaches.Add(state);
        await db.SaveChangesAsync(ct);
        return state;
    }

    private IQueryable<TenantReachRequest> Requests() => db.TenantReachRequests.Include(r => r.RequestedBy).Include(r => r.DecidedBy);

    private static TenantReachRequestRow Row(TenantReachRequest r) => new(r.Id, r.Status, new NamedRef(r.RequestedBy.Id, r.RequestedBy.Name),
        r.RequestedAt, r.DecidedBy is { } by ? new NamedRef(by.Id, by.Name) : null, r.DecidedAt, r.Version);
}

/// <summary>"Decide now": the requests for tenant reach a security.manage holder could decide (not their own).</summary>
public sealed class TenantReachCounter(AppDb db) : IMeCounter
{
    public async Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct) =>
        caller.Has(Permissions.SecurityManage)
            ? new Dictionary<string, int>
            {
                ["tenantReachRequests"] = await db.TenantReachRequests.CountAsync(r => r.Status == "pending" && r.RequestedById != caller.UserId, ct),
            }
            : new Dictionary<string, int>();
}
