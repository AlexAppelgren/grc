using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using RowEntity = ComplianceWatch.Data.Entities.ProposalBatchRow;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>
/// Batch proposals (PRO-04, AGT-05): one request that changes many library records, filed as one proposal
/// with a row per record. Four eyes, the rejection reason, the audit row and the queue are every proposal's.
/// Each row carries the preview the reviewer decides on; a row whose record moved since reads `stale` and
/// cannot be approved. A person holding `proposals.review` decides rows with a fresh step-up; approved rows
/// are applied through the library door and everything commits together.
/// </summary>
internal sealed class ProposalBatches(AppDb db, ProposalChecks checks, ProposalLogic logic, ProposalApplier applier, ProposalReading reading,
    Auditor auditor, ProposalsSettings settings, Agents.FetchedFlags fetched, TimeProvider clock)
{
    public const string BatchKind = Kinds.ObligationScope;
    private static readonly string[] Decisions = ["approved", "rejected"];

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The payload as stored and compared on a retry: sources trimmed, each term named once. Checks the
    /// cap, one entry per obligation, a source on every entry and no term both added and removed.</summary>
    private ObligationScopePayload Normalized(ObligationScopePayload payload)
    {
        var changes = payload.Changes ?? [];
        var bad = new List<string>();
        if (changes.Count == 0) bad.Add("payload.changes");
        for (var i = 0; i < changes.Count; i++)
        {
            if (changes[i].Source.Length > settings.SourceMaxChars) bad.Add($"payload.changes.{i}.source");
            if ((changes[i].Add?.Count ?? 0) > settings.ScopeMaxTerms) bad.Add($"payload.changes.{i}.add");
            if ((changes[i].Remove?.Count ?? 0) > settings.ScopeMaxTerms) bad.Add($"payload.changes.{i}.remove");
        }
        if (bad.Count > 0 && changes.Count <= settings.BatchMaxRows) throw Problems.Of("validation_error", $"Fix these fields: {string.Join(", ", bad)}.");
        if (changes.Count > settings.BatchMaxRows)
            throw Problems.Of("batch_too_large",
                $"A batch changes at most {settings.BatchMaxRows} records; this one names {changes.Count}. File it as more than one batch.");
        var seen = new HashSet<Guid>();
        var normalized = new List<ObligationScopeChange>();
        foreach (var change in changes)
        {
            if (!seen.Add(change.ObligationId)) throw Problems.Of("validation_error", $"Name each obligation once. Repeated: {change.ObligationId}.");
            var source = change.Source.Trim();
            if (source.Length == 0) throw Problems.Of("source_missing", $"Give the source of the new scope of {change.ObligationId}.");
            var add = (change.Add ?? []).Distinct().ToList();
            var remove = (change.Remove ?? []).Distinct().ToList();
            var both = add.Intersect(remove).Order(StringComparer.Ordinal).ToList();
            if (both.Count > 0) throw Problems.Of("validation_error", $"A term is added or removed, not both: {string.Join(", ", both)}.");
            normalized.Add(new ObligationScopeChange(change.ObligationId, source, add, remove));
        }
        return new ObligationScopePayload(normalized);
    }

    /// <summary>One unsaved row per obligation, its scope before and after, once every rule a proposal's scope answers
    /// to has passed: live shared obligations, live terms, no mirrored jurisdiction term, a followable source and the
    /// standards rule. An entry that would change nothing is refused rather than queued.</summary>
    private async Task<List<RowEntity>> Preview(ObligationScopePayload payload, string sourceLabel, CancellationToken ct)
    {
        var ids = payload.Changes.Select(c => c.ObligationId).ToList();
        var obligations = await db.Obligations.Include(o => o.Instrument).ThenInclude(i => i.Level)
            .Where(o => ids.Contains(o.Id) && !o.Private && o.Status == "active").ToDictionaryAsync(o => o.Id, ct);
        var missing = ids.Where(id => !obligations.ContainsKey(id)).ToList();
        if (missing.Count > 0) throw Problems.Of("unknown_key", $"Not an obligation of the library in force: {string.Join(", ", missing)}.");
        var refs = payload.Changes.SelectMany(c => c.Add!.Concat(c.Remove!)).Distinct().Order(StringComparer.Ordinal).ToList();
        var terms = refs.Count > 0 ? await checks.TermsOf(refs, ct) : [];
        await checks.RefuseMirrored(terms.Select(t => t.DimensionId), ct);
        var termIds = terms.ToDictionary(t => $"{t.Dimension.Key}:{t.Key}", t => t.Id);
        var scopes = await checks.ObligationScopeTerms(ids, ct);
        var rows = new List<RowEntity>();
        var unchanged = new List<string>();
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var change in payload.Changes)
        {
            var before = scopes.GetValueOrDefault(change.ObligationId, []);
            var after = before.Where(b => !change.Remove!.Contains(b.Key)).ToDictionary(b => b.Key, b => b.Value);
            foreach (var reference in change.Add!) after[reference] = termIds[reference];
            if (after.Keys.ToHashSet().SetEquals(before.Keys))
            {
                unchanged.Add(change.ObligationId.ToString());
                continue;
            }
            await checks.CheckStandards(BatchKind, obligations[change.ObligationId].Instrument, [.. after.Values],
                new Dictionary<string, string> { ["terms"] = change.Source }, null, sourceLabel, ct);
            rows.Add(new RowEntity
            {
                Id = Guid.CreateVersion7(), SubjectType = Kinds.ObligationTarget, SubjectId = change.ObligationId,
                Before = JsonSerializer.Serialize(new { terms = before.Keys.Order(StringComparer.Ordinal) }),
                After = JsonSerializer.Serialize(new { terms = after.Keys.Order(StringComparer.Ordinal) }),
                Decision = "pending", CreatedAt = now,
            });
        }
        if (unchanged.Count > 0)
            throw Problems.Of("validation_error", $"These entries leave the scope as it is; take them out: {string.Join(", ", unchanged)}.");
        var unknown = await checks.UnknownProvisionKeys([.. payload.Changes.Select(c => c.Source).Where(s => !TextRules.IsLink(s)).Distinct()], ct);
        if (unknown.Count > 0)
            throw Problems.Of("validation_error",
                $"A source is an https link or the stable key of a provision in the library. Not a source: {string.Join(", ", unknown.Order(StringComparer.Ordinal))}.");
        return rows;
    }

    /// <summary>File a batch, or answer the one an earlier identical submission filed: `(proposal, created)`.</summary>
    public async Task<(Proposal Proposal, bool Created)> Create(ProposalBatchInput body, Proposer proposer, string? idempotencyKey, CancellationToken ct)
    {
        AgentRun? run = null;
        if (proposer.UserId is not null && body.AgentRunId is not null) throw Problems.NotFound();
        if (proposer.MachineId is not null || body.AgentRunId is not null) run = await logic.RequireOpenRun(proposer.MachineId, body.AgentRunId, ct, proposer.AgentId);
        if (body.Kind != BatchKind) throw Problems.Of("unknown_key", $"'{body.Kind}' is not a batch kind. Valid kinds: {BatchKind}.");
        var title = body.Title.Trim();
        if (title.Length == 0) throw Problems.Of("validation_error", "Give the batch a title.");
        var (sourceLabel, sourceUrl) = (body.SourceLabel.Trim(), body.SourceUrl.Trim());
        if (sourceUrl.Length > 0 && !TextRules.IsLink(sourceUrl))
            throw Problems.Of("validation_error", "sourceUrl is an https link to the authority's page, or left out.");
        var payload = Normalized(body.Payload);
        var stored = JsonSerializer.Serialize(payload, Web);
        if (!string.IsNullOrEmpty(idempotencyKey))
        {
            if (idempotencyKey.Length > 200) throw Problems.Of("validation_error", "An Idempotency-Key is at most 200 characters.");
            var existing = await logic.Own(proposer).Where(p => p.IdempotencyKey == idempotencyKey).OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).FirstOrDefaultAsync(ct);
            if (existing is not null)
            {
                if (!existing.IsBatch || existing.Kind != body.Kind || existing.Title != title
                    || !JsonElement.DeepEquals(JsonElement.Parse(existing.Payload), JsonElement.Parse(stored)))
                    throw Problems.Of("idempotency_conflict", "This Idempotency-Key was already used for a different proposal.");
                await auditor.Record(new AuditEntry("proposal.replayed", ProposalLogic.SubjectType, existing.Id, existing.Title,
                    "A retried submission answered the batch it already made.", After: new { idempotencyKey }, Actor: proposer.Actor), ct);
                return (existing, false);
            }
        }
        var rows = await Preview(payload, sourceLabel, ct);
        // The screen of the batch's own text, and what the source gateway's screen found on a cited page this agent read.
        var cited = (await fetched.For(run?.Id, proposer.MachineId, ct)).Of([sourceUrl, .. payload.Changes.Select(c => c.Source)]);
        var riskFlags = ContentScreen.ScreenAll([title, body.Model, sourceLabel, sourceUrl, .. payload.Changes.Select(c => c.Source)])
            .Union(cited).Order(StringComparer.Ordinal).ToList();
        if (run is not null) await logic.Spend(run, ct);
        var proposal = new Proposal
        {
            Id = Guid.CreateVersion7(), Kind = body.Kind, Title = title, Payload = stored, FieldSources = "{}", TargetType = "", Model = body.Model,
            SourceLabel = sourceLabel, SourceUrl = sourceUrl, RiskFlags = riskFlags, Origin = proposer.Origin, AgentRunId = body.AgentRunId,
            ProposedByUserId = proposer.UserId, ProposedByApiKeyId = proposer.MachineId, ProposedByAgentId = proposer.AgentId,
            IdempotencyKey = string.IsNullOrEmpty(idempotencyKey) ? null : idempotencyKey, Status = "open", IsBatch = true, RowCount = rows.Count,
            RejectionCode = "", ReviewNote = "", CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.Proposals.Add(proposal);
        foreach (var row in rows) row.ProposalId = proposal.Id;
        db.ProposalBatchRows.AddRange(rows);
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, object?>
        {
            ["kind"] = body.Kind, ["origin"] = proposal.Origin, ["isBatch"] = true, ["rowCount"] = rows.Count,
            ["subjectIds"] = rows.Select(r => r.SubjectId.ToString()).ToList(),
        };
        if (riskFlags.Count > 0) after["riskFlags"] = riskFlags;
        await auditor.Record(new AuditEntry("proposal.created", ProposalLogic.SubjectType, proposal.Id, proposal.Title,
            $"Proposed a batch of {rows.Count}: {proposal.Title}", After: after, Actor: proposer.Actor), ct);
        return (proposal, true);
    }

    public async Task<Proposal> ById(Guid id, CancellationToken ct) =>
        await ProposalLogic.WithPeople(db.Proposals.Where(p => p.Id == id && p.IsBatch)).FirstOrDefaultAsync(ct)
        ?? throw Problems.NotFound("That batch is not here.");

    /// <summary>The batch with every row and its preview; a pending row whose record's live scope no longer matches its `before` reads `stale`.</summary>
    public async Task<ProposalBatch> Read(Guid id, IReadOnlyList<string> order, CancellationToken ct)
    {
        var proposal = await ById(id, ct);
        var rows = await db.ProposalBatchRows.Include(r => r.DecidedBy).Include(r => r.RejectionReason)
            .Where(r => r.ProposalId == id).OrderBy(r => r.SubjectType).ThenBy(r => r.SubjectId).ToListAsync(ct);
        var ids = rows.Select(r => r.SubjectId).ToList();
        var live = await checks.ObligationScopeTerms(ids, ct);
        var headings = await reading.Headings(ids, order, ct);
        var sources = (JsonSerializer.Deserialize<ObligationScopePayload>(proposal.Payload, Web)?.Changes ?? [])
            .ToDictionary(c => c.ObligationId, c => c.Source);
        return new ProposalBatch(ProposalLogic.Row(proposal), [.. rows.Select(row =>
        {
            var before = ProposalApplier.BatchTerms(row.Before);
            var stale = row.Decision == "pending"
                        && !live.GetValueOrDefault(row.SubjectId, []).Keys.Order(StringComparer.Ordinal).SequenceEqual(before);
            return new ProposalBatchRow(row.Id, row.SubjectType, row.SubjectId, headings.GetValueOrDefault(row.SubjectId),
                new ProposalBatchRowPayload(before), new ProposalBatchRowPayload(ProposalApplier.BatchTerms(row.After)),
                sources.GetValueOrDefault(row.SubjectId, ""), stale, row.Decision, row.RejectionReason?.Key ?? "",
                row.DecidedBy is null ? null : new NamedRef(row.DecidedBy.Id, row.DecidedBy.Name), row.DecidedAt);
        })]);
    }

    private async Task<RejectionReason?> Reason(string decision, string code, Dictionary<string, RejectionReason?> reasons, CancellationToken ct)
    {
        if (!Decisions.Contains(decision))
            throw Problems.Of("validation_error", $"'{decision}' is not a decision. Valid decisions: {string.Join(", ", Decisions)}.");
        code = code.Trim();
        if (decision == "approved")
        {
            if (code.Length > 0) throw Problems.Of("validation_error", "An approval takes no rejection reason.");
            return null;
        }
        if (!reasons.TryGetValue(code, out var reason))
            reasons[code] = reason = code.Length == 0 ? null : await db.RejectionReasons.FirstOrDefaultAsync(r => r.Key == code && r.Active, ct);
        return reason ?? throw Problems.Of("reason_required", "Say why: choose a live reason from the rejection reason list for every rejected row.");
    }

    /// <summary>Decide a batch whole or row by row (PRO-04, PRO-S8) in the request's transaction. An agent is 409
    /// `person_review_required`; under the batch's lock a decided batch is 409 `invalid_transition` and the proposer,
    /// the person whose request opened the run that filed it, or the person who registered the principal that
    /// filed it, 409 `four_eyes_violation`. A stale row named for
    /// approval is 409 `stale_write`; under an approved `rest` it stays pending.</summary>
    public async Task<Proposal> Decide(Guid id, ProposalBatchDecision decision, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        await ById(id, ct);
        if (reviewer.UserId is null)
            throw Problems.Of("person_review_required", "A person decides a batch: an agent cannot approve or reject its rows.");
        if ((decision.Rows?.Count ?? 0) > settings.BatchMaxRows || decision.Note.Length > 2000)
            throw Problems.Of("validation_error", $"Fix these fields: {(decision.Note.Length > 2000 ? "note" : "rows")}.");
        var reasons = new Dictionary<string, RejectionReason?>();
        var named = new Dictionary<Guid, (string Decision, RejectionReason? Reason)>();
        foreach (var row in decision.Rows ?? [])
        {
            if (named.ContainsKey(row.RowId)) throw Problems.Of("validation_error", $"Name each row once. Repeated: {row.RowId}.");
            named[row.RowId] = (row.Decision, await Reason(row.Decision, row.RejectionCode, reasons, ct));
        }
        (string Decision, RejectionReason? Reason)? rest = decision.Rest is null ? null : (decision.Rest, await Reason(decision.Rest, decision.RestRejectionCode, reasons, ct));
        if (decision.Rest is null && decision.RestRejectionCode.Trim().Length > 0)
            throw Problems.Of("validation_error", "restRejectionCode goes with a rest that is rejected.");
        if (named.Count == 0 && rest is null) throw Problems.Of("validation_error", "Decide at least one row, or give the rest a decision.");

        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM proposal WHERE id = {0} FOR UPDATE", [id], ct);
        var proposal = await db.Proposals.AsTracking().FirstAsync(p => p.Id == id, ct);
        if (proposal.Status != "open") throw Problems.Of("invalid_transition", "This batch has already been decided.");
        var requestedBy = proposal.AgentRunId is { } runId
            ? await db.AgentRuns.Where(r => r.Id == runId).Select(r => r.RequestedById).FirstOrDefaultAsync(ct)
            : null;
        if (proposal.ProposedByUserId == reviewer.UserId || requestedBy == reviewer.UserId
            || await ProposalLogic.RegisteredBy(db, proposal.ProposedByApiKeyId, ct) == reviewer.UserId)
            throw Problems.Of("four_eyes_violation", "A batch is decided by someone other than the person who asked for it.");
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM proposal_batch_row WHERE proposal_id = {0} FOR UPDATE", [id], ct);
        var rows = await db.ProposalBatchRows.AsTracking().Include(r => r.RejectionReason).Where(r => r.ProposalId == id)
            .OrderBy(r => r.SubjectType).ThenBy(r => r.SubjectId).ToListAsync(ct);
        var unknown = named.Keys.Except(rows.Select(r => r.Id)).Select(r => r.ToString()).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Not a row of this batch: {string.Join(", ", unknown)}.");
        if (rows.Any(r => named.ContainsKey(r.Id) && r.Decision != "pending"))
            throw Problems.Of("invalid_transition", "A row is decided once, and this call names one already decided.");
        var pending = rows.Where(r => r.Decision == "pending").ToList();
        var subjectIds = pending.Select(r => r.SubjectId).ToList();
        var inForce = await db.Obligations.Where(o => subjectIds.Contains(o.Id) && !o.Private && o.Status == "active").Select(o => o.Id).ToListAsync(ct);
        var live = await checks.ObligationScopeTerms(subjectIds, ct);
        var stale = pending.Where(r => !inForce.Contains(r.SubjectId)
                                       || !live.GetValueOrDefault(r.SubjectId, []).Keys.Order(StringComparer.Ordinal).SequenceEqual(ProposalApplier.BatchTerms(r.Before)))
            .Select(r => r.Id).ToHashSet();
        var chosen = new List<(RowEntity Row, string Decision, RejectionReason? Reason)>();
        foreach (var row in pending)
        {
            (string Decision, RejectionReason? Reason)? given = named.TryGetValue(row.Id, out var own) ? own : rest;
            if (given is not { } value) continue;
            if (value.Decision == "approved" && stale.Contains(row.Id))
            {
                if (named.ContainsKey(row.Id))
                    throw Problems.Of("stale_write", "A row whose record changed after the batch was filed cannot be approved: reject it.");
                continue;
            }
            chosen.Add((row, value.Decision, value.Reason));
        }
        if (chosen.Count == 0) throw Problems.Of("stale_write", "Every row left to approve changed after the batch was filed: reject them.");
        var approved = chosen.Where(c => c.Decision == "approved").Select(c => c.Row).ToList();
        var now = clock.GetUtcNow().UtcDateTime;
        if (approved.Count > 0) await applier.Apply(proposal, reviewer, stepUp, approved, ct);
        var codes = rows.Where(r => r.RejectionReason is not null).ToDictionary(r => r.Id, r => r.RejectionReason!.Key);
        foreach (var (row, outcome, reason) in chosen)
        {
            row.Decision = outcome;
            row.RejectionReasonId = reason?.Id;
            if (reason is not null) codes[row.Id] = reason.Key;
            row.DecidedById = reviewer.UserId;
            row.DecidedAt = now;
            if (reason is null) continue;
            await auditor.Record(new AuditEntry("proposal.batch_row_rejected", Kinds.ObligationTarget, row.SubjectId, proposal.Title,
                $"Kept the scope as it is: a row of {proposal.Title} was rejected.",
                new { terms = ProposalApplier.BatchTerms(row.Before) },
                new { decision = outcome, rejectionCode = reason.Key, proposal = proposal.Id.ToString(), batchRow = row.Id.ToString() },
                Actor: reviewer.Actor, StepUpEventId: stepUp), ct);
        }
        var note = decision.Note.Trim();
        if (note.Length > 0) proposal.ReviewNote = note;
        if (rows.All(r => r.Decision != "pending"))
        {
            var anyApproved = rows.Any(r => r.Decision == "approved");
            var shared = codes.Values.Distinct().ToList();
            proposal.Status = anyApproved ? "approved" : "rejected";
            proposal.ReviewedById = reviewer.UserId;
            proposal.ReviewedAt = now;
            proposal.AppliedAt = anyApproved ? now : null;
            proposal.RejectionCode = anyApproved || shared.Count != 1 ? "" : shared[0];
        }
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("proposal.batch_decided", ProposalLogic.SubjectType, proposal.Id, proposal.Title,
            $"Decided {chosen.Count} of {rows.Count} rows: {proposal.Title}", new { status = "open" },
            new
            {
                status = proposal.Status,
                rows = rows.Select(r => new { rowId = r.Id.ToString(), subjectId = r.SubjectId.ToString(), decision = r.Decision, rejectionCode = codes.GetValueOrDefault(r.Id, "") }),
            }, Actor: reviewer.Actor, StepUpEventId: stepUp), ct);
        return proposal;
    }
}
