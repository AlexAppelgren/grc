using AgentDecision = ComplianceWatch.Modules.Watch.AgentDecision;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Agents;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// The proposal door (PRO-01 to PRO-03, AC-PRO1, AC-PRO2): filing a proposal with the source behind
/// every changed value, the review queue a person or an independent agent works, and the decision.
/// Approval applies the payload to the library in the same transaction (ProposalApplier). The approver
/// is never the proposer: the same person, machine principal or agent definition is refused here, and
/// the `proposal_four_eyes` constraint is the database's word on it.
/// </summary>
internal sealed class ProposalLogic(AppDb db, ProposalChecks checks, ProposalApplier applier, Auditor auditor, ProposalsSettings settings, FetchedFlags fetched, TimeProvider clock)
{
    public const string SubjectType = "proposal";
    private static readonly string[] Origins = ["agent", "user"];

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // --- Who may file and who may decide ---

    private static ProblemException Denied(string permission, string detail = "You do not have access to this.") =>
        new(403, "permission_denied", detail) { RequiredPermission = permission };

    /// <summary>Who may put a proposal in the queue: a person with `proposals.create` or `library_vocab.manage`, or a
    /// machine principal with the scope `proposals:write`. A read-only credential never files.</summary>
    public static Proposer RequireProposer(Caller caller, bool batch = false)
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.IsReadOnlyCredential) throw Problems.Of("read_only_credential", "This credential reads only.");
        if (caller.Kind == CallerKind.Machine)
        {
            if (!caller.HasScope(Permissions.Scopes.ProposalsWrite))
                throw Denied(Permissions.Scopes.ProposalsWrite, "This key does not have the scope for that.");
            return new Proposer(caller.Actor, null, caller.MachineId, caller.AgentId);
        }
        var allowed = batch ? caller.Has(Permissions.ProposalsReview) : caller.Has(Permissions.ProposalsCreate) || caller.Has(Permissions.LibraryVocabManage);
        if (!allowed) throw Denied(batch ? Permissions.ProposalsReview : Permissions.ProposalsCreate);
        return new Proposer(caller.Actor, caller.UserId, null, null);
    }

    /// <summary>Who may work the review queue (PRO-S13, PRO-S14, D-62): a person holding `proposals.review`, or a
    /// machine principal holding `proposals:review` and bound to an agent definition (403 `agent_not_bound`
    /// otherwise: four eyes compares agent definitions). A read-only credential never decides.</summary>
    public async Task<Reviewer> RequireReviewer(Caller caller, bool write, CancellationToken ct)
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (write && caller.IsReadOnlyCredential) throw Problems.Of("read_only_credential", "This credential reads only.");
        if (caller.Kind == CallerKind.Machine)
        {
            if (!caller.HasScope(Permissions.Scopes.ProposalsReview))
                throw Denied(Permissions.Scopes.ProposalsReview, "This key does not have the scope for that.");
            if (caller.AgentId is not { } agentId)
                throw new ProblemException(403, "agent_not_bound",
                    "This key is bound to no agent definition, so nothing it confirmed could be told apart from what it proposed.");
            var agent = await db.Agents.Where(a => a.Id == agentId).Select(a => new { a.Key, a.CurrentVersion }).FirstOrDefaultAsync(ct);
            var label = agent is null ? caller.Label : $"{agent.Key} v{agent.CurrentVersion}";
            return new Reviewer(new Actor(ActorType.Agent, agentId, label), null, caller.MachineId, agentId);
        }
        if (!caller.Has(Permissions.ProposalsReview)) throw Denied(Permissions.ProposalsReview);
        return new Reviewer(caller.Actor, caller.UserId, null, null);
    }

    // --- Agent runs (AGT-01, H36, H41) ---

    private static void RefusePersonRun(Guid? userId, Guid? runId)
    {
        if (userId is not null && runId is not null) throw Problems.NotFound();
    }

    /// <summary>The open run of this machine principal named as `runId` (AgentsCore.Owns): none or a closed one is 422 `run_not_open`, another's 404.
    /// A proposer with no principal, which only the app itself builds (the library baseline's command), names
    /// `agentId` instead and finds only a run of that agent which the app runs itself (AgentsCore.InApp). Every
    /// caller over HTTP is a person, whose agent is none and who names no run, or a machine principal.</summary>
    public async Task<AgentRun> RequireOpenRun(Guid? machineId, Guid? runId, CancellationToken ct, Guid? agentId = null)
    {
        if (runId is null)
            throw Problems.Of("run_not_open", "Name the open run this is filed under in agentRunId. Open one with POST /agent-runs first.");
        var run = await db.AgentRuns.FirstOrDefaultAsync(r => r.Id == runId, ct);
        var mine = run is not null && (machineId is { } machine
            ? AgentsCore.Owns(run, machine, agentId)
            : agentId != null && run.MachinePrincipalId == null && run.AgentId == agentId && run.ExternalSessionId == AgentsCore.InApp);
        if (!mine) throw Problems.NotFound();
        if (run!.Status != "running") throw Problems.Of("run_not_open", "That run is closed. Open a run before filing anything against it.");
        return run;
    }

    /// <summary>Refuse one more proposal under a run once it filed `WATCH_RUN_MAX_PROPOSALS` (H41), the run locked first.</summary>
    public async Task Spend(AgentRun run, CancellationToken ct)
    {
        var status = (await db.Database.SqlQueryRaw<string>("SELECT status AS \"Value\" FROM agent_run WHERE id = {0} FOR UPDATE", run.Id).ToListAsync(ct)).FirstOrDefault();
        if (status != "running") throw Problems.Of("run_not_open", "That run is closed. Open a run before filing anything against it.");
        var limit = settings.RunMaxProposals;
        if (await db.Proposals.CountAsync(p => p.AgentRunId == run.Id, ct) >= limit)
            throw Problems.Of("run_budget_exhausted",
                $"This run has filed its {limit} {(limit == 1 ? "proposal" : "proposals")}, the most one run may file. Close it, and a new run files the rest.");
    }

    // --- Filing (PRO-01) ---

    /// <summary>File a proposal, or answer the one an identical earlier submission made: `(proposal, created)`.
    /// `isPrivate` is the server's word, never a request's: the routes file none, the organisation's own agent does.</summary>
    public async Task<(Proposal Proposal, bool Created)> Create(
        ProposalCreateBody body, Proposer proposer, string? idempotencyKey, bool isPrivate, CancellationToken ct)
    {
        AgentRun? run = null;
        RefusePersonRun(proposer.UserId, body.AgentRunId);
        if (proposer.AgentId is not null || body.AgentRunId is not null) run = await RequireOpenRun(proposer.MachineId, body.AgentRunId, ct, proposer.AgentId);
        var kind = ProposalChecks.ValidatedKind(body.Kind);
        if (kind == Kinds.NewRecurringDuty && proposer.UserId is null && proposer.AgentId is null)
            throw Problems.Of("validation_error", "A recurring duty is proposed by a person or an agent, never by a key bound to no agent.");
        ProposalChecks.CheckOwner(kind, isPrivate);
        var payload = await checks.ValidatedPayload(kind, body.Payload?.ToJsonString() ?? "{}", isPrivate, ct);
        await checks.ValidateRecordTarget(kind, body.TargetType, body.TargetId, ct);
        await checks.ValidateAgainstTarget(payload, body.TargetId, ct);
        var sources = (body.FieldSources ?? []).ToDictionary(s => s.Key, s => (s.Value ?? "").Trim());
        await checks.CheckStandardsOfPayload(kind, body.TargetId, payload, sources, body.SourceLabel, ct);
        await checks.CheckFieldSources(payload, sources, ct);
        var sourceUrl = body.SourceUrl.Trim();
        if (Kinds.IsUntargeted(kind) && !TextRules.IsLink(sourceUrl))
            throw Problems.Of("source_missing", "Give sourceUrl, the https link to the authority's page the new record is read from.");
        if (sourceUrl.Length > 0 && !TextRules.IsLink(sourceUrl))
            throw Problems.Of("validation_error", "sourceUrl is an https link to the authority's page, or left out.");
        var effectiveFrom = AgreedEffectiveFrom(payload, body.EffectiveFrom);
        var stored = payload.Json();
        var title = body.Title.Trim();
        if (title.Length == 0) throw Problems.Of("validation_error", "Give the proposal a title.");
        if (!string.IsNullOrEmpty(idempotencyKey))
        {
            if (idempotencyKey.Length > 200) throw Problems.Of("validation_error", "An Idempotency-Key is at most 200 characters.");
            var existing = await Own(proposer).Where(p => p.IdempotencyKey == idempotencyKey).OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).FirstOrDefaultAsync(ct);
            if (existing is not null)
            {
                var same = existing.Kind == kind && existing.Title == title && JsonNode.DeepEquals(JsonNode.Parse(existing.Payload), stored)
                           && existing.TargetType == body.TargetType && existing.TargetId == body.TargetId && existing.Private == isPrivate
                           && JsonNode.DeepEquals(JsonNode.Parse(existing.FieldSources), JsonSerializer.SerializeToNode(sources));
                if (!same) throw Problems.Of("idempotency_conflict", "This Idempotency-Key was already used for a different proposal.");
                await auditor.Record(new AuditEntry("proposal.replayed", SubjectType, existing.Id, existing.Title,
                    "A retried submission answered the proposal it already made.", After: new { idempotencyKey }, Actor: proposer.Actor), ct);
                return (existing, false);
            }
        }
        // The model's name too: the queue shows it as the proposer (AGT-07, H40). And what the source gateway's screen
        // found on a cited page this agent read: the app's own record of the fetch, not the agent's account of it.
        var cited = (await fetched.For(run?.Id, proposer.MachineId, ct)).Of([sourceUrl, .. StringsOf(stored), .. sources.Values]);
        var riskFlags = ContentScreen.ScreenAll([title, body.Model, body.SourceLabel, sourceUrl, .. StringsOf(stored), .. sources.Values])
            .Union(cited).Order(StringComparer.Ordinal).ToList();
        if (run is not null) await Spend(run, ct);
        var proposal = new Proposal
        {
            Id = Guid.CreateVersion7(), Kind = kind, Title = title, Payload = stored.ToJsonString(), FieldSources = JsonSerializer.Serialize(sources),
            TargetType = body.TargetType, TargetId = body.TargetId, ChangeId = body.ChangeId, Model = body.Model, SourceLabel = body.SourceLabel,
            SourceUrl = sourceUrl, RiskFlags = riskFlags, EffectiveFrom = effectiveFrom, Origin = proposer.Origin, AgentRunId = body.AgentRunId,
            ProposedByUserId = proposer.UserId, ProposedByApiKeyId = proposer.MachineId, ProposedByAgentId = proposer.AgentId,
            IdempotencyKey = string.IsNullOrEmpty(idempotencyKey) ? null : idempotencyKey, Status = "open", RejectionCode = "", ReviewNote = "",
            Private = isPrivate, CreatedAt = Now,
        };
        db.Proposals.Add(proposal);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { ConstraintName: "proposal_idempotency_per_user" or "proposal_idempotency_per_key" })
        {
            throw Problems.Of("idempotency_conflict", "This Idempotency-Key was already used for a different proposal.");
        }
        var after = new Dictionary<string, object?> { ["kind"] = kind, ["payload"] = stored, ["origin"] = proposal.Origin };
        if (riskFlags.Count > 0) after["riskFlags"] = riskFlags;
        await auditor.Record(new AuditEntry("proposal.created", SubjectType, proposal.Id, proposal.Title, $"Proposed: {proposal.Title}",
            After: after, Actor: proposer.Actor), ct);
        return (proposal, true);
    }

    /// <summary>A proposer's own retry keys: a person's, or a machine principal's filed with no person.</summary>
    public IQueryable<Proposal> Own(Proposer proposer) => proposer.UserId is { } userId
        ? db.Proposals.Where(p => p.ProposedByUserId == userId)
        : db.Proposals.Where(p => p.ProposedByApiKeyId == proposer.MachineId && p.ProposedByUserId == null);

    private static DateOnly? AgreedEffectiveFrom(Payload payload, DateOnly? effectiveFrom)
    {
        DateOnly? inPayload;
        switch (payload)
        {
            case ObligationVersionPayload p: inPayload = p.EffectiveFrom; break;
            case ObligationPayload p: inPayload = p.EffectiveFrom; break;
            case ILawText p: inPayload = p.EffectiveFrom; break;
            default: return effectiveFrom;
        }
        if (effectiveFrom is not null && effectiveFrom != inPayload)
            throw Problems.Of("validation_error", "The proposal's effective date is not the date in its payload: give one date.");
        return inPayload;
    }

    /// <summary>Every string in a stored payload, however deep, for the injection screen.</summary>
    public static IEnumerable<string> StringsOf(JsonNode? node) => node switch
    {
        JsonValue value when value.TryGetValue<string>(out var text) => [text],
        JsonObject obj => obj.SelectMany(p => StringsOf(p.Value)),
        JsonArray array => array.SelectMany(StringsOf),
        _ => [],
    };

    // --- Reading ---

    private static List<string> Csv(string? value) =>
        [.. (value ?? "").Split(',').Select(p => p.Trim()).Where(p => p.Length > 0)];

    /// <summary>The filters every list of proposals shares: comma-separated `status` and `kind`, and `targetList`,
    /// the list or dimension a vocabulary or term proposal changes.</summary>
    public IQueryable<Proposal> Filtered(string? status, string? kind, string? targetList)
    {
        var query = string.IsNullOrEmpty(targetList)
            ? db.Proposals.AsQueryable()
            : db.Proposals.FromSqlRaw("SELECT * FROM proposal WHERE payload ->> 'list' = {0} OR payload ->> 'dimension' = {0}", targetList);
        var statuses = Csv(status);
        if (statuses.Count > 0) query = query.Where(p => statuses.Contains(p.Status));
        var kinds = Csv(kind);
        if (kinds.Count > 0) query = query.Where(p => kinds.Contains(p.Kind));
        return query;
    }

    public static string? ValidatedOrigin(string? origin)
    {
        if (string.IsNullOrEmpty(origin)) return null;
        if (!Origins.Contains(origin)) throw Problems.Of("unknown_key", $"'{origin}' is not an origin. Valid values: {string.Join(", ", Origins)}.");
        return origin;
    }

    /// <summary>The shared review queue (PRO-S13): the organisation's own records wait in their own queue.
    /// `notMine` drops what the reviewer filed; `order` is `oldest` (default) or `newest`, the id breaking ties.</summary>
    public IQueryable<Proposal> Queue(Reviewer reviewer, string? status, string? kind, string? targetList, string? origin, bool notMine, string? order)
    {
        order = string.IsNullOrEmpty(order) ? "oldest" : order;
        if (order is not ("oldest" or "newest")) throw Problems.Of("unknown_key", $"'{order}' is not an order. Valid values: oldest, newest.");
        var query = Filtered(status, kind, targetList).Where(p => !p.Private);
        origin = ValidatedOrigin(origin);
        if (origin is not null) query = query.Where(p => p.Origin == origin);
        if (notMine)
        {
            query = reviewer.UserId is { } userId
                ? query.Where(p => p.ProposedByUserId != userId || p.ProposedByUserId == null)
                : query.Where(p => (p.ProposedByApiKeyId != reviewer.MachineId || p.ProposedByApiKeyId == null)
                                   && (p.ProposedByAgentId != reviewer.AgentId || p.ProposedByAgentId == null));
        }
        return order == "oldest" ? query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id) : query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id);
    }

    /// <summary>Did the reader file this one? A person's own; an agent's machine principal's own or any of the same agent definition.</summary>
    public static bool IsMine(Proposal proposal, Reviewer reviewer) => reviewer.UserId is { } userId
        ? proposal.ProposedByUserId == userId
        : proposal.ProposedByApiKeyId == reviewer.MachineId || (reviewer.AgentId is not null && proposal.ProposedByAgentId == reviewer.AgentId);

    public static IQueryable<Proposal> WithPeople(IQueryable<Proposal> query) => query
        .Include(p => p.ProposedByUser).Include(p => p.ReviewedBy).Include(p => p.CorrectedBy)
        .Include(p => p.ProposedByAgent).Include(p => p.ReviewedByAgent);

    public async Task<Proposal> ById(Guid id, CancellationToken ct) =>
        await WithPeople(db.Proposals.Where(p => p.Id == id && !p.Private)).FirstOrDefaultAsync(ct)
        ?? throw Problems.NotFound("That proposal is not here.");

    private static NamedRef? Person(AppUser? user) => user is null ? null : new NamedRef(user.Id, user.Name);
    private static ProposalAgentRef? AgentOf(Agent? agent) => agent is null ? null : new ProposalAgentRef(agent.Key, agent.CurrentVersion);

    /// <summary>One proposal as every answer carrying one returns it. A correction with no person on it was the approving agent's.</summary>
    public static ProposalRow Row(Proposal p)
    {
        var agentCorrected = p.CorrectedPayload is not null && p.CorrectedById is null;
        return new ProposalRow(
            p.Id, p.Kind, p.Status, p.Title, p.TargetType, p.TargetId, p.ChangeId, JsonElement.Parse(p.Payload),
            JsonSerializer.Deserialize<Dictionary<string, string>>(p.FieldSources) ?? [], p.SourceLabel, p.SourceUrl, p.RiskFlags, p.EffectiveFrom,
            p.Origin, p.AgentRunId, p.Model, Person(p.ProposedByUser), AgentOf(p.ProposedByAgent), false, Person(p.ReviewedBy), AgentOf(p.ReviewedByAgent),
            Person(p.CorrectedBy), agentCorrected ? AgentOf(p.ReviewedByAgent) : null, p.ReviewedAt, p.RejectionCode, p.ReviewNote, p.AppliedAt,
            p.IsBatch, p.RowCount, [], p.CreatedAt);
    }

    public async Task<ProposalRow> Reloaded(Guid id, CancellationToken ct) =>
        Row(await WithPeople(db.Proposals.Where(p => p.Id == id)).FirstAsync(ct));

    // --- Deciding (PRO-02, AC-PRO2) ---

    /// <summary>Lock the row, then check it under the lock: a second decision is 409 `invalid_transition`. Four
    /// eyes: the same person, machine principal or agent definition is 409 `four_eyes_violation`, and so is a
    /// reviewing principal created by the proposing person or by the creator of the proposing principal, and a
    /// person reviewing what a principal they registered themselves proposed.</summary>
    private async Task<Proposal> Decidable(Guid id, Reviewer reviewer, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM proposal WHERE id = {0} FOR UPDATE", [id], ct);
        var proposal = await db.Proposals.AsTracking().FirstAsync(p => p.Id == id, ct);
        if (proposal.Status != "open") throw Problems.Of("invalid_transition", "This proposal has already been decided.");
        if (reviewer.MachineId is not null && reviewer.AgentId is null)
            throw Problems.Of("four_eyes_violation", "A reviewing key must be bound to an agent definition.");
        var sameUser = reviewer.UserId is not null && proposal.ProposedByUserId == reviewer.UserId;
        var sameKey = reviewer.MachineId is not null && proposal.ProposedByApiKeyId == reviewer.MachineId;
        var sameAgent = reviewer.AgentId is not null && proposal.ProposedByAgentId == reviewer.AgentId;
        if (sameUser || sameKey || sameAgent || await MadeByProposer(proposal, reviewer, ct))
            throw Problems.Of("four_eyes_violation", "A proposal is decided by someone other than the person, key or agent who made it.");
        return proposal;
    }

    private async Task<bool> MadeByProposer(Proposal proposal, Reviewer reviewer, CancellationToken ct)
    {
        var ids = new[] { reviewer.MachineId, proposal.ProposedByApiKeyId };
        var creators = await db.MachinePrincipals.Where(m => ids.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.CreatedById, ct);
        var proposingCreator = proposal.ProposedByApiKeyId is { } key ? creators.GetValueOrDefault(key) : null;
        // A person who registered the proposing principal stands behind what it files.
        if (reviewer.MachineId is null) return proposingCreator is not null && proposingCreator == reviewer.UserId;
        var madeBy = creators.GetValueOrDefault(reviewer.MachineId.Value);
        return madeBy is not null && (madeBy == proposal.ProposedByUserId || madeBy == proposingCreator);
    }

    /// <summary>The person who registered the machine principal that filed the proposal, or null.</summary>
    internal static async Task<Guid?> RegisteredBy(AppDb db, Guid? machineId, CancellationToken ct) =>
        machineId is null ? null : await db.MachinePrincipals.Where(m => m.Id == machineId).Select(m => m.CreatedById).FirstOrDefaultAsync(ct);

    /// <summary>The open run an agent's decision is made in (AUD-02, D-80); null for a person, who sends no model call and no run.</summary>
    private async Task<AgentRun?> DecisionRun(Reviewer reviewer, AgentDecision? decision, Guid? runId, CancellationToken ct)
    {
        if (!reviewer.IsAgent)
        {
            if (decision is not null || runId is not null)
                throw Problems.Of("validation_error", "A person's decision names no model call and no run: leave out decision and agentRunId.");
            return null;
        }
        if (decision is null)
            throw Problems.Of("validation_error",
                "Send the model call behind this decision in decision: the model, its version, the output and at least one citation.");
        var bad = new List<string>();
        if (decision.Model.Length is < 1 or > 120) bad.Add("decision.model");
        if (decision.ModelVersion.Length is < 1 or > 120) bad.Add("decision.modelVersion");
        if (decision.Output.Length is < 1 or > 20000) bad.Add("decision.output");
        if (decision.Citations.Count is < 1 or > 20
            || decision.Citations.Any(c => c.Label.Length is < 1 or > 500 || c.Url.Length is < 1 or > 2000 || !c.Url.StartsWith("http", StringComparison.Ordinal)))
            bad.Add("decision.citations");
        if (decision.PromptTemplate?.Length > 200) bad.Add("decision.promptTemplate");
        if (decision.PromptHash?.Length > 128) bad.Add("decision.promptHash");
        if (bad.Count > 0) throw Problems.Of("validation_error", $"Fix these fields: {string.Join(", ", bad)}.");
        return await RequireOpenRun(reviewer.MachineId, runId, ct, reviewer.AgentId);
    }

    /// <summary>The model call behind an agent's decision, one `agent_review` row of the AI output log in the decision's transaction (AUD-02).</summary>
    private void LogDecision(Proposal proposal, AgentDecision? decision, AgentRun? run)
    {
        if (decision is null || run is null) return;
        if (decision.Model.Trim().Length == 0 || decision.ModelVersion.Trim().Length == 0)
            throw Problems.Of("validation_error", "A model call is logged with the model and the model version behind it.");
        db.AiGenerations.Add(new AiGeneration
        {
            Id = Guid.CreateVersion7(), Purpose = "agent_review", SubjectType = SubjectType, SubjectId = proposal.Id, Model = decision.Model,
            ModelVersion = decision.ModelVersion, ModelMetadataReportedByAgent = true, PromptTemplate = decision.PromptTemplate ?? "",
            PromptHash = decision.PromptHash ?? "", Output = decision.Output.Length > settings.AiOutputMaxChars ? decision.Output[..settings.AiOutputMaxChars] : decision.Output,
            Citations = JsonSerializer.Serialize(decision.Citations.Select(c => new { label = c.Label, url = c.Url })), Status = "draft",
            StopReason = "", Feedback = "", FeedbackNote = "", AgentRunId = run.Id, CreatedAt = Now,
        });
    }

    /// <summary>What a decision's audit row names beside the actor (AUD-02, D-80): the deciding machine principal and its run. Empty for a person.</summary>
    private static Dictionary<string, object?> ReviewerFacts(Reviewer reviewer, AgentRun? run)
    {
        var facts = new Dictionary<string, object?>();
        if (reviewer.MachineId is null) return facts;
        facts["reviewingMachinePrincipalId"] = reviewer.MachineId.ToString();
        if (run is not null) facts["agentRunId"] = run.Id.ToString();
        return facts;
    }

    private static object? FieldValue(JsonNode? payload, string field)
    {
        var dot = field.IndexOf('.', StringComparison.Ordinal);
        var value = payload?[dot < 0 ? field : field[..dot]];
        return dot >= 0 && value is JsonObject obj ? obj[field[(dot + 1)..]] : value;
    }

    /// <summary>The payload as the reviewer corrected it, checked as firmly as the one that arrived (PRO-02,
    /// AC-PRO1): merged field by field, then the kind's schema, the standards and the sources. A changed sourced
    /// field names the fresh source it was read in, and only such a field takes one (H35). Returns the sources replaced.</summary>
    private async Task<Dictionary<string, string>> Corrected(Proposal proposal, Reviewer reviewer, Dictionary<string, JsonElement> overrides,
        Dictionary<string, string>? fieldSources, CancellationToken ct)
    {
        if (!Kinds.IsCorrectable(proposal.Kind))
            throw Problems.Of("validation_error", "Corrections belong to a version or a new record. Reject this one with a reason instead.");
        var original = JsonNode.Parse(proposal.Payload)!.AsObject();
        var merged = original.DeepClone().AsObject();
        foreach (var (name, value) in overrides) merged[name] = JsonNode.Parse(value.GetRawText());
        var parsed = await checks.ValidatedPayload(proposal.Kind, merged.ToJsonString(), proposal.Private, ct);
        await checks.ValidateAgainstTarget(parsed, proposal.TargetId, ct);
        var stored = parsed.Json();
        var fresh = (fieldSources ?? []).ToDictionary(s => s.Key, s => (s.Value ?? "").Trim());
        var sourceable = parsed.SourceableFields();
        var proposed = JsonSerializer.Deserialize<Dictionary<string, string>>(proposal.FieldSources) ?? [];
        var sources = proposed.Where(s => sourceable.Contains(s.Key)).ToDictionary(s => s.Key, s => s.Value);
        foreach (var (field, source) in fresh) sources[field] = source;
        await checks.CheckStandardsOfPayload(proposal.Kind, proposal.TargetId, parsed, sources, proposal.SourceLabel, ct);
        var changed = parsed.SourcedFields().Where(f => !JsonNode.DeepEquals(FieldValue(stored, f) as JsonNode, FieldValue(original, f) as JsonNode)).ToList();
        var missing = changed.Where(f => string.IsNullOrEmpty(fresh.GetValueOrDefault(f))).ToList();
        if (missing.Count > 0)
            throw Problems.Of("source_missing", $"Give the source you read each corrected value in. Missing: {string.Join(", ", missing)}.");
        var stray = fresh.Keys.Where(f => !changed.Contains(f)).Order(StringComparer.Ordinal).ToList();
        if (stray.Count > 0)
            throw Problems.Of("validation_error", $"{string.Join(", ", stray)}: this correction does not change that field, so it takes no new source.");
        await checks.CheckFieldSources(parsed, sources, ct);
        var replaced = proposed.Where(s => fresh.ContainsKey(s.Key) || !sources.ContainsKey(s.Key)).ToDictionary(s => s.Key, s => s.Value);
        proposal.CorrectedPayload = stored.ToJsonString();
        proposal.CorrectedById = reviewer.UserId;
        proposal.CorrectedAt = Now;
        proposal.FieldSources = JsonSerializer.Serialize(sources);
        proposal.EffectiveFrom = parsed switch
        {
            ObligationVersionPayload p => p.EffectiveFrom,
            ObligationPayload p => p.EffectiveFrom,
            ILawText p => p.EffectiveFrom,
            _ => proposal.EffectiveFrom,
        };
        return replaced;
    }

    /// <summary>Apply the payload and approve, in the caller's transaction (PRO-02). `privateRow` names the queue:
    /// the shared one never reaches the organisation's own records, and its own queue only those (404 otherwise). An agent approves only a kind
    /// whose record can say an agent confirmed it, only what carries no injection flag, only as filed, and never
    /// the organisation's own record (409 `person_review_required` or `risk_flagged`). `stepUp` is null for an agent.</summary>
    public async Task<Proposal> Approve(Guid id, Reviewer reviewer, string note, Dictionary<string, JsonElement>? overrides,
        Dictionary<string, string>? fieldSources, Guid? stepUp, AgentDecision? decision, Guid? runId, bool privateRow, CancellationToken ct)
    {
        var first = await db.Proposals.FirstOrDefaultAsync(p => p.Id == id && p.Private == privateRow, ct) ?? throw Problems.NotFound("That proposal is not here.");
        NotABatch(first);
        if (reviewer.IsAgent && first.Private)
            throw Problems.Of("person_review_required", "A record of an organisation's own is approved by a person there, never by an agent.");
        if (reviewer.IsAgent && (overrides is { Count: > 0 } || fieldSources is { Count: > 0 }))
            throw Problems.Of("person_review_required",
                "An agent approves a proposal as it was filed. To change it, reject it with a reason or leave it for a person.");
        var run = await DecisionRun(reviewer, decision, runId, ct);
        var proposal = await Decidable(id, reviewer, ct);
        if (reviewer.IsAgent && !Kinds.All.GetValueOrDefault(proposal.Kind)?.AgentConfirmable == true)
            throw Problems.Of("person_review_required", "An agent cannot approve this kind of change: a person has to approve it.");
        if (reviewer.IsAgent && proposal.RiskFlags.Count > 0)
            throw Problems.Of("risk_flagged",
                "This proposal carries text the injection screen flagged, so an agent cannot approve it: a person reads the flag and decides.");
        var replaced = new Dictionary<string, string>();
        if (overrides is { Count: > 0 } || fieldSources is { Count: > 0 })
            replaced = await Corrected(proposal, reviewer, overrides ?? [], fieldSources, ct);
        await applier.Apply(proposal, reviewer, stepUp, [], ct);
        var now = Now;
        proposal.Status = "approved";
        proposal.ReviewedById = reviewer.UserId;
        proposal.ReviewedByApiKeyId = reviewer.MachineId;
        proposal.ReviewedByAgentId = reviewer.AgentId;
        proposal.ReviewedAt = now;
        proposal.AppliedAt = now;
        proposal.ReviewNote = note.Trim();
        LogDecision(proposal, decision, run);
        await db.SaveChangesAsync(ct);
        var before = new Dictionary<string, object?> { ["status"] = "open" };
        if (fieldSources is { Count: > 0 } || replaced.Count > 0) before["fieldSources"] = replaced;
        var after = new Dictionary<string, object?> { ["status"] = proposal.Status, ["corrected"] = proposal.CorrectedPayload is not null };
        if (fieldSources is { Count: > 0 })
        {
            var current = JsonSerializer.Deserialize<Dictionary<string, string>>(proposal.FieldSources) ?? [];
            after["fieldSources"] = fieldSources.Keys.ToDictionary(f => f, f => current.GetValueOrDefault(f));
        }
        foreach (var (key, value) in ReviewerFacts(reviewer, run)) after[key] = value;
        await auditor.Record(new AuditEntry("proposal.approved", SubjectType, proposal.Id, proposal.Title, $"Approved: {proposal.Title}",
            before, after, Actor: reviewer.Actor, StepUpEventId: stepUp), ct);
        return proposal;
    }

    /// <summary>A rejection needs a live reason from the `rejection_reason` list and a note the proposer reads (PRO-01).</summary>
    public async Task<Proposal> Reject(Guid id, Reviewer reviewer, string rejectionCode, string note, AgentDecision? decision, Guid? runId, bool privateRow, CancellationToken ct)
    {
        var first = await db.Proposals.FirstOrDefaultAsync(p => p.Id == id && p.Private == privateRow, ct) ?? throw Problems.NotFound("That proposal is not here.");
        NotABatch(first);
        var run = await DecisionRun(reviewer, decision, runId, ct);
        var code = rejectionCode.Trim();
        var text = note.Trim();
        if (code.Length == 0 || text.Length == 0)
            throw Problems.Of("reason_required", "Say why: choose a reason and write a note the proposer will read.");
        if (!await db.RejectionReasons.AnyAsync(r => r.Key == code && r.Active, ct))
            throw Problems.Of("reason_required", $"'{code}' is not a reason the rejection reason list offers. Choose one of its live rows.");
        var proposal = await Decidable(id, reviewer, ct);
        proposal.Status = "rejected";
        proposal.ReviewedById = reviewer.UserId;
        proposal.ReviewedByApiKeyId = reviewer.MachineId;
        proposal.ReviewedByAgentId = reviewer.AgentId;
        proposal.ReviewedAt = Now;
        proposal.RejectionCode = code;
        proposal.ReviewNote = text;
        LogDecision(proposal, decision, run);
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, object?> { ["status"] = proposal.Status, ["rejectionCode"] = code };
        foreach (var (key, value) in ReviewerFacts(reviewer, run)) after[key] = value;
        await auditor.Record(new AuditEntry("proposal.rejected", SubjectType, proposal.Id, proposal.Title, $"Rejected: {proposal.Title}",
            new { status = "open" }, after, Topic: "proposal.rejected", Actor: reviewer.Actor), ct);
        return proposal;
    }

    /// <summary>A batch (PRO-04) is decided row by row, never as one proposal: 409 `invalid_transition`.</summary>
    private static void NotABatch(Proposal proposal)
    {
        if (proposal.IsBatch)
            throw Problems.Of("invalid_transition", "This proposal is a batch: decide its rows through POST /proposal-batches/{batchId}/decide.");
    }
}
