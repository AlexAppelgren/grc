using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using ComplianceWatch.Platform.Jobs;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// The proposals behind Today's "Decide now" panel (identity/me_logic.py): the open proposals
/// the organisation's own people filed, for a holder of proposals.create. Django counted the
/// proposals linked to the bank; with one organisation those are the ones a person filed.
/// </summary>
public sealed class OpenProposalsCounter(AppDb db) : Me.IMeCounter
{
    public async Task<IReadOnlyDictionary<string, int>> Count(Caller caller, CancellationToken ct) => new Dictionary<string, int>
    {
        ["proposals"] = caller.Has(Permissions.ProposalsCreate)
            ? await db.Proposals.CountAsync(p => p.Status == "open" && p.ProposedByUserId != null, ct)
            : 0,
    };
}

/// <summary>
/// The proposals routes (PRO-01 to PRO-04, INV-07, OWN-03): the only door into the shared library. Filing
/// is open to a person holding `proposals.create` or `library_vocab.manage` and to an agent's machine
/// principal holding `proposals:write`; deciding to a person holding `proposals.review` with a fresh
/// step-up, or to an agent's principal holding `proposals:review` that is bound to another agent definition.
/// </summary>
public sealed class ProposalsModule : IModule
{
    public static void AddServices(IServiceCollection services)
    {
        services.AddSingleton(sp => ProposalsSettings.Load(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<Settings>()));
        services.AddScoped<ProposalChecks>();
        services.AddScoped<ProposalApplier>();
        services.AddScoped<ProposalLogic>();
        services.AddScoped<ProposalReading>();
        services.AddScoped<ProposalBatches>();
        services.AddScoped<ProposalApproveAllRuns>();
        services.AddScoped<LibraryBaseline>();
        services.AddScoped<IScheduledJob, LibraryBaselineFiling>();
        services.AddScoped<LibraryTranslator>();
        services.AddScoped<IScheduledJob, LibraryTranslations>();
        services.AddScoped<IOutboxHandler, ApproveAllHandler>();
        services.AddScoped<Me.IMeCounter, OpenProposalsCounter>();
    }

    private static Guid IdOr404(string value) => Guid.TryParse(value, out var id) ? id : throw Problems.NotFound();

    private static string? IdempotencyKey(HttpContext http) =>
        http.Request.Headers.TryGetValue("Idempotency-Key", out var value) && value.ToString().Length > 0 ? value.ToString() : null;

    private const string ReviewGate =
        "A person holding `proposals.review`, or an agent's machine principal holding the scope `proposals:review` and bound to an agent definition " +
        "(403 `permission_denied` without it, 403 `agent_not_bound` for a principal bound to none). ";

    private const string GatewayFlags =
        "is the address of a page the source gateway fetched under the run named in `agentRunId` and its screen flagged, `riskFlags` holds that flag beside what the screen of the proposal's own text finds, whatever the agent says: " +
        "the app reads its own fetch rows. A machine principal that names no run is held to the pages it asked the gateway for within FETCH_RETENTION_DAYS (90 unless configured). " +
        "Addresses are compared as the gateway stores them (https, lower-case host, no port, no fragment), against the address a fetch asked for and the address it ended at after redirects. " +
        "A proposal whose `riskFlags` is not empty is decided by a person. ";

