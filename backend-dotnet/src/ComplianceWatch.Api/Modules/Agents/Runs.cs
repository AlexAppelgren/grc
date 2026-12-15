using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Agents;

// Agent runs as the agents themselves open, close and account for them (runs.py, AGT-01,
// AGT-02, ID-10, AUD-01). The caller is the agent's own workload identity (a machine_principal
// row bound to one definition). A principal acts only on its own runs: those it opened, and
// those the scheduler opened for its agent; any other run is 404, never 403. A retry replays.
// Every model call an agent makes is logged here in ai_generation and adds to the run's spend;
// a call that takes an own agent past the organisation's cap, or arrives with AI switched off,
// stops the run (the cap's second point, AGT-04).
public sealed class RunsLogic(AppDb db, Caller caller, Auditor auditor, AgentsCore core, AgentsSettings settings)
{
    private static readonly string[] Terminal = ["succeeded", "failed"];

    public async Task<AgentRunOut> Open(AgentRunInput body, string? idempotencyKey, CancellationToken ct)
    {
        if (caller.AgentId is not { } agentId || caller.Label != body.Agent)
            throw Problems.Of("permission_denied", "This credential is not entitled to run that agent.");
        Require("agent", body.Agent, 1, 80);
        Require("model", body.Model, 1, 120);
        Require("pipelineVersion", body.PipelineVersion, 1, 40);
        var key = (idempotencyKey ?? "").Trim();
        if (key.Length > 64) throw Problems.Invalid("Idempotency-Key", "too_long", "An Idempotency-Key is at most 64 characters.");
        var agent = await db.Agents.SingleAsync(a => a.Id == agentId, ct);
        if (agent.Scope == "tenant")
            throw new ProblemException(403, "tenant_agents_not_available", "The organisation's own agents are started by their schedule, never by the agent itself.");
        if (key.Length > 0 && await db.AgentRuns.Include(r => r.Agent).FirstOrDefaultAsync(r => r.MachinePrincipalId == caller.MachineId && r.IdempotencyKey == key, ct) is { } existing)
        {
            if (existing.Model != body.Model || existing.PipelineVersion != body.PipelineVersion)
                throw Problems.Of("idempotency_conflict", "This Idempotency-Key was already used to open a different run.");
            await Replayed(existing, "A retried open answered the run it already opened.", ct);
            return Out(existing, agent.Key);
        }
        var pinned = await core.Pin(agent, ct);
        var run = new AgentRun
        {
            Id = Guid.CreateVersion7(), Trigger = "api", StartedAt = core.Now, Status = "running", Model = body.Model,
            PipelineVersion = body.PipelineVersion, Stats = "{}", OutputRef = "", Error = "", IdempotencyKey = key,
            ExternalSessionId = "", Scope = "{}", AgentId = agent.Id, AgentVersionId = pinned.VersionId, MachinePrincipalId = caller.MachineId,
        };
        db.AgentRuns.Add(run);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agent_run.opened", "agent_run", run.Id, agent.Key, $"{agent.Key} opened a run.",
            After: new { agent = agent.Key, model = run.Model, pipelineVersion = run.PipelineVersion }), ct);
        return Out(run, agent.Key);
    }

    public async Task<AgentRunOut> Finish(Guid runId, AgentRunFinish body, CancellationToken ct)
    {
        var run = await OwnRun(runId, ct);
        if (!Terminal.Contains(body.Status)) throw Problems.Invalid("status", "invalid", "A run closes as succeeded or failed.");
        if (body.OutputRef is { Length: > 500 }) throw Problems.Invalid("outputRef", "too_long", "outputRef is at most 500 characters.");
        if (body.Error is { Length: > 2000 }) throw Problems.Invalid("error", "too_long", "error is at most 2000 characters.");
        if (body.Stats is { } sent && new[] { sent.SourcesChecked, sent.Fetches, sent.ChangesRegistered, sent.ProposalsSubmitted, sent.ModelCalls, sent.OutOfScope, sent.RecordsRechecked, sent.CorrectionsProposed }.Any(n => n < 0))
            throw Problems.Invalid("stats", "negative", "A counter is a whole number of at least 0.");
        var outputRef = body.OutputRef ?? "";
        var error = body.Error ?? "";
        if (run.Status != "running")
        {
            var stored = await Counted(run.Id, AgentsCore.Stats(run.Stats), ct);
            var asked = await Counted(run.Id, body.Stats ?? stored, ct);
            if (run.Status != body.Status || stored != asked || run.OutputRef != outputRef || run.Error != error)
                throw Problems.Of("invalid_transition", "This run is already closed, so it cannot be closed again with different values.");
            await Replayed(run, "A retried close answered the run it already closed.", ct);
            return Out(run, run.Agent.Key);
        }
        var stats = await Counted(run.Id, body.Stats ?? AgentsCore.Stats(run.Stats), ct);
        run.Status = body.Status;
        run.Stats = AgentsCore.StatsJson(stats);
        run.OutputRef = outputRef;
        run.Error = error;
        run.FinishedAt = core.Now;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agent_run.closed", "agent_run", run.Id, run.Agent.Key, $"{run.Agent.Key} closed a run: {run.Status}.",
            Before: new { status = "running" }, After: new { status = run.Status, stats }), ct);
        if (run.Status == "succeeded" && run.TenantAgentId is null && run.Agent.Kind == "watch" && stats.ProposalsSubmitted > 0)
            await StartReviewsAfter(run, ct);
        return Out(run, run.Agent.Key);
    }

    /// <summary>
    /// Log one model call under the caller's run and add it to the run's spend. A call that failed is
    /// logged too, with the stop reason `failed` and no answer. A retry with the Idempotency-Key of a call
    /// this run already logged answers that row and adds nothing; it is answered before the run's state is
    /// asked, because the first attempt may be the one that stopped the run. The lock on the run keeps two
    /// attempts apart, and the unique index on (run, key) is the database's word on it.
    /// </summary>
    public async Task<AgentModelCallOut> ModelCall(Guid runId, AgentModelCallInput body, string? idempotencyKey, CancellationToken ct)
    {
        var run = await OwnRun(runId, ct);
        Require("model", body.Model, 1, 120);
        Require("modelVersion", body.ModelVersion, 1, 120);
        if (body.InputTokens < 0 || body.OutputTokens < 0 || body.CostMinor < 0)
            throw Problems.Invalid("costMinor", "negative", "Tokens and cost are whole numbers of at least 0.");
        if (body.PromptTemplate is { Length: > 200 } || body.PromptHash is { Length: > 128 } || body.StopReason is { Length: > 40 })
            throw Problems.Invalid("promptTemplate", "too_long", "promptTemplate is at most 200, promptHash 128 and stopReason 40 characters.");
        if (body.Failed && (body.Output is { Length: > 0 } || body.StopReason is { Length: > 0 }))
            throw Problems.Invalid("failed", "invalid", "A call that failed gave no answer: leave out output and stopReason.");
        var key = (idempotencyKey ?? "").Trim();
        if (key.Length > 200) throw Problems.Invalid("Idempotency-Key", "too_long", "An Idempotency-Key is at most 200 characters.");
        var output = body.Output ?? "";
        var generation = new AiGeneration
        {
            Id = Guid.CreateVersion7(), Purpose = "agent_turn", SubjectType = "agent_run", SubjectId = run.Id, Model = body.Model.Trim(),
            ModelVersion = body.ModelVersion.Trim(), ModelMetadataReportedByAgent = true, PromptTemplate = body.PromptTemplate ?? "",
            PromptHash = body.PromptHash ?? "", Output = output.Length <= settings.OutputMaxChars ? output : output[..settings.OutputMaxChars],
            Citations = "[]", Status = "draft", InputTokens = body.InputTokens, OutputTokens = body.OutputTokens,
            StopReason = body.Failed ? "failed" : body.StopReason ?? "", CostMinor = body.CostMinor, Feedback = "", FeedbackNote = "",
            CreatedAt = core.Now, AgentRunId = run.Id, IdempotencyKey = key,
        };
        if (key.Length > 0 && await db.AiGenerations.FirstOrDefaultAsync(g => g.AgentRunId == run.Id && g.IdempotencyKey == key, ct) is { } logged)
        {
            var same = (logged.Model, logged.ModelVersion, logged.PromptTemplate, logged.PromptHash, logged.Output, logged.InputTokens, logged.OutputTokens, logged.StopReason, logged.CostMinor)
                       == (generation.Model, generation.ModelVersion, generation.PromptTemplate, generation.PromptHash, generation.Output, generation.InputTokens, generation.OutputTokens, generation.StopReason, generation.CostMinor);
            if (!same) throw Problems.Of("idempotency_conflict", "This Idempotency-Key was already used to log a different model call under this run.");
            await Replayed(run, "A retried model-call log answered the call it already logged.", ct);
            return new AgentModelCallOut(logged.Id, await core.Item(run.Id, ct));
        }
        if (run.Status != "running") throw Problems.Of("run_not_open", "That run is closed. Open a run before logging anything against it.");
        var before = new { status = run.Status, cost = AgentsCore.Money(run.Cost), tokensIn = run.TokensIn, tokensOut = run.TokensOut };
        db.AiGenerations.Add(generation);
        run.Cost = (run.Cost ?? 0m) + body.CostMinor / 100m;
        run.TokensIn = (run.TokensIn ?? 0) + body.InputTokens;
        run.TokensOut = (run.TokensOut ?? 0) + body.OutputTokens;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("agent_run.runner_event", "agent_run", run.Id, run.Agent.Key,
            $"{run.Agent.Key} logged a {(body.Failed ? "failed " : "")}model call.", Before: before,
            After: new { status = run.Status, cost = AgentsCore.Money(run.Cost), tokensIn = run.TokensIn, tokensOut = run.TokensOut }), ct);
        if (run.TenantAgentId is not null) await HoldToTheCap(run, ct);
        return new AgentModelCallOut(generation.Id, await core.Item(run.Id, ct));
    }

    /// <summary>Stop an own agent's open run once the organisation switched AI off, or once its spend passed the cap (pausing the agent).</summary>
    private async Task HoldToTheCap(AgentRun run, CancellationToken ct)
    {
        if (!(await core.Organisation(ct)).AiEnabled)
        {
            await core.Stop(run, run.Agent.Key, null, "feature_off", ct);
            return;
        }
        await core.Lock("agent_spend", ct);
        if (await core.Cap(ct) is { } cap && await core.Spend(ct) <= cap) return;
        await core.Stop(run, run.Agent.Key, null, AgentsCore.CapReason, ct);
        var agent = await db.TenantAgents.AsTracking().SingleAsync(a => a.Id == run.TenantAgentId, ct);
        await core.Pause(agent, run.Agent.Key, AgentsCore.CapReason, null, ct);
    }

    /// <summary>After a sweep filed proposals, start each active review agent that is not running, so the queue is decided the same day (D-149).</summary>
    private async Task StartReviewsAfter(AgentRun sweep, CancellationToken ct)
    {
        var reviewers = await db.Agents.AsTracking().Where(a => a.Scope == "platform" && a.Active && a.Kind == "review").OrderBy(a => a.Key).ToListAsync(ct);
        foreach (var agent in reviewers)
        {
            if (await db.AgentRuns.AnyAsync(r => r.AgentId == agent.Id && r.TenantAgentId == null && r.Status == "running", ct)) continue;
            try
            {
                await core.OpenPlatformRun(agent, "schedule", AgentsCore.Scheduler, null, null, ct);
            }
            catch (ProblemException refused)
            {
                await core.Skipped(agent, refused.Code, new { after = sweep.Id }, ct);
            }
        }
    }

    private async Task<AgentRun> OwnRun(Guid runId, CancellationToken ct)
    {
        if (caller.MachineId is not { } machine) throw Problems.NotFound();
        var run = await db.AgentRuns.FromSql($"SELECT * FROM agent_run WHERE id = {runId} FOR UPDATE").AsTracking().Include(r => r.Agent).SingleOrDefaultAsync(ct);
        // A run the app runs itself (the baseline's command) is no principal's, not even its agent's.
        return run is not null && AgentsCore.Owns(run, machine, caller.AgentId) ? run : throw Problems.NotFound();
    }

    /// <summary>The counters the server counts from what the run filed, over what it reported.</summary>
    private async Task<AgentRunStats> Counted(Guid runId, AgentRunStats stats, CancellationToken ct) => stats with
    {
        SourcesChecked = await db.SourceChecks.Where(c => c.AgentRunId == runId && c.Kind == "sweep").Select(c => c.SourceId).Distinct().CountAsync(ct),
        RecordsRechecked = await db.SourceChecks.Where(c => c.AgentRunId == runId && c.Kind == "recheck").Select(c => new { c.SubjectType, c.SubjectId }).Distinct().CountAsync(ct),
        ChangesRegistered = await db.RegulatoryChanges.CountAsync(c => c.AgentRunId == runId, ct),
        ProposalsSubmitted = await db.Proposals.CountAsync(p => p.AgentRunId == runId, ct),
    };

    private Task Replayed(AgentRun run, string summary, CancellationToken ct) =>
        auditor.Record(new AuditEntry("agent_run.replayed", "agent_run", run.Id, run.Agent.Key, summary, After: new { status = run.Status }), ct);

    private static AgentRunOut Out(AgentRun r, string key) =>
        new(r.Id, key, r.StartedAt, r.FinishedAt, r.Status, r.Model, r.PipelineVersion, AgentsCore.Stats(r.Stats), AgentsCore.Blank(r.OutputRef), AgentsCore.Blank(r.Error));

    private static void Require(string field, string? value, int min, int max)
    {
        if (value is null || value.Length < min || value.Length > max)
            throw Problems.Invalid(field, "length", $"{field} is between {min} and {max} characters.");
    }
}
