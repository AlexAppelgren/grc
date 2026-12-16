using ComplianceWatch.Platform;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Watch;

internal sealed record TermRow(Guid Id, string Key, Guid DimensionId, string DimensionKey, string? DimensionKind);

/// <summary>
/// Writing a change's library facts (WAT-02 to WAT-04, AGT-01, AGT-07, AUD-01, D-74): a run
/// registers what it sighted, the pages and timeline, and the obligations it affects; an
/// agent suggests and somebody else confirms. Everything filed is a suggestion naming its
/// suggester; only Confirm writes a confirmation. Fetched text is untrusted: every string
/// read off a page goes through the content screen and what it finds goes in
/// change_document.risk_flags, never followed. What the source gateway's screen found on a
/// page the filing agent read goes there too, from the app's own fetch rows and whatever the
/// agent reported (FetchedFlags). Every write goes through the watch door and the audit;
/// every refusal comes before the write.
/// </summary>
public sealed class ChangesLogic(AppDb db, Caller caller, Auditor auditor, WatchSettings settings, TimeProvider clock, IHttpContextAccessor http, ReadingLogic reading, Agents.FetchedFlags fetched)
{
    private const string Subject = "regulatory_change";

    // ------------------------------------------------------------------ gates

    /// <summary>A change's facts: an agent with changes:write, or a library editor with proposals.review. A read-only credential writes nothing.</summary>
    public void RequireWriter()
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.Kind == CallerKind.Machine)
        {
            if (caller.AgentAccessId is not null) throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
            if (!caller.HasScope(Permissions.Scopes.ChangesWrite))
                throw new ProblemException(403, "scope_missing", $"This credential does not hold the scope {Permissions.Scopes.ChangesWrite}.") { RequiredPermission = Permissions.Scopes.ChangesWrite };
            return;
        }
        if (!caller.Has(Permissions.ProposalsReview))
            throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = Permissions.ProposalsReview };
        if (caller.IsReadOnlyCredential) throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
    }

    /// <summary>
    /// Who may confirm curated facts (D-74): an agent bound to a definition with
    /// proposals:review, or a person with proposals.review and a fresh step-up, whose id is
    /// returned for the audit row. An agent never steps up.
    /// </summary>
    public Guid? RequireConfirmer()
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.Kind == CallerKind.Machine)
        {
            if (caller.AgentAccessId is not null || !caller.HasScope(Permissions.Scopes.ProposalsReview))
                throw new ProblemException(403, "scope_missing", $"This credential does not hold the scope {Permissions.Scopes.ProposalsReview}.") { RequiredPermission = Permissions.Scopes.ProposalsReview };
            if (caller.AgentId is null)
                throw new ProblemException(403, "agent_not_bound", "This credential is bound to no agent definition, so its confirmation could not be told apart from the suggestion.");
            return null;
        }
        if (!caller.Has(Permissions.ProposalsReview))
            throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = Permissions.ProposalsReview };
        return Gates.EnforceStepUp(http.HttpContext!);
    }

    /// <summary>A person's fresh step-up, or null. Correcting facts needs none; overturning a confirmation does, and the write demands it then.</summary>
    public Guid? FreshStepUp()
    {
        if (caller.Kind != CallerKind.Person) return null;
        try
        {
            return Gates.EnforceStepUp(http.HttpContext!);
        }
        catch (ProblemException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ registration

    /// <summary>
    /// File a reform: 201 with the new change, or 200 with the one already held under this
    /// stable key (the merge of AC-WAT1). An agent names an open run of its own; a new change
    /// past WATCH_RUN_MAX_CHANGES is run_budget_exhausted, a second sighting is not counted.
    /// </summary>
    public async Task<(bool Created, WatchChange Change)> Register(WatchChangeInput body, CancellationToken ct)
    {
        RequireWriter();
        Check.Text("stableKey", body.StableKey, 1, 120);
        if (!Check.StableKey().IsMatch(body.StableKey)) throw Problems.Invalid("stableKey", "pattern", "stableKey is letters, digits, - and _ only.");
        Check.Text("title", body.Title, 1, 300);
        Check.Text("changeType", body.ChangeType, 1, 80);
        Check.Text("authorityLabel", body.AuthorityLabel, 1, 200);
        Check.Text("summary", body.Summary, 1, 4000);
        Check.Text("sourceLabel", body.SourceLabel, 1, 300);
        Check.Url("sourceUrl", body.SourceUrl);
        Check.Optional("keyDateLabel", body.KeyDateLabel, 200);
        Check.Optional("recurrenceRule", body.RecurrenceRule, 500);
        Check.Optional("model", body.Model, 200);
        var keyPrecision = Check.Precision("keyDatePrecision", body.KeyDatePrecision);
        var publishedPrecision = Check.Precision("publishedPrecision", body.PublishedPrecision);
        var typeConfidence = Check.Confidence("changeTypeConfidence", body.ChangeTypeConfidence);
        var documents = Check.Items("documents", body.Documents, 50);
        foreach (var d in documents) Check.Document(d);
        var events = Check.Items("events", body.Events, 50);
        foreach (var e in events) Check.Event(e);
        var flagKeys = Check.Items("flags", body.Flags, 50);
        var termIds = Check.Items("termIds", body.TermIds, 100);
        var linkInputs = Check.Items("obligationLinks", body.ObligationLinks, 200);
        Check.SoWhat(body.SoWhat);

        var run = caller.Kind == CallerKind.Machine || body.AgentRunId is not null ? await Runs.RequireOpen(db, caller, body.AgentRunId, ct) : null;
        var editorId = caller.IsPerson ? caller.UserId : null;
        var changeType = (await WatchRead.ResolveKeys(db, WatchRead.ChangeType, [body.ChangeType], ct))[0];
        var flags = await WatchRead.ResolveKeys(db, WatchRead.Flag, flagKeys, ct);
        var terms = await ResolveTerms(termIds, ct);
        var urgency = body.SuggestedUrgency is null ? null : (await WatchRead.ResolveKeys(db, WatchRead.Urgency, [body.SuggestedUrgency], ct))[0];
        var authorityId = await AuthorityNamed(body.AuthorityCode, ct);
        var links = OneLinkPerObligation(linkInputs);
        await ActiveObligations(links.Keys, ct);
        // The change's own flags: the screen of its text, and what the gateway found on the pages it names as its source.
        var read = await fetched.For(run?.Id, caller.MachineId, ct);
        var riskFlags = ContentScreen.ScreenAll([body.Title, body.Summary]).Union(read.Of([body.SourceUrl, .. events.Select(e => e.SourceUrl)]))
            .Order(StringComparer.Ordinal).ToList();
        if (documents.Count(d => d.IsPrimary) > 1)
            throw Problems.Of("validation_error", "Only one page of a change is the primary one. Mark the page the reform is chiefly about and attach the rest beside it.");
        // A flag is kept on a page: a flagged change filed with none keeps it on its source page.
        if (documents.Count == 0 && riskFlags.Count > 0) documents = [new WatchChangeDocumentInput(body.SourceUrl, IsPrimary: true)];

        // Two calls filing the same change at once: the second waits here and merges into the first's row, where it would have failed on the unique key.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"watch:change:" + body.StableKey}))", ct);
        var existing = await db.RegulatoryChanges.AsTracking().FirstOrDefaultAsync(c => c.StableKey == body.StableKey, ct);
        // Under the change's lock, as a confirmation checks its pages: a page added here is seen by it or waits for it.
        if (existing is not null) return (false, await Merge(await Lock(existing.Id, ct), body, events, documents, riskFlags, read, run, ct));

        await RequireRegime(terms, ct);
        await RequireStandardsBody(terms, authorityId, ct);
        var origin = run is not null ? "agent" : "user";
        var (byPerson, byAgent, byKey) = (editorId, run?.AgentId, run?.MachinePrincipalId);
        var change = new RegulatoryChange
        {
            Id = Guid.CreateVersion7(),
            StableKey = body.StableKey,
            Title = body.Title,
            ChangeTypeId = changeType.Id,
            ChangeTypeSuggested = true,
            ChangeTypeConfidence = typeConfidence,
            ChangeTypeSuggestedById = byPerson,
            ChangeTypeSuggestedByAgentId = byAgent,
            ChangeTypeSuggestedByApiKeyId = byKey,
            AuthorityId = authorityId,
            AuthorityLabel = body.AuthorityLabel,
            PublishedOn = body.PublishedOn,
            PublishedPrecision = publishedPrecision,
            Summary = body.Summary,
            SoWhatDraft = "",
            SuggestedUrgencyId = urgency?.Id,
            KeyDate = body.KeyDate,
            KeyDatePrecision = keyPrecision,
            KeyDateLabel = body.KeyDateLabel ?? "",
            RecurrenceRule = body.RecurrenceRule ?? "",
            SourceLabel = body.SourceLabel,
            SourceUrl = body.SourceUrl,
            Status = "active",
            Origin = origin,
            AgentRunId = run?.Id,
            Model = body.Model ?? "",
            FirstSeenAt = clock.GetUtcNow().UtcDateTime,
        };
        await using (await WatchDoor.Open(db, ct))
        {
            if (run is not null)
                await Runs.Spend(db, run.Id, () => db.RegulatoryChanges.CountAsync(c => c.AgentRunId == run.Id, ct), settings.WatchRunMaxChanges, "change", "changes", ct);
            db.RegulatoryChanges.Add(change);
            foreach (var entry in events) db.ChangeEvents.Add(NewEvent(change.Id, entry));
            foreach (var page in documents) db.ChangeDocuments.Add(NewDocument(change.Id, page, riskFlags, read, page.IsDuplicate));
            foreach (var flag in flags)
                db.ChangeTerms.Add(new ChangeTerm { Id = Guid.CreateVersion7(), ChangeId = change.Id, FlagId = flag.Id, Suggested = true, SuggestedById = byPerson, SuggestedByAgentId = byAgent, SuggestedByApiKeyId = byKey });
            foreach (var term in terms)
                db.ChangeTerms.Add(new ChangeTerm { Id = Guid.CreateVersion7(), ChangeId = change.Id, TermId = term.Id, Suggested = true, SuggestedById = byPerson, SuggestedByAgentId = byAgent, SuggestedByApiKeyId = byKey });
            foreach (var (obligationId, link) in links)
                db.ChangeObligations.Add(new ChangeObligation
                {
                    Id = Guid.CreateVersion7(), ChangeId = change.Id, ObligationId = obligationId, Origin = origin, Confidence = Check.Confidence("obligationLinks.confidence", link.Confidence),
                    SuggestedById = byPerson, SuggestedByAgentId = byAgent, SuggestedByApiKeyId = byKey,
                });
            await db.SaveChangesAsync(ct);
            if (body.SoWhat is not null) await StoreSoWhat(change, body.SoWhat, run?.Id, ct);
            if (run is not null)
            {
                // The run's classification is AI output (AUD-02, D-66): bleqq made no model call, so the metadata is the run's own account.
                var (model, version) = body.SoWhat is null ? (run.Model, run.PipelineVersion) : (body.SoWhat.Model, body.SoWhat.ModelVersion);
                var parts = new List<string> { $"change_type:{changeType.Key}" };
                parts.AddRange(flags.Select(f => $"flag:{f.Key}"));
                parts.AddRange(terms.Select(t => $"{t.DimensionKey}:{t.Key}"));
                if (urgency is not null) parts.Add($"urgency:{urgency.Key}");
                AiLog.Add(db, settings, clock, "scope_suggestion", model, version, string.Join("\n", parts),
                    [new AiCitation(body.SourceLabel, body.SourceUrl)], run.Id, Subject, change.Id);
            }
            await auditor.Record(new AuditEntry("change.registered", Subject, change.Id, change.Title, $"{caller.Label} registered a regulatory change.",
                After: new { stableKey = change.StableKey, title = change.Title, authorityLabel = change.AuthorityLabel, keyDate = change.KeyDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), sourceUrl = change.SourceUrl, riskFlags }), ct);
        }
        return (true, await reading.ChangeOut(change.Id, ct));
    }

    /// <summary>A second sighting (AC-WAT1): missing pages, milestones and a missing draft are added; the change's own fields stay.
    /// A page the change already carries keeps its flags and gains the ones this sighting brings.</summary>
    private async Task<WatchChange> Merge(RegulatoryChange change, WatchChangeInput body, IReadOnlyList<WatchChangeEventInput> events,
        IReadOnlyList<WatchChangeDocumentInput> documents, List<string> riskFlags, Agents.FlaggedPages read, AgentRun? run, CancellationToken ct)
    {
        var addedDocuments = new List<string>();
        var addedEvents = new List<string>();
        await using (await WatchDoor.Open(db, ct))
        {
            foreach (var entry in events)
            {
                if (await db.ChangeEvents.AnyAsync(e => e.ChangeId == change.Id && e.Label == entry.Label, ct) || addedEvents.Contains(entry.Label)) continue;
                db.ChangeEvents.Add(NewEvent(change.Id, entry));
                addedEvents.Add(entry.Label);
            }
            foreach (var page in documents)
            {
                if (addedDocuments.Contains(page.Url)) continue;
                if (await db.ChangeDocuments.AsTracking().FirstOrDefaultAsync(d => d.ChangeId == change.Id && d.Url == page.Url, ct) is { } held)
                {
                    var flags = held.RiskFlags.Union(PageFlags(page, riskFlags, read)).Order(StringComparer.Ordinal).ToList();
                    if (!flags.SequenceEqual(held.RiskFlags)) held.RiskFlags = flags;
                    continue;
                }
                db.ChangeDocuments.Add(NewDocument(change.Id, page, riskFlags, read, duplicate: true));
                addedDocuments.Add(page.Url);
            }
            await db.SaveChangesAsync(ct);
            if (body.SoWhat is not null && change.SoWhatDraft.Length == 0) await StoreSoWhat(change, body.SoWhat, run?.Id, ct);
            await auditor.Record(new AuditEntry("change.updated", Subject, change.Id, change.Title, $"{caller.Label} sighted a registered change again.",
                After: new { stableKey = change.StableKey, documents = addedDocuments, events = addedEvents, riskFlags }), ct);
        }
        return await reading.ChangeOut(change.Id, ct);
    }

    /// <summary>Attach one fetched page. (change, url) is unique, so a retry answers the existing page.</summary>
    public async Task<WatchChangeDocument> AddDocument(Guid changeId, WatchChangeDocumentInput body, CancellationToken ct)
    {
        Check.Document(body);
        // Under the change's lock, as a confirmation checks its pages: a page added here is seen by it or waits for it.
        var change = await Lock(changeId, ct);
        var existing = await db.ChangeDocuments.FirstOrDefaultAsync(d => d.ChangeId == changeId && d.Url == body.Url, ct);
        if (existing is not null)
        {
            await auditor.Record(new AuditEntry("regulatory_change.document_replayed", Subject, change.Id, change.Title,
                $"{caller.Label} retried a page the change already carried.", After: new { url = body.Url }), ct);
            return ReadingLogic.Document(existing);
        }
        if (body.IsPrimary && await db.ChangeDocuments.AnyAsync(d => d.ChangeId == changeId && d.IsPrimary, ct))
            throw Problems.Of("validation_error", "This change already has a primary page. Attach the new one as a further page, or correct the one that is already there.");
        // The route names no run, so the pages are the ones this principal asked the gateway for.
        var document = NewDocument(change.Id, body, ContentScreen.ScreenAll([change.Title, change.Summary]), await fetched.For(null, caller.MachineId, ct), body.IsDuplicate);
        await using (await WatchDoor.Open(db, ct))
        {
            db.ChangeDocuments.Add(document);
            await auditor.Record(new AuditEntry("regulatory_change.document_added", Subject, change.Id, change.Title,
                $"{caller.Label} attached a page a change was found on.", After: new { url = document.Url, riskFlags = document.RiskFlags }), ct);
        }
        return ReadingLogic.Document(document);
    }

    // ------------------------------------------------------------------ correcting facts

    /// <summary>
    /// Correct a change's library facts under a lock on the change. flags and termIds replace
    /// their whole set. An agent may not set status or supersededBy, and may not drop a
    /// confirmed fact; a person may, with a fresh step-up recorded on the audit row.
    /// </summary>
    public async Task<WatchChange> UpdateFacts(Guid changeId, WatchChangePatch body, CancellationToken ct)
    {
        RequireWriter();
        var stepUp = FreshStepUp();
        if (body.Title is not null) Check.Text("title", body.Title, 1, 300);
        if (body.Summary is not null) Check.Text("summary", body.Summary, 1, 4000);
        if (body.ChangeType is not null) Check.Text("changeType", body.ChangeType, 1, 80);
        Check.Items("flags", body.Flags, 50);
        Check.Items("termIds", body.TermIds, 100);
        Check.Optional("keyDateLabel", body.KeyDateLabel, 200);
        if (body.KeyDatePrecision is not null) Check.Precision("keyDatePrecision", body.KeyDatePrecision);
        if (body.Status is not null) Check.OneOf("status", body.Status, ["active", "superseded", "withdrawn"]);
        Check.SoWhat(body.SoWhat);
        var (byPerson, byAgent, byKey) = Suggester();
        var mayOverturn = caller.Kind == CallerKind.Person && stepUp is not null;
        await using (await WatchDoor.Open(db, ct))
        {
            var change = await Lock(changeId, ct);
            if (caller.Kind == CallerKind.Machine)
            {
                var named = new[] { body.Status is null ? null : "status", body.SupersededBy is null ? null : "supersededBy" }.OfType<string>().ToList();
                if (named.Count > 0)
                    throw Problems.Of("editor_only_field", $"{string.Join(", ", named)} is a library editor's to set, not an agent's. Register the replacing change and leave the supersession to review.");
            }
            var changeType = body.ChangeType is null ? null : (await WatchRead.ResolveKeys(db, WatchRead.ChangeType, [body.ChangeType], ct))[0];
            var flags = body.Flags is null ? null : await WatchRead.ResolveKeys(db, WatchRead.Flag, body.Flags, ct);
            var terms = body.TermIds is null ? null : await ResolveTerms(body.TermIds, ct);
            if (terms is not null)
            {
                await RequireRegime(terms, ct);
                await RequireStandardsBody(terms, change.AuthorityId, ct);
            }
            if (body.SupersededBy is { } replacing)
            {
                if (replacing == change.Id) throw Problems.Of("validation_error", "A change cannot supersede itself.");
                if (!await db.RegulatoryChanges.AnyAsync(c => c.Id == replacing, ct))
                    throw Problems.Of("unknown_key", $"Not a change of the library: {replacing}. Register the replacing change before naming it.");
            }
            if (changeType is not null && changeType.Id != change.ChangeTypeId && !change.ChangeTypeSuggested) RefuseConfirmed("the type", stepUp);
            if (flags is not null && (await ConfirmedTermIds(change.Id, flag: true, ct)).Except(flags.Select(f => f.Id)).Any()) RefuseConfirmed("a flag", stepUp);
            if (terms is not null && (await ConfirmedTermIds(change.Id, flag: false, ct)).Except(terms.Select(t => t.Id)).Any()) RefuseConfirmed("a scope term", stepUp);
            var before = await FactsOf(change, ct);

            var found = ContentScreen.ScreenAll(new[] { body.Title, body.Summary }.OfType<string>());
            if (found.Count > 0)
                foreach (var document in await db.ChangeDocuments.AsTracking().Where(d => d.ChangeId == change.Id).ToListAsync(ct))
                {
                    var merged = document.RiskFlags.Union(found).Distinct().Order(StringComparer.Ordinal).ToList();
                    if (!merged.SequenceEqual(document.RiskFlags)) document.RiskFlags = merged;
                }
            if (body.Title is not null) change.Title = body.Title;
            if (body.Summary is not null) change.Summary = body.Summary;
            if (body.KeyDate is not null) change.KeyDate = body.KeyDate;
            if (body.KeyDatePrecision is not null) change.KeyDatePrecision = body.KeyDatePrecision;
            if (body.KeyDateLabel is not null) change.KeyDateLabel = body.KeyDateLabel;
            if (body.Status is not null) change.Status = body.Status;
            if (body.SupersededBy is not null) change.SupersededById = body.SupersededBy;
            if (changeType is not null && changeType.Id != change.ChangeTypeId)
            {
                // A new type is this caller's suggestion; the old type's confirmation goes with it.
                change.ChangeTypeId = changeType.Id;
                change.ChangeTypeSuggested = true;
                change.ChangeTypeConfidence = null;
                (change.ChangeTypeSuggestedById, change.ChangeTypeSuggestedByAgentId, change.ChangeTypeSuggestedByApiKeyId) = (byPerson, byAgent, byKey);
                (change.ChangeTypeConfirmedById, change.ChangeTypeConfirmedByAgentId, change.ChangeTypeConfirmedByApiKeyId, change.ChangeTypeConfirmedAt) = (null, null, null, null);
            }
            await db.SaveChangesAsync(ct);
            if (flags is not null) await ReplaceTermLinks(change.Id, flag: true, flags.Select(f => f.Id).ToList(), mayOverturn, ct);
            if (terms is not null) await ReplaceTermLinks(change.Id, flag: false, terms.Select(t => t.Id).ToList(), mayOverturn, ct);
            if (body.SoWhat is not null) await StoreSoWhat(change, body.SoWhat, null, ct);
            var after = await FactsOf(change, ct);
            await auditor.Record(new AuditEntry("regulatory_change.facts_updated", Subject, change.Id, change.Title,
                $"{caller.Label} corrected the facts of a registered change.", Before: before,
                After: found.Count > 0 ? new { after.Title, after.ChangeType, after.Status, after.KeyDate, after.Flags, after.Terms, RiskFlags = found } : after,
                StepUpEventId: stepUp), ct);
        }
        return await reading.ChangeOut(changeId, ct);
    }

    private sealed record FactsRecord(string Title, string ChangeType, string Status, string? KeyDate, List<string> Flags, List<string> Terms);

    private async Task<FactsRecord> FactsOf(RegulatoryChange change, CancellationToken ct)
    {
        var typeKey = await db.ChangeTypes.Where(t => t.Id == change.ChangeTypeId).Select(t => t.Key).FirstAsync(ct);
        var links = await db.ChangeTerms.Where(t => t.ChangeId == change.Id)
            .Select(t => new { Flag = t.Flag == null ? null : t.Flag.Key, Term = t.Term == null ? null : t.Term.Key }).ToListAsync(ct);
        return new FactsRecord(change.Title, typeKey, change.Status, change.KeyDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            links.Select(l => l.Flag).OfType<string>().Order(StringComparer.Ordinal).ToList(), links.Select(l => l.Term).OfType<string>().Order(StringComparer.Ordinal).ToList());
    }

    private async Task<List<Guid>> ConfirmedTermIds(Guid changeId, bool flag, CancellationToken ct) =>
        (await db.ChangeTerms.Where(t => t.ChangeId == changeId && !t.Suggested && (flag ? t.FlagId != null : t.TermId != null))
            .Select(t => flag ? t.FlagId : t.TermId).ToListAsync(ct)).OfType<Guid>().ToList();

    /// <summary>One kind of term link replaced by the set sent. A confirmed row the set keeps stays; one it leaves out goes only for a stepped-up person.</summary>
    private async Task ReplaceTermLinks(Guid changeId, bool flag, List<Guid> wanted, bool mayOverturn, CancellationToken ct)
    {
        var (byPerson, byAgent, byKey) = Suggester();
        var stored = db.ChangeTerms.Where(t => t.ChangeId == changeId && (flag ? t.FlagId != null : t.TermId != null));
        await stored.Where(t => t.Suggested).ExecuteDeleteAsync(ct);
        if (mayOverturn)
            await stored.Where(t => !wanted.Contains(flag ? t.FlagId!.Value : t.TermId!.Value)).ExecuteDeleteAsync(ct);
        var kept = (await stored.Select(t => flag ? t.FlagId : t.TermId).ToListAsync(ct)).OfType<Guid>().ToHashSet();
        foreach (var id in wanted.Where(id => !kept.Contains(id)))
            db.ChangeTerms.Add(new ChangeTerm
            {
                Id = Guid.CreateVersion7(), ChangeId = changeId, FlagId = flag ? id : null, TermId = flag ? null : id, Suggested = true,
                SuggestedById = byPerson, SuggestedByAgentId = byAgent, SuggestedByApiKeyId = byKey,
            });
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ timeline

    /// <summary>Add one milestone. The same label with the same values is a replay; with other values a 409 duplicate_key.</summary>
    public async Task<WatchChangeEvent> AddEvent(Guid changeId, WatchChangeEventInput body, CancellationToken ct)
    {
        RequireWriter();
        Check.Event(body);
        var change = await db.RegulatoryChanges.FirstOrDefaultAsync(c => c.Id == changeId, ct) ?? throw Problems.NotFound();
        var existing = await db.ChangeEvents.Where(e => e.ChangeId == changeId && e.Label == body.Label).OrderBy(e => e.SortOrder).ThenBy(e => e.Id).FirstOrDefaultAsync(ct);
        if (existing is not null)
        {
            if (EventValues(existing) != EventValues(NewEvent(changeId, body)))
                throw Problems.Of("duplicate_key", "This change already has a milestone with this label and other dates. Correct that entry instead of adding a second one with the same label.");
            await auditor.Record(new AuditEntry("regulatory_change.event_replayed", Subject, change.Id, change.Title,
                $"{caller.Label} retried a milestone the timeline already had.", After: EventValues(existing)), ct);
            return ReadingLogic.EventOut(existing);
        }
        var row = NewEvent(changeId, body);
        await using (await WatchDoor.Open(db, ct))
        {
            db.ChangeEvents.Add(row);
            await auditor.Record(new AuditEntry("regulatory_change.event_added", Subject, change.Id, change.Title,
                $"{caller.Label} added a milestone to a change's timeline.", After: EventValues(row)), ct);
        }
        return ReadingLogic.EventOut(row);
    }

    /// <summary>Correct one milestone: the body is the whole entry as it should now read. An entry of another change is 404.</summary>
    public async Task<WatchChangeEvent> UpdateEvent(Guid changeId, Guid eventId, WatchChangeEventInput body, CancellationToken ct)
    {
        RequireWriter();
        Check.Event(body);
        var change = await db.RegulatoryChanges.FirstOrDefaultAsync(c => c.Id == changeId, ct) ?? throw Problems.NotFound();
        var row = await db.ChangeEvents.AsTracking().FirstOrDefaultAsync(e => e.Id == eventId && e.ChangeId == changeId, ct) ?? throw Problems.NotFound();
        var before = EventValues(row);
        var wanted = NewEvent(changeId, body);
        (row.Label, row.EventDate, row.DatePrecision, row.Occurred, row.SortOrder, row.SourceUrl) =
            (wanted.Label, wanted.EventDate, wanted.DatePrecision, wanted.Occurred, wanted.SortOrder, wanted.SourceUrl);
        await using (await WatchDoor.Open(db, ct))
        {
            await auditor.Record(new AuditEntry("regulatory_change.event_updated", Subject, change.Id, change.Title,
                $"{caller.Label} corrected a milestone on a change's timeline.", Before: before, After: EventValues(row)), ct);
        }
        return ReadingLogic.EventOut(row);
    }

    private sealed record EventRecord(string Label, string? EventDate, string DatePrecision, bool Occurred, int SortOrder, string? SourceUrl);

    private static EventRecord EventValues(ChangeEvent e) =>
        new(e.Label, e.EventDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), e.DatePrecision, e.Occurred, e.SortOrder, WatchRead.Blank(e.SourceUrl));

    // ------------------------------------------------------------------ obligation links

    /// <summary>Replace the library-side set of obligations a change affects (WAT-04). Dropping a confirmed link needs a stepped-up person.</summary>
    public async Task<IReadOnlyList<WatchObligationLink>> SetLinks(Guid changeId, IReadOnlyList<WatchObligationLinkInput> body, CancellationToken ct)
    {
        RequireWriter();
        var stepUp = FreshStepUp();
        Check.Items("body", body, 200);
        var origin = caller.Kind == CallerKind.Machine ? "agent" : "user";
        var (byPerson, byAgent, byKey) = Suggester();
        await using (await WatchDoor.Open(db, ct))
        {
            var change = await Lock(changeId, ct);
            var wanted = OneLinkPerObligation(body);
            await ActiveObligations(wanted.Keys, ct);
            var stored = await db.ChangeObligations.Where(l => l.ChangeId == changeId).ToListAsync(ct);
            var confirmed = stored.Where(l => l.ConfirmedAt is not null).Select(l => l.ObligationId).ToHashSet();
            if (confirmed.Except(wanted.Keys).Any()) RefuseConfirmed("an obligation link", stepUp);
            var before = stored.Select(l => l.ObligationId.ToString()).Order(StringComparer.Ordinal).ToList();
            await db.ChangeObligations.Where(l => l.ChangeId == changeId && l.ConfirmedAt == null).ExecuteDeleteAsync(ct);
            if (caller.Kind == CallerKind.Person && stepUp is not null)
            {
                var keep = wanted.Keys.ToList();
                await db.ChangeObligations.Where(l => l.ChangeId == changeId && !keep.Contains(l.ObligationId)).ExecuteDeleteAsync(ct);
            }
            foreach (var (obligationId, link) in wanted.Where(w => !confirmed.Contains(w.Key)))
                db.ChangeObligations.Add(new ChangeObligation
                {
                    Id = Guid.CreateVersion7(), ChangeId = changeId, ObligationId = obligationId, Origin = origin, Confidence = Check.Confidence("confidence", link.Confidence),
                    SuggestedById = byPerson, SuggestedByAgentId = byAgent, SuggestedByApiKeyId = byKey,
                });
            await auditor.Record(new AuditEntry("regulatory_change.obligations_replaced", Subject, change.Id, change.Title,
                $"{caller.Label} set the obligations a registered change affects.", Before: new { obligations = before },
                After: new { obligations = wanted.Keys.Select(k => k.ToString()).Order(StringComparer.Ordinal).ToList() }, StepUpEventId: stepUp), ct);
        }
        return (await reading.Links([changeId], false, ct)).GetValueOrDefault(changeId) ?? [];
    }

    // ------------------------------------------------------------------ confirmation

    /// <summary>
    /// Confirm the named curated facts for the shared library (WAT-03, WAT-04, D-74). Nobody
    /// confirms their own suggestion (own_suggestion) and an agent never confirms one its own
    /// definition filed (same_agent); the database holds the same. An agent never confirms a
    /// change with a risk-flagged page (risk_flagged, H40), and logs its decision as an
    /// agent_review model call (D-80). Nothing new to confirm writes nothing, unless it is the
    /// run's first decision on this change.
    /// </summary>
    public async Task<WatchConsoleChangeRow> Confirm(Guid changeId, WatchCurationConfirmInput body, CancellationToken ct)
    {
        var stepUp = RequireConfirmer();
        var flagKeys = Check.Items("flags", body.Flags, 50);
        var termIds = Check.Items("termIds", body.TermIds, 100);
        var obligationIds = Check.Items("obligationIds", body.ObligationIds, 200);
        if (body.Decision is { } decision)
        {
            Check.Text("decision.output", decision.Output, 1, 20000);
            Check.Text("decision.model", decision.Model, 1, 120);
            Check.Text("decision.modelVersion", decision.ModelVersion, 1, 120);
            Check.Optional("decision.promptTemplate", decision.PromptTemplate, 200);
            Check.Optional("decision.promptHash", decision.PromptHash, 128);
            Check.Citations("decision.citations", decision.Citations);
        }
        await using (await WatchDoor.Open(db, ct))
        {
            var change = await Lock(changeId, ct);
            AgentRun? run = null;
            if (caller.Kind == CallerKind.Machine)
            {
                if (body.Decision is null)
                    throw Problems.Of("validation_error", "An agent confirms with the model call behind its decision: send decision with the model, its version, what it concluded and the pages it rests on.");
                run = await Runs.RequireOpen(db, caller, body.AgentRunId, ct);
            }
            else if (body.Decision is not null || body.AgentRunId is not null)
                throw Problems.Of("validation_error", "A person's confirmation carries no model decision and no agent run. Leave out decision and agentRunId.");
            if (run is not null && await db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM change_document WHERE change_id = {changeId} AND cardinality(risk_flags) > 0) AS \"Value\"").SingleAsync(ct))
                throw Problems.Of("risk_flagged", "A page of this change carries a flag from the content screen, so an agent cannot confirm its facts: a person reads the flag and decides.");

            var termLinks = await db.ChangeTerms.Where(t => t.ChangeId == changeId && ((t.Flag != null && flagKeys.Contains(t.Flag.Key)) || (t.TermId != null && termIds.Contains(t.TermId.Value))))
                .Select(t => new { Link = t, FlagKey = t.Flag == null ? null : t.Flag.Key }).ToListAsync(ct);
            var obligationLinks = await db.ChangeObligations.Where(l => l.ChangeId == changeId && obligationIds.Contains(l.ObligationId)).ToListAsync(ct);
            var typeKey = await db.ChangeTypes.Where(t => t.Id == change.ChangeTypeId).Select(t => t.Key).FirstAsync(ct);
            var typeNamed = body.ChangeType is not null;
            var missing = new List<string>();
            if (typeNamed && body.ChangeType != typeKey) missing.Add($"the type {body.ChangeType}");
            missing.AddRange(flagKeys.Where(k => termLinks.All(t => t.FlagKey != k)).Select(k => $"the flag {k}"));
            missing.AddRange(termIds.Where(id => termLinks.All(t => t.Link.TermId != id)).Select(id => $"the term {id}"));
            missing.AddRange(obligationIds.Where(id => obligationLinks.All(l => l.ObligationId != id)).Select(id => $"the obligation {id}"));
            if (missing.Count > 0)
                throw Problems.Of("validation_error", $"This change does not carry {string.Join(", ", missing)}. Confirm only what the change carries now; read it again, and a type, a link or a term is corrected through the curation routes first.");
            if (!typeNamed && termLinks.Count == 0 && obligationLinks.Count == 0)
                throw Problems.Of("validation_error", "Name at least one fact to confirm: the type, a flag, a scope term or a linked obligation.");

            var suggesters = termLinks.Select(t => (t.Link.SuggestedById, t.Link.SuggestedByApiKeyId, t.Link.SuggestedByAgentId))
                .Concat(obligationLinks.Select(l => (l.SuggestedById, l.SuggestedByApiKeyId, l.SuggestedByAgentId))).ToList();
            if (typeNamed) suggesters.Add((change.ChangeTypeSuggestedById, change.ChangeTypeSuggestedByApiKeyId, change.ChangeTypeSuggestedByAgentId));
            var me = caller.UserId ?? caller.MachineId;
            foreach (var (person, key, agent) in suggesters)
            {
                if (me is not null && (me == person || me == key))
                    throw Problems.Of("own_suggestion", caller.IsPerson
                        ? "You filed that fact yourself. A confirmation comes from somebody else: an agent of another definition, or another person."
                        : "This credential suggested that fact itself. A confirmation comes from an agent of another definition and credential.");
                if (agent is not null && agent == caller.AgentId)
                    throw Problems.Of("same_agent", "Another credential of the same agent suggested that fact. A confirmation comes from an agent of another definition.");
            }
            var names = new List<string>();
            if (typeNamed && change.ChangeTypeSuggested) names.Add($"changeType:{typeKey}");
            names.AddRange(termLinks.Where(t => t.Link.Suggested).Select(t => t.FlagKey is not null ? $"flag:{t.FlagKey}" : $"term:{t.Link.TermId}"));
            names.AddRange(obligationLinks.Where(l => l.ConfirmedAt is null).Select(l => $"obligation:{l.ObligationId}"));
            if (names.Count == 0 && (run is null || await db.AiGenerations.AnyAsync(g => g.AgentRunId == run.Id && g.Purpose == "agent_review" && g.SubjectType == Subject && g.SubjectId == changeId, ct)))
                return await reading.ConsoleRow(changeId, ct);

            var byPerson = caller.IsPerson ? caller.UserId : null;
            var byKey = caller.Kind == CallerKind.Machine ? caller.MachineId : null;
            var byAgent = caller.Kind == CallerKind.Machine ? caller.AgentId : null;
            var now = clock.GetUtcNow().UtcDateTime;
            if (typeNamed && change.ChangeTypeSuggested)
            {
                change.ChangeTypeSuggested = false;
                (change.ChangeTypeConfirmedById, change.ChangeTypeConfirmedByApiKeyId, change.ChangeTypeConfirmedByAgentId, change.ChangeTypeConfirmedAt) = (byPerson, byKey, byAgent, now);
                await db.SaveChangesAsync(ct);
            }
            var termLinkIds = termLinks.Select(t => t.Link.Id).ToList();
            await db.ChangeTerms.Where(t => termLinkIds.Contains(t.Id) && t.Suggested).ExecuteUpdateAsync(u => u
                .SetProperty(t => t.Suggested, false).SetProperty(t => t.ConfirmedById, byPerson).SetProperty(t => t.ConfirmedByApiKeyId, byKey)
                .SetProperty(t => t.ConfirmedByAgentId, byAgent).SetProperty(t => t.ConfirmedAt, now), ct);
            var linkIds = obligationLinks.Select(l => l.Id).ToList();
            await db.ChangeObligations.Where(l => linkIds.Contains(l.Id) && l.ConfirmedAt == null).ExecuteUpdateAsync(u => u
                .SetProperty(l => l.ConfirmedById, byPerson).SetProperty(l => l.ConfirmedByApiKeyId, byKey)
                .SetProperty(l => l.ConfirmedByAgentId, byAgent).SetProperty(l => l.ConfirmedAt, now), ct);
            Guid? generationId = null;
            if (run is not null && body.Decision is { } d)
                generationId = AiLog.Add(db, settings, clock, "agent_review", d.Model, d.ModelVersion, d.Output, d.Citations, run.Id, Subject, changeId,
                    d.PromptTemplate ?? "", d.PromptHash ?? "").Id;
            await auditor.Record(new AuditEntry("regulatory_change.curation_confirmed", Subject, change.Id, change.Title,
                $"{caller.Label} confirmed facts of a registered change for the shared library.", Before: new { suggested = names },
                After: run is null
                    ? new { confirmed = names, confirmedOrigin = byAgent is not null ? "agent" : "user" }
                    : (object)new { confirmed = names, confirmedOrigin = byAgent is not null ? "agent" : "user", agentRunId = run.Id, generationId },
                StepUpEventId: stepUp), ct);
        }
        return await reading.ConsoleRow(changeId, ct);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The change, locked until the transaction ends, read afresh after the lock; 404 when it is not there.</summary>
    private async Task<RegulatoryChange> Lock(Guid changeId, CancellationToken ct)
    {
        var locked = await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM regulatory_change WHERE id = {changeId} FOR UPDATE").ToListAsync(ct);
        if (locked.Count == 0) throw Problems.NotFound();
        return await db.RegulatoryChanges.AsTracking().FirstAsync(c => c.Id == changeId, ct);
    }

    /// <summary>The suggester columns for what this call files (D-74): a person, or an agent-bound principal and its agent, or nobody.</summary>
    private (Guid? Person, Guid? Agent, Guid? Key) Suggester()
    {
        var bound = caller.Kind == CallerKind.Machine && caller.AgentId is not null;
        return (caller.IsPerson ? caller.UserId : null, bound ? caller.AgentId : null, bound ? caller.MachineId : null);
    }

    /// <summary>Dropping or replacing a confirmed fact: refused outright for an agent; a person needs a fresh step-up.</summary>
    private void RefuseConfirmed(string what, Guid? stepUp)
    {
        var sentence = char.ToUpperInvariant(what[0]) + what[1..];
        if (caller.Kind == CallerKind.Machine)
            throw Problems.Of("confirmed_fact", $"{sentence} on this change has been confirmed, so it is not an agent's to remove. File what you found as a new suggestion instead.");
        if (stepUp is null)
            throw new ProblemException(403, "step_up_required", $"{sentence} on this change has been confirmed. Confirm by signing in again to change it.") { StepUpUrl = "/api/v1/auth/step-up" };
    }

    /// <summary>The drafted "So what?" on the change, its model call logged as AI output, audited (D-66). It stays labelled AI output until a person confirms it on a case.</summary>
    private async Task StoreSoWhat(RegulatoryChange change, WatchSoWhatInput report, Guid? runId, CancellationToken ct)
    {
        var tracked = db.Entry(change).State == EntityState.Detached ? await db.RegulatoryChanges.AsTracking().FirstAsync(c => c.Id == change.Id, ct) : change;
        tracked.SoWhatDraft = report.Text;
        var generation = AiLog.Add(db, settings, clock, "so_what", report.Model, report.ModelVersion, report.Text, report.Citations, runId, Subject, change.Id,
            report.PromptTemplate ?? "", report.PromptHash ?? "");
        await auditor.Record(new AuditEntry("regulatory_change.so_what_drafted", Subject, change.Id, change.Title,
            $"{caller.Label} filed a drafted “So what?” for a change.",
            After: new { generationId = generation.Id, model = report.Model, modelVersion = report.ModelVersion, modelMetadataReportedByAgent = true, citations = report.Citations.Select(c => c.Url).ToList() }), ct);
    }

    private static ChangeEvent NewEvent(Guid changeId, WatchChangeEventInput e) => new()
    {
        Id = Guid.CreateVersion7(), ChangeId = changeId, Label = e.Label, EventDate = e.EventDate, DatePrecision = e.DatePrecision ?? "day",
        Occurred = e.Occurred, SortOrder = e.SortOrder, SourceUrl = e.SourceUrl ?? "",
    };

    private static ChangeDocument NewDocument(Guid changeId, WatchChangeDocumentInput page, List<string> riskFlags, Agents.FlaggedPages read, bool duplicate) => new()
    {
        Id = Guid.CreateVersion7(), ChangeId = changeId, Url = page.Url, Title = page.Title ?? "", Publisher = page.Publisher ?? "",
        FetchedAt = page.FetchedAt?.ToUniversalTime(), ContentHash = page.ContentHash ?? "", IsPrimary = page.IsPrimary && !duplicate, IsDuplicate = duplicate,
        RiskFlags = PageFlags(page, riskFlags, read),
    };

    /// <summary>One page's flags: the change's own, what the run reported, the screen of this page's headline, and what the
    /// source gateway's screen found when the filing agent read this address.</summary>
    private static List<string> PageFlags(WatchChangeDocumentInput page, List<string> riskFlags, Agents.FlaggedPages read) =>
        riskFlags.Concat(page.RiskFlags ?? []).Concat(ContentScreen.Screen(page.Title ?? "")).Concat(read.Of([page.Url])).Distinct().Order(StringComparer.Ordinal).ToList();

    private static Dictionary<Guid, WatchObligationLinkInput> OneLinkPerObligation(IReadOnlyList<WatchObligationLinkInput> body)
    {
        var links = new Dictionary<Guid, WatchObligationLinkInput>();
        foreach (var link in body)
        {
            Check.Confidence("confidence", link.Confidence);
            if (!links.TryAdd(link.ObligationId, link))
                throw Problems.Of("validation_error", $"The obligation {link.ObligationId} is named twice in one set of links.");
        }
        return links;
    }

    /// <summary>422 unknown_key for an unknown or retired obligation: a link never creates one (AC-PRO1).</summary>
    private async Task ActiveObligations(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.ToList();
        var found = await db.Obligations.Where(o => wanted.Contains(o.Id) && o.Status == "active").Select(o => o.Id).ToListAsync(ct);
        var unknown = wanted.Except(found).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key", $"Not an obligation of the library: {string.Join(", ", unknown)}. GET /obligations lists the obligations a change may be linked to.");
    }

    /// <summary>The active terms these ids name, in the order sent; unknown_key for any other, jurisdiction_term_mirrored for a mirrored dimension's term (FP-S12).</summary>
    private async Task<List<TermRow>> ResolveTerms(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        var found = await db.TaxonomyTerms.Where(t => wanted.Contains(t.Id) && t.Active && t.Dimension.Active)
            .Select(t => new TermRow(t.Id, t.Key, t.DimensionId, t.Dimension.Key, t.Dimension.Kind)).ToDictionaryAsync(t => t.Id, ct);
        var unknown = wanted.Where(id => !found.ContainsKey(id)).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key", $"Not a taxonomy term: {string.Join(", ", unknown)}. GET /taxonomy/terms lists the terms of every dimension.");
        var dimensions = found.Values.Select(t => t.DimensionId).Distinct().ToList();
        if (await db.TaxonomyTerms.AnyAsync(t => dimensions.Contains(t.DimensionId) && t.JurisdictionId != null, ct))
            throw Problems.Of("jurisdiction_term_mirrored", "Those terms mirror the markets the platform covers and follow them on every deploy: none is added or renamed through a proposal, and a record is never tagged with one. A record's market comes from its instrument or its authority.");
        return ids.Select(id => found[id]).ToList();
    }

    /// <summary>422 regime_required when none of these terms is a regime (D-39, AC-AGT1).</summary>
    private async Task RequireRegime(List<TermRow> terms, CancellationToken ct)
    {
        if (terms.Any(t => t.DimensionKey == "regime")) return;
        var valid = await db.TaxonomyTerms.Where(t => t.Dimension.Key == "regime" && t.Dimension.Active && t.Active).OrderBy(t => t.SortOrder).ThenBy(t => t.Key).Select(t => t.Key).ToListAsync(ct);
        throw Problems.Of("regime_required", $"A change needs at least one regime term. Valid regimes: {string.Join(", ", valid)}. GET /taxonomy/terms gives their ids.");
    }

    /// <summary>422 standard_term_only_on_standards when an opt-in term sits on a change whose authority names no international jurisdiction (D-36, D-38, WAT-07).</summary>
    private async Task RequireStandardsBody(List<TermRow> terms, Guid? authorityId, CancellationToken ct)
    {
        if (!terms.Any(t => t.DimensionKind == "opt_in")) return;
        if (authorityId is not null && await db.Authorities.AnyAsync(a => a.Id == authorityId && a.Jurisdiction.Kind == "international", ct)) return;
        throw Problems.Of("standard_term_only_on_standards", "A standard's term belongs only on a change a standards body issued, named in `authorityCode` with an international jurisdiction. A law or a supervisor's rule that cites a standard carries its regime, never the standard.");
    }

    private async Task<Guid?> AuthorityNamed(string? code, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(code)) return null;
        return await db.Authorities.Where(a => a.Key == code).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(ct)
               ?? throw Problems.Of("unknown_key", $"Not an authority of the library: {code}. GET /authorities lists the ones a change may name.");
    }
}