    public static void MapEndpoints(RouteGroupBuilder api)
    {
        var proposals = api.MapGroup("/proposals").WithTags("Proposals");

        proposals.MapGet("", async (string? status, string? kind, string? targetList, string? origin, bool? notMine, string? order, int? limit, int? offset,
                Caller caller, ProposalLogic logic, ProposalReading reading, Settings settings, CancellationToken ct) =>
            {
                var reviewer = await logic.RequireReviewer(caller, false, ct);
                var page = Paging.Validate(settings, limit, offset);
                var query = logic.Queue(reviewer, status, kind, targetList, origin, notMine ?? false, order);
                var rows = await ProposalLogic.WithPeople(query).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
                return new ProposalPage(await reading.QueueRows(rows, await reading.Order(caller, ct), reviewer, ct), await query.CountAsync(ct));
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("listProposals")
            .WithSummary("See the changes waiting to enter the shared library")
            .WithDescription("The review queue, oldest first unless `order` is `newest`, narrowed by comma-separated `status` and `kind`, by `targetList` (the list or dimension a vocabulary or term proposal changes), by `origin` (`agent` or `user`) and by `notMine`, which leaves out what the reader filed. Each row names the record it would change and whether the reader filed it. The organisation's own records wait in their own queue. "
                + ReviewGate + "Errors: `unknown_key` (422) for an origin or order that is not one, `validation_error` (422) for a limit or offset out of range.");

        proposals.MapPost("", async Task<Results<Created<ProposalRow>, Ok<ProposalRow>>> (ProposalCreateBody body, HttpContext http, Caller caller,
                ProposalLogic logic, CancellationToken ct) =>
            {
                var (proposal, created) = await logic.Create(body, ProposalLogic.RequireProposer(caller), IdempotencyKey(http), false, ct);
                var row = await logic.Reloaded(proposal.Id, ct);
                return created ? TypedResults.Created((string?)null, row) : TypedResults.Ok(row);
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("createProposal")
            .WithSummary("Propose a change to the shared library")
            .WithDescription("Files one change with the source behind every value it would write; nothing in the library changes until a second, independent person or agent approves it. Answers 201 with the new proposal, or 200 with the one an earlier submission with the same `Idempotency-Key` (at most 200 characters) and the same body made. A person needs `proposals.create` or `library_vocab.manage`; an agent's machine principal needs `proposals:write` and names its open run in `agentRunId`. "
                + "When an agent files and `sourceUrl`, a `fieldSources` value or a string of the payload " + GatewayFlags
                + "Errors: `permission_denied` (403), `read_only_credential` (403), `unknown_key` (422) for a kind or key that names nothing, `validation_error` (422) for a malformed payload, `source_missing` (422) for a changed value without its source, `licensed_text` (422) for a standard's text, `run_not_open` (422), `run_budget_exhausted` (422), `not_found` (404) for another principal's run, `idempotency_conflict` (409), `duplicate_key` (409).");

        proposals.MapGet("/approve-all", async (Caller caller, ProposalApproveAllRuns runs, CancellationToken ct) =>
                await runs.State(caller.RequireUserId(), ct))
            .RequirePermission(Permissions.ProposalsReview)
            .WithName("readApproveAllProposals")
            .WithSummary("See how far your approval of every waiting proposal has got")
            .WithDescription("The reader's latest Approve all run as the worker last wrote it: `idle` when none ran in the last PROPOSALS_APPROVE_ALL_KEEP_S seconds, else `running` or `finished` with how many were approved and refused, and the first 20 refusals with their reasons. Needs `proposals.review`. Errors: `permission_denied` (403).");

        proposals.MapPost("/approve-all", async Task<Accepted<ProposalApproveAll>> (ProposalApproveAllBody body, HttpContext http, Caller caller,
                ProposalLogic logic, ProposalApproveAllRuns runs, CancellationToken ct) =>
            {
                var stepUp = Gates.EnforceStepUp(http);
                var reviewer = await logic.RequireReviewer(caller, true, ct);
                if (body.Kind?.Length > 200) throw Problems.Of("validation_error", "Fix these fields: kind.");
                ProposalLogic.ValidatedOrigin(body.Origin);
                return TypedResults.Accepted((string?)null, await runs.Start(reviewer, body.Kind, body.Origin, stepUp, ct));
            })
            .RequirePermission(Permissions.ProposalsReview)
            .RequireStepUp()
            .WithName("approveAllProposals")
            .WithSummary("Approve every waiting proposal")
            .WithDescription("Approves, one by one in the worker, every proposal waiting in the shared queue at this moment under `kind` and `origin`, leaving out the reader's own, flagged ones and batches. Each approval goes through the same four-eyes checks as a single one; a refusal is counted with its reason and the run goes on. It stops when the reader's session is revoked, their account deactivated or `proposals.review` taken away. Answers 202 with the run. Needs `proposals.review` and a fresh step-up. "
                + "Errors: `permission_denied` (403), `step_up_required` (403), `approval_running` (409) while the reader's previous run still runs, `unknown_key` (422) for an origin that is not one.");

        proposals.MapGet("/{proposal_id}", async ([FromRoute(Name = "proposal_id")] string proposalId, Caller caller, ProposalLogic logic,
                ProposalReading reading, CancellationToken ct) =>
            {
                var reviewer = await logic.RequireReviewer(caller, false, ct);
                var proposal = await logic.ById(IdOr404(proposalId), ct);
                return await reading.Detail(proposal, await reading.Order(caller, ct), reviewer, ct);
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("getProposal")
            .WithSummary("Read one proposal as a reviewer decides it")
            .WithDescription("The proposal with the record it changes, the wording it replaces against the wording it proposes, sentence by sentence, the source behind every changed field, and the scope, title, citation and cited provisions before and after. An approved proposal is read against what it replaced. "
                + ReviewGate + "Errors: `not_found` (404).");

        proposals.MapPost("/{proposal_id}/approve", async ([FromRoute(Name = "proposal_id")] string proposalId, ProposalApproveBody body, HttpContext http,
                Caller caller, ProposalLogic logic, CancellationToken ct) =>
            {
                var reviewer = await logic.RequireReviewer(caller, true, ct);
                Guid? stepUp = reviewer.IsAgent ? null : Gates.EnforceStepUp(http);
                if (body.Note.Length > 2000) throw Problems.Of("validation_error", "Fix these fields: note.");
                var proposal = await logic.Approve(IdOr404(proposalId), reviewer, body.Note, body.PayloadOverrides, body.FieldSources, stepUp,
                    body.Decision, body.AgentRunId, false, ct);
                return await logic.Reloaded(proposal.Id, ct);
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("approveProposal")
            .WithSummary("Let a proposed change into the shared library")
            .WithDescription("Applies the proposal to the library in the same transaction, as a new version with its effective date where the record is versioned; nothing is overwritten. A person may correct the payload first, giving the fresh source of every value they change, and approves with a fresh step-up. An agent approves as filed, names the model call behind its decision in `decision` and its open run in `agentRunId`, and the record it writes reads as machine-confirmed, naming both agents. The approver is never the proposer: not the same person, machine principal or agent definition. "
                + ReviewGate + "Errors: `step_up_required` (403), `not_found` (404), `four_eyes_violation` (409), `invalid_transition` (409) for a proposal already decided or a batch, `person_review_required` (409) for a kind, a correction or an organisation's own record an agent may not approve, `risk_flagged` (409) when an agent approves a proposal whose `riskFlags` is not empty, which a person holding `proposals.review` decides with a fresh step-up, `stale_write` (409), `duplicate_key` (409), `validation_error` (422), `source_missing` (422), `run_not_open` (422).");

        proposals.MapPost("/{proposal_id}/reject", async ([FromRoute(Name = "proposal_id")] string proposalId, ProposalRejectBody body,
                Caller caller, ProposalLogic logic, CancellationToken ct) =>
            {
                var reviewer = await logic.RequireReviewer(caller, true, ct);
                if (body.Note.Length > 2000) throw Problems.Of("validation_error", "Fix these fields: note.");
                var proposal = await logic.Reject(IdOr404(proposalId), reviewer, body.RejectionCode, body.Note, body.Decision, body.AgentRunId, false, ct);
                return await logic.Reloaded(proposal.Id, ct);
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("rejectProposal")
            .WithSummary("Refuse a proposed change with a reason")
            .WithDescription("Refuses the proposal with a live reason from the rejection reason list and a note the proposer reads; nothing in the library changes. The reviewer is never the proposer. An agent names the model call behind its decision and its open run, and may reject a proposal whose `riskFlags` is not empty, which it may never approve. "
                + ReviewGate + "Errors: `not_found` (404), `four_eyes_violation` (409), `invalid_transition` (409), `reason_required` (422) without a live reason and a note, `validation_error` (422), `run_not_open` (422).");

        api.MapGet("/tenant/proposals", async (string? status, string? kind, string? targetList, int? limit, int? offset, ProposalLogic logic,
                Settings settings, CancellationToken ct) =>
            {
                var page = await logic.Filtered(status, kind, targetList).OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
                    .Select(p => new TenantProposalRow(p.Id, p.Kind, p.Status, p.Title, p.CreatedAt)).ToPage(Paging.Validate(settings, limit, offset), ct);
                return new TenantProposalPage(page.Items, page.Total);
            })
            .RequirePermission(Permissions.VocabManage)
            .WithTags("Proposals")
            .WithName("listTenantProposals")
            .WithSummary("See how far the organisation's requests to the library have got")
            .WithDescription("The proposals filed in the organisation, oldest first, narrowed by comma-separated `status` and `kind` and by `targetList`: what was asked, how far it got and when. No reviewer, note or payload. Needs `vocab.manage`. Errors: `permission_denied` (403), `validation_error` (422) for a limit or offset out of range.");

        api.MapGet("/library-updates", async (string? kind, bool? outsideFootprint, int? limit, int? offset, Caller caller, ProposalReading reading,
                Settings settings, CancellationToken ct) =>
            {
                var page = Paging.Validate(settings, limit, offset);
                return await reading.Updates(caller, await reading.Order(caller, ct), kind, outsideFootprint ?? false, page.Limit, page.Offset, ct);
            })
            .RequirePermission(Permissions.LibraryRead)
            .WithTags("Proposals")
            .WithName("listLibraryUpdates")
            .WithSummary("See what changed in the library since you last looked")
            .WithDescription("The approved changes applied since the reader's bookmark, or LIBRARY_UPDATES_DEFAULT_DAYS back, grouped by the organisation's own day, newest first, each named by the record it touched, with the version it created and who confirmed it (`agent` for machine-confirmed). A duty outside the organisation's footprint is left out unless `outsideFootprint` is true, and every row says why the footprint would hide it. A record's summary or translations are not listed. Needs `library.read`. Errors: `permission_denied` (403), `validation_error` (422) for a limit or offset out of range.");

        var batches = api.MapGroup("/proposal-batches").WithTags("Proposals");

        batches.MapPost("", async Task<Results<Created<ProposalBatch>, Ok<ProposalBatch>>> (ProposalBatchInput body, HttpContext http, Caller caller,
                ProposalBatches logic, ProposalReading reading, CancellationToken ct) =>
            {
                var (proposal, created) = await logic.Create(body, ProposalLogic.RequireProposer(caller, batch: true), IdempotencyKey(http), ct);
                var batch = await logic.Read(proposal.Id, await reading.Order(caller, ct), ct);
                return created ? TypedResults.Created((string?)null, batch) : TypedResults.Ok(batch);
            })
            .Ungated(UngatedReason.InLogic)
            .WithName("createProposalBatch")
            .WithSummary("Propose one change to many library records")
            .WithDescription("Files a re-tag of many shared obligations as one batch with a row per obligation, each previewed as its scope before and after; nothing changes until a second person decides the rows. Answers 201, or 200 with the batch an earlier submission with the same `Idempotency-Key` and body made. A person needs `proposals.review`; an agent's machine principal needs `proposals:write` and its open run. "
                + "When an agent files and `sourceUrl` or a row's `source` " + GatewayFlags
                + "Errors: `permission_denied` (403), `unknown_key` (422) for a kind, obligation or term that names nothing, `batch_too_large` (422) past PROPOSAL_BATCH_MAX_ROWS, `source_missing` (422), `validation_error` (422), `licensed_text` (422), `run_not_open` (422), `run_budget_exhausted` (422), `idempotency_conflict` (409).");

        batches.MapGet("/{batch_id}", async ([FromRoute(Name = "batch_id")] string batchId, Caller caller, ProposalBatches logic, ProposalReading reading,
                CancellationToken ct) => await logic.Read(IdOr404(batchId), await reading.Order(caller, ct), ct))
            .RequirePermission(Permissions.ProposalsReview)
            .WithName("getProposalBatch")
            .WithSummary("Read a batch with every row and its preview")
            .WithDescription("The batch with each row's scope before and after, its source and its decision; a pending row whose record changed since the batch was filed reads `stale` and can only be rejected. Needs `proposals.review`. Errors: `permission_denied` (403), `not_found` (404).");

        batches.MapPost("/{batch_id}/decide", async ([FromRoute(Name = "batch_id")] string batchId, ProposalBatchDecision body, HttpContext http,
                Caller caller, ProposalLogic proposalsLogic, ProposalBatches logic, ProposalReading reading, CancellationToken ct) =>
            {
                var stepUp = Gates.EnforceStepUp(http);
                var reviewer = await proposalsLogic.RequireReviewer(caller, true, ct);
                var proposal = await logic.Decide(IdOr404(batchId), body, reviewer, stepUp, ct);
                return await logic.Read(proposal.Id, await reading.Order(caller, ct), ct);
            })
            .RequirePermission(Permissions.ProposalsReview)
            .RequireStepUp()
            .WithName("decideProposalBatch")
            .WithSummary("Approve or reject the rows of a batch")
            .WithDescription("Decides named rows and, with `rest`, every other pending row; approved rows are applied to the library in the same transaction. The batch closes when no row is pending. Never the person who asked for it. Needs `proposals.review` and a fresh step-up. "
                + "Errors: `permission_denied` (403), `step_up_required` (403), `not_found` (404), `four_eyes_violation` (409), `invalid_transition` (409) for a decided batch or row, `stale_write` (409) for a row whose record changed, `unknown_key` (422) for a row not in the batch, `reason_required` (422), `validation_error` (422).");

        var own = api.MapGroup("/private-proposals").WithTags("Proposals");

        own.MapGet("", async (int? limit, int? offset, Caller caller, AppDb db, Settings settings, CancellationToken ct) =>
            {
                var page = Paging.Validate(settings, limit, offset);
                var waiting = db.Proposals.Where(p => p.Private && p.Status == "open").OrderBy(p => p.CreatedAt).ThenBy(p => p.Id);
                var rows = await waiting.Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
                return new PrivateProposalPage([.. rows.Select(p => ProposalReading.PrivateRow(p, caller.UserId))], await waiting.CountAsync(ct));
            })
            .RequirePermission(Permissions.PrivateRecordsApprove)
            .WithName("listPrivateProposals")
            .WithSummary("See the proposals of the organisation's own records")
            .WithDescription("Proposals of the organisation's own instruments, obligations and controls waiting for a decision, oldest first, each saying whether the reader filed it. Needs `private_records.approve`. Errors: `permission_denied` (403), `validation_error` (422) for a limit or offset out of range.");

        own.MapPost("/{proposal_id}/approve", async ([FromRoute(Name = "proposal_id")] string proposalId, PrivateProposalApproveBody body, HttpContext http,
                Caller caller, ProposalLogic logic, CancellationToken ct) =>
            {
                var stepUp = Gates.EnforceStepUp(http);
                if (body.Note.Length > 2000) throw Problems.Of("validation_error", "Fix these fields: note.");
                var proposal = await logic.Approve(IdOr404(proposalId), new Reviewer(caller.Actor, caller.RequireUserId(), null, null), body.Note,
                    null, null, stepUp, null, null, true, ct);
                return ProposalReading.PrivateRow(proposal, caller.UserId);
            })
            .RequirePermission(Permissions.PrivateRecordsApprove)
            .RequireStepUp()
            .WithName("approvePrivateProposal")
            .WithSummary("Approve a proposal of the organisation's own records")
            .WithDescription("Writes the organisation's own record the proposal describes, in the same transaction. Never the proposer and never an agent. Needs `private_records.approve` and a fresh step-up. Errors: `permission_denied` (403), `step_up_required` (403), `not_found` (404), `four_eyes_violation` (409), `invalid_transition` (409), `duplicate_key` (409), `validation_error` (422).");

        own.MapPost("/{proposal_id}/reject", async ([FromRoute(Name = "proposal_id")] string proposalId, PrivateProposalRejectBody body,
                Caller caller, ProposalLogic logic, CancellationToken ct) =>
            {
                if (body.Note.Length > 2000) throw Problems.Of("validation_error", "Fix these fields: note.");
                var proposal = await logic.Reject(IdOr404(proposalId), new Reviewer(caller.Actor, caller.RequireUserId(), null, null),
                    body.RejectionCode, body.Note, null, null, true, ct);
                return ProposalReading.PrivateRow(proposal, caller.UserId);
            })
            .RequirePermission(Permissions.PrivateRecordsApprove)
            .WithName("rejectPrivateProposal")
            .WithSummary("Refuse a proposal of the organisation's own records")
            .WithDescription("Refuses it with a live reason and a note the proposer reads; nothing is written. Never the proposer. Needs `private_records.approve`. Errors: `permission_denied` (403), `not_found` (404), `four_eyes_violation` (409), `invalid_transition` (409), `reason_required` (422).");
    }
}
