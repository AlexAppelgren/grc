using System.Text.Json;
using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RowEntity = ComplianceWatch.Data.Entities.ProposalBatchRow;

namespace ComplianceWatch.Modules.Proposals;

/// <summary>Moves the search index with the library, inside the approval's transaction (SRC-02). The
/// search module implements it; with none registered, nothing is indexed here.</summary>
internal interface IProposalIndex
{
    Task Obligations(IReadOnlyCollection<Guid> obligationIds, CancellationToken ct);
    Task Provision(Guid provisionId, CancellationToken ct);
}

/// <summary>Who proposes: a person, or a machine principal (an agent). Exactly one of UserId and MachineId is set.</summary>
internal sealed record Proposer(Actor Actor, Guid? UserId, Guid? MachineId, Guid? AgentId)
{
    public string Origin => UserId is not null ? "user" : "agent";
}

/// <summary>Who decides: a person holding `proposals.review` (or `private_records.approve`), or an agent's
/// machine principal holding `proposals:review` and bound to an agent definition (PRO-S13, D-62).</summary>
internal sealed record Reviewer(Actor Actor, Guid? UserId, Guid? MachineId, Guid? AgentId)
{
    public bool IsAgent => UserId is null;
}

/// <summary>
/// Applying an approved proposal (PRO-02, VOC-07): the only writer of a library row outside the seeds
/// and the watch pipeline. Every write happens inside the database's `proposal` door, in the approval's
/// transaction, with its own audit row, so the library change, its audit row and the decision commit
/// together or not at all. Records get a version row rather than an overwrite. A payload is re-checked
/// against the library as it is now.
/// </summary>
internal sealed class ProposalApplier(AppDb db, ProposalChecks checks, Auditor auditor, TimeProvider clock, IEnumerable<IProposalIndex> index)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task Apply(Proposal proposal, Reviewer reviewer, Guid? stepUp, IReadOnlyList<RowEntity> rows, CancellationToken ct)
    {
        var stored = proposal.CorrectedPayload ?? proposal.Payload;
        if (proposal.Kind == Kinds.ObligationScope)
        {
            var scope = JsonSerializer.Deserialize<ObligationScopePayload>(stored, Web)
                        ?? throw Problems.Of("validation_error", "Fix these payload fields: payload.");
            await VocabularyLists.Door(db, "proposal", () => ObligationScope(scope, rows, proposal, reviewer, stepUp, ct), ct);
            return;
        }
        var payload = checks.Parse(proposal.Kind, stored);
        if (proposal.Private && !Kinds.All[proposal.Kind].Private)
            throw Problems.Of("validation_error", $"'{proposal.Kind}' is never a record of an organisation's own.");
        if (payload is ControlPayload control)
        {
            // A control writes no library row (OWN-05, D-99): it is the organisation's own internal
            // item, written outside the library's door, and decided by a person.
            if (reviewer.UserId is not { } userId)
                throw Problems.Of("person_review_required", "A control is approved by a person, never by an agent.");
            await ApplyControl(proposal, control, reviewer, userId, stepUp, ct);
            return;
        }
        await VocabularyLists.Door(db, "proposal", () => payload switch
        {
            VocabularyCreatePayload p => VocabularyCreate(p, proposal, reviewer, stepUp, ct),
            VocabularyRelabelPayload p => VocabularyRelabel(p, proposal, reviewer, stepUp, ct),
            VocabularyRetirePayload p => VocabularyActive(p, proposal, reviewer, stepUp, proposal.Kind == Kinds.VocabularyRestore, ct),
            VocabularyMergePayload p => VocabularyMerge(p, proposal, reviewer, stepUp, ct),
            TermCreatePayload p => TermCreate(p, proposal, reviewer, stepUp, ct),
            TermUpdatePayload p => TermUpdate(p, proposal, reviewer, stepUp, ct),
            ObligationVersionPayload p => ObligationVersion(p, proposal, reviewer, stepUp, ct),
            InstrumentPayload p => NewInstrument(p, proposal, reviewer, stepUp, ct),
            ObligationPayload p => NewObligation(p, proposal, reviewer, stepUp, ct),
            ProvisionPayload p => NewProvision(p, proposal, reviewer, stepUp, ct),
            ProvisionVersionPayload p => ProvisionVersion(p, proposal, reviewer, stepUp, ct),
            InstrumentSummaryPayload p => NewInstrumentSummary(p, proposal, reviewer, stepUp, ct),
            TranslationsPayload p => NewTranslations(p, proposal, reviewer, stepUp, ct),
            RecurringDutyPayload p => NewRecurringDuty(p, proposal, reviewer, stepUp, ct),
            _ => throw Problems.Of("unknown_key", $"'{proposal.Kind}' cannot be applied yet."),
        }, ct);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private Task Audit(string action, string subjectType, Guid? subjectId, string title, string summary, Reviewer reviewer, Guid? stepUp,
        object? before = null, object? after = null) =>
        auditor.Record(new AuditEntry(action, subjectType, subjectId, title, summary, before, after, Actor: reviewer.Actor, StepUpEventId: stepUp), CancellationToken.None);

    /// <summary>Who confirmed the change (INV-05, D-62): an independent agent, or a person.</summary>
    private static string VerifiedOrigin(Reviewer reviewer) => reviewer.AgentId is not null ? "agent" : "user";

    /// <summary>`(language, text, isOriginal, isMachine)` per translation row (INV-05): the original unlabelled,
    /// the others machine-made when the payload says so, and always under an agent's approval.</summary>
    private static IEnumerable<(string Language, string Text, bool IsOriginal, bool IsMachine)> Texts(
        Dictionary<string, string> texts, string original, bool isMachine, Reviewer reviewer) =>
        texts.Select(t => (t.Key, t.Value, t.Key == original, t.Key != original && (isMachine || reviewer.IsAgent)));

    private async Task Lock(string table, Guid id, CancellationToken ct) =>
        await db.Database.ExecuteSqlRawAsync(ListSql.Of($"SELECT 1 FROM {table} WHERE id = {{0}} FOR UPDATE"), [id], ct);

    private async Task Reindex(IReadOnlyCollection<Guid> obligationIds, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        foreach (var hook in index) await hook.Obligations(obligationIds, ct);
    }

    /// <summary>A stable key is unique across the library; a key taken meanwhile is the same 409 a visible one answers.</summary>
    private async Task KeyFree(string subject, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23505" } pg && (pg.ConstraintName ?? "").Contains("stable_key", StringComparison.Ordinal))
        {
            throw Problems.Of("duplicate_key", $"That key is already {subject} key.");
        }
    }

    // --- New instruments, obligations, summaries, translations and duties (INV-01, INV-03, INV-05, INV-09, REG-07) ---

    private async Task NewInstrument(InstrumentPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var refs = await checks.ValidatedInstrument(payload, ct);
        var instrument = new Instrument
        {
            Id = Guid.CreateVersion7(), Private = proposal.Private, StableKey = payload.Key, ShortName = payload.ShortName, OfficialRef = payload.OfficialRef,
            EliUri = payload.EliUri, SourceUrl = proposal.SourceUrl, LevelId = refs.Level.Id, Binding = payload.Binding ?? refs.Level.BindingDefault,
            JurisdictionId = refs.Jurisdiction.Id, AuthorityId = refs.Authority?.Id, RegimeId = refs.Regime.Id,
            InForceFrom = payload.InForceFrom, InForceFromPrecision = payload.InForceFromPrecision, InForceTo = payload.InForceTo,
            InForceToPrecision = payload.InForceToPrecision, ImplementsNote = payload.ImplementsNote, Status = "active",
            CreatedOrigin = proposal.Origin, CreatedByAgentRun = proposal.AgentRunId, VerifiedOrigin = VerifiedOrigin(reviewer),
            VerifiedByAgentId = reviewer.AgentId, CreatedAt = Now,
        };
        db.Instruments.Add(instrument);
        await KeyFree("an instrument's", ct);
        foreach (var (language, text, isOriginal, isMachine) in Texts(payload.Titles, payload.OriginalLanguage, payload.IsMachine, reviewer))
            db.InstrumentTitles.Add(new InstrumentTitle { Id = Guid.CreateVersion7(), InstrumentId = instrument.Id, LanguageId = language, Text = text, IsOriginal = isOriginal, IsMachine = isMachine });
        await Audit("instrument.created", "instrument", instrument.Id, instrument.StableKey,
            $"Added the instrument {instrument.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new { stableKey = instrument.StableKey, regime = payload.Regime, level = payload.Level, verifiedOrigin = instrument.VerifiedOrigin, proposal = proposal.Id.ToString() });
    }

    private async Task NewInstrumentSummary(InstrumentSummaryPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var instrument = await checks.ValidatedInstrumentSummary(payload, ct);
        await Lock("instrument", instrument.Id, ct);
        if (await db.InstrumentSummaries.AnyAsync(s => s.InstrumentId == instrument.Id, ct))
            throw Problems.Of("duplicate_key", $"'{payload.Instrument}' already has a summary.");
        foreach (var (language, text, isOriginal, isMachine) in Texts(payload.Summaries, payload.OriginalLanguage, payload.IsMachine, reviewer))
            db.InstrumentSummaries.Add(new InstrumentSummary { Id = Guid.CreateVersion7(), InstrumentId = instrument.Id, LanguageId = language, Text = text, IsOriginal = isOriginal, IsMachine = isMachine });
        await Audit("instrument.summary_added", "instrument", instrument.Id, instrument.StableKey,
            $"Added the summary of the instrument {instrument.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new { stableKey = instrument.StableKey, languages = payload.Summaries.Keys.Order(StringComparer.Ordinal).ToList(), proposal = proposal.Id.ToString() });
    }

    private async Task NewTranslations(TranslationsPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(ListSql.Of($"SELECT 1 FROM {(payload.Target == "instrument" ? "instrument" : "obligation")} WHERE stable_key = {{0}} FOR UPDATE"), [payload.Key], ct);
        var texts = await checks.ValidatedTranslations(payload, ct);
        if (texts.Target == "instrument")
        {
            foreach (var (language, text) in payload.Titles)
                db.InstrumentTitles.Add(new InstrumentTitle { Id = Guid.CreateVersion7(), InstrumentId = texts.Id, LanguageId = language, Text = text, IsMachine = true });
            foreach (var (language, text) in payload.Summaries)
                db.InstrumentSummaries.Add(new InstrumentSummary { Id = Guid.CreateVersion7(), InstrumentId = texts.Id, LanguageId = language, Text = text, IsMachine = true });
        }
        else
        {
            foreach (var (language, text) in payload.Titles)
                db.ObligationTitles.Add(new ObligationTitle { Id = Guid.CreateVersion7(), ObligationId = texts.Id, LanguageId = language, Text = text, IsMachine = true });
            if (payload.Summaries.Count > 0 && payload.Version is { } number)
            {
                var version = await db.ObligationVersions.FirstAsync(v => v.ObligationId == texts.Id && v.VersionNumber == number, ct);
                foreach (var (language, text) in payload.Summaries)
                    db.ObligationSummaries.Add(new ObligationSummary { Id = Guid.CreateVersion7(), VersionId = version.Id, LanguageId = language, Text = text, IsMachine = true });
            }
            await Reindex([texts.Id], ct);
        }
        await Audit($"{texts.Target}.translations_added", texts.Target, texts.Id, texts.Key,
            $"Added machine translations of the {texts.Target} {texts.Key} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new
            {
                stableKey = texts.Key, titles = payload.Titles.Keys.Order(StringComparer.Ordinal).ToList(),
                summaries = payload.Summaries.Keys.Order(StringComparer.Ordinal).ToList(), version = payload.Version, proposal = proposal.Id.ToString(),
            });
    }

    private async Task NewObligation(ObligationPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var (instrument, terms) = await checks.ValidatedObligation(payload, proposal.Private, ct);
        await Lock("instrument", instrument.Id, ct);
        var sources = Sources(proposal);
        await checks.CheckStandards(proposal.Kind, instrument, [.. terms.Select(t => t.Id)], sources, payload.RefLabel, proposal.SourceLabel, ct);
        var origin = VerifiedOrigin(reviewer);
        var obligation = new Obligation
        {
            Id = Guid.CreateVersion7(), Private = proposal.Private, StableKey = payload.Key, InstrumentId = instrument.Id, RefLabel = payload.RefLabel,
            DutyTypeId = (await checks.LiveDutyType(payload.DutyType, ct)).Id, ProductScope = "", TriggerFrequency = "", Retention = "", SanctionExposure = "",
            Status = "active", CreatedOrigin = proposal.Origin, CreatedByAgentRun = proposal.AgentRunId, CreatedModel = proposal.Model,
            SourceUrl = proposal.SourceUrl, SourceLabel = proposal.SourceLabel.Length > 0 ? proposal.SourceLabel : $"{instrument.OfficialRef}, {payload.RefLabel}",
            VerifiedOrigin = origin, VerifiedByAgentId = reviewer.AgentId, CreatedAt = Now,
        };
        db.Obligations.Add(obligation);
        await KeyFree("an obligation's", ct);
        foreach (var (language, text, isOriginal, isMachine) in Texts(payload.Titles, payload.OriginalLanguage, payload.IsMachine, reviewer))
            db.ObligationTitles.Add(new ObligationTitle { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, LanguageId = language, Text = text, IsOriginal = isOriginal, IsMachine = isMachine });
        foreach (var term in terms) db.ObligationTerms.Add(new ObligationTerm { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, TermId = term.Id });
        var version = new ObligationVersion
        {
            Id = Guid.CreateVersion7(), ObligationId = obligation.Id, VersionNumber = 1, EffectiveFrom = payload.EffectiveFrom,
            EffectiveFromPrecision = payload.EffectiveFromPrecision, CausedByChange = proposal.ChangeId, AppliedByProposalId = proposal.Id,
            ApprovedById = reviewer.UserId, ApprovedAt = Now, VerifiedOrigin = origin, VerifiedByAgentId = reviewer.AgentId, CreatedAt = Now,
        };
        db.ObligationVersions.Add(version);
        foreach (var (language, text, isOriginal, isMachine) in Texts(payload.Summaries, payload.OriginalLanguage, payload.IsMachine, reviewer))
            db.ObligationSummaries.Add(new ObligationSummary { Id = Guid.CreateVersion7(), VersionId = version.Id, LanguageId = language, Text = text, IsOriginal = isOriginal, IsMachine = isMachine });
        if (!proposal.Private) await Reindex([obligation.Id], ct);
        await Audit("obligation.created", "obligation", obligation.Id, obligation.StableKey,
            $"Added the obligation {obligation.StableKey} under {instrument.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new
            {
                stableKey = obligation.StableKey, instrument = instrument.StableKey, versionNumber = 1, versionId = version.Id.ToString(),
                effectiveFrom = payload.EffectiveFrom, effectiveFromPrecision = payload.EffectiveFromPrecision,
                languages = payload.Summaries.Keys.Order(StringComparer.Ordinal).ToList(), terms = payload.Terms ?? [], verifiedOrigin = origin,
                proposal = proposal.Id.ToString(),
            });
    }

    private async Task NewRecurringDuty(RecurringDutyPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var obligation = await checks.ActiveObligation(proposal.TargetId!.Value, ct);
        var authority = await checks.ValidatedRecurringDuty(payload, ct);
        var origin = VerifiedOrigin(reviewer);
        var duty = new RecurringDuty
        {
            Id = Guid.CreateVersion7(), ObligationId = obligation.Id, Title = payload.Title, RecurrenceRule = payload.RecurrenceRule,
            DueRuleNote = payload.DueRuleNote, RecipientAuthorityId = authority?.Id, LeadDays = payload.LeadDays, Status = "active",
            AppliedByProposalId = proposal.Id, CreatedOrigin = proposal.Origin, CreatedByAgentId = proposal.ProposedByAgentId,
            VerifiedOrigin = origin, VerifiedByAgentId = reviewer.AgentId, ApprovedById = reviewer.UserId, ApprovedAt = Now, CreatedAt = Now,
        };
        db.RecurringDuties.Add(duty);
        await Reindex([obligation.Id], ct);
        await Audit("recurring_duty.created", "recurring_duty", duty.Id, duty.Title,
            $"Added a recurring duty to {obligation.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new
            {
                obligation = obligation.StableKey, recurrenceRule = duty.RecurrenceRule, recipientAuthority = payload.RecipientAuthority,
                leadDays = duty.LeadDays, verifiedOrigin = origin, proposal = proposal.Id.ToString(),
            });
    }

    private static Dictionary<string, string> Sources(Proposal proposal) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(proposal.FieldSources) ?? [];

    // --- Obligation versions (INV-04, INV-05, PRO-02, D-144) ---

    /// <summary>Add the version the proposal asks for, and nothing else: a new numbered row, every earlier
    /// version as written. The scope, title, citation and cited provisions it carries replace the
    /// obligation's own, and the audit row holds them before and after.</summary>
    private async Task ObligationVersion(ObligationVersionPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var obligationId = proposal.TargetId!.Value;
        await Lock("obligation", obligationId, ct);
        var obligation = await db.Obligations.AsTracking().Include(o => o.Instrument).ThenInclude(i => i.Level)
            .FirstOrDefaultAsync(o => o.Id == obligationId && !o.Private, ct);
        await checks.ActiveObligation(obligationId, ct);
        var terms = payload.Terms is { Count: > 0 } refs ? await checks.TermsOf(refs, ct) : [];
        await checks.RefuseMirrored(terms.Select(t => t.DimensionId), ct);
        List<Guid>? scope = payload.Terms is null ? null : [.. terms.Select(t => t.Id)];
        await checks.CheckStandards(proposal.Kind, obligation!.Instrument, scope, Sources(proposal), payload.RefLabel, proposal.SourceLabel, ct);
        var provisions = await checks.ValidatedCitedProvisions(payload, obligation.Id, ct);
        var highest = await db.ObligationVersions.Where(v => v.ObligationId == obligation.Id).MaxAsync(v => (int?)v.VersionNumber, ct);
        var origin = VerifiedOrigin(reviewer);
        var version = new ObligationVersion
        {
            Id = Guid.CreateVersion7(), ObligationId = obligation.Id, VersionNumber = (highest ?? 0) + 1, EffectiveFrom = payload.EffectiveFrom,
            EffectiveFromPrecision = payload.EffectiveFromPrecision, CausedByChange = proposal.ChangeId, AppliedByProposalId = proposal.Id,
            ApprovedById = reviewer.UserId, ApprovedAt = Now, VerifiedOrigin = origin, VerifiedByAgentId = reviewer.AgentId, CreatedAt = Now,
        };
        db.ObligationVersions.Add(version);
        foreach (var (language, text, isOriginal, isMachine) in Texts(payload.Summaries, payload.OriginalLanguage, payload.IsMachine, reviewer))
            db.ObligationSummaries.Add(new ObligationSummary { Id = Guid.CreateVersion7(), VersionId = version.Id, LanguageId = language, Text = text, IsOriginal = isOriginal, IsMachine = isMachine });
        List<string>? scopeBefore = null, scopeAfter = null, citedBefore = null;
        Dictionary<string, string>? titlesBefore = null;
        string? refLabelBefore = null;
        if (payload.Terms is not null)
        {
            scopeBefore = await checks.ScopeRefs(obligation.Id, ct);
            await db.ObligationTerms.Where(l => l.ObligationId == obligation.Id).ExecuteDeleteAsync(ct);
            foreach (var term in terms) db.ObligationTerms.Add(new ObligationTerm { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, TermId = term.Id });
            await db.SaveChangesAsync(ct);
            scopeAfter = await checks.ScopeRefs(obligation.Id, ct);
        }
        if (payload.Titles is not null)
        {
            titlesBefore = await db.ObligationTitles.Where(t => t.ObligationId == obligation.Id).ToDictionaryAsync(t => t.LanguageId, t => t.Text, ct);
            await db.ObligationTitles.Where(t => t.ObligationId == obligation.Id).ExecuteDeleteAsync(ct);
            foreach (var (language, text) in payload.Titles)
            {
                var original = language == payload.OriginalLanguage;
                db.ObligationTitles.Add(new ObligationTitle { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, LanguageId = language, Text = text, IsOriginal = original, IsMachine = !original });
            }
        }
        if (payload.RefLabel is not null)
        {
            refLabelBefore = obligation.RefLabel;
            obligation.RefLabel = payload.RefLabel;
        }
        if (payload.Provisions is not null)
        {
            citedBefore = await db.ObligationProvisions.Where(l => l.ObligationId == obligation.Id).Select(l => l.Provision.StableKey).ToListAsync(ct);
            await db.ObligationProvisions.Where(l => l.ObligationId == obligation.Id).ExecuteDeleteAsync(ct);
            foreach (var provision in provisions)
                db.ObligationProvisions.Add(new ObligationProvision { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, ProvisionId = provision.Id });
        }
        await Reindex([obligation.Id], ct);
        await Audit("obligation.version_applied", "obligation", obligation.Id, obligation.StableKey,
            $"Filed version {version.VersionNumber} of {obligation.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            before: new { versionNumber = highest, terms = scopeBefore, titles = titlesBefore, refLabel = refLabelBefore, provisions = citedBefore },
            after: new
            {
                versionNumber = version.VersionNumber, versionId = version.Id.ToString(), effectiveFrom = payload.EffectiveFrom,
                effectiveFromPrecision = payload.EffectiveFromPrecision, languages = payload.Summaries.Keys.Order(StringComparer.Ordinal).ToList(),
                terms = scopeAfter, titles = payload.Titles, refLabel = payload.RefLabel, provisions = payload.Provisions, proposal = proposal.Id.ToString(),
            });
    }

    /// <summary>Re-tag each obligation of the approved batch rows (PRO-04, AGT-05): its scope becomes the row's
    /// `after`, checked again under the obligations' locks; a record retired or re-scoped since is 409 `stale_write`.</summary>
    private async Task ObligationScope(ObligationScopePayload payload, IReadOnlyList<RowEntity> rows, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var ids = rows.Select(r => r.SubjectId).ToList();
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM obligation WHERE id = ANY({0}) ORDER BY id FOR UPDATE", [ids.ToArray()], ct);
        var inForce = await db.Obligations.Include(o => o.Instrument).ThenInclude(i => i.Level)
            .Where(o => ids.Contains(o.Id) && !o.Private && o.Status == "active").ToDictionaryAsync(o => o.Id, ct);
        var live = await checks.ObligationScopeTerms(ids, ct);
        var afterOf = rows.ToDictionary(r => r.Id, r => BatchTerms(r.After));
        var wanted = rows.SelectMany(r => afterOf[r.Id].Where(reference => !live.GetValueOrDefault(r.SubjectId, []).ContainsKey(reference)))
            .Distinct().Order(StringComparer.Ordinal).ToList();
        var added = (wanted.Count > 0 ? await checks.TermsOf(wanted, ct) : []).ToDictionary(t => $"{t.Dimension.Key}:{t.Key}");
        await checks.RefuseMirrored(added.Values.Select(t => t.DimensionId), ct);
        var sources = payload.Changes.ToDictionary(c => c.ObligationId, c => c.Source);
        var scopes = new Dictionary<Guid, List<Guid>>();
        foreach (var row in rows)
        {
            var obligation = inForce.GetValueOrDefault(row.SubjectId)
                             ?? throw Problems.Of("stale_write", "A record in this batch was retired after it was filed: reject its row.");
            var before = live.GetValueOrDefault(obligation.Id, []);
            if (!before.Keys.Order(StringComparer.Ordinal).SequenceEqual(BatchTerms(row.Before)))
                throw Problems.Of("stale_write", $"The scope of {obligation.StableKey} changed after the batch was filed: reject its row and file it again.");
            scopes[obligation.Id] = [.. afterOf[row.Id].Select(r => before.TryGetValue(r, out var id) ? id : added[r].Id)];
        }
        var optIn = await checks.OptInTerms([.. scopes.Values.SelectMany(s => s).Distinct()], ct);
        foreach (var row in rows)
        {
            var obligation = inForce[row.SubjectId];
            await checks.CheckStandards(proposal.Kind, obligation.Instrument, scopes[obligation.Id],
                new Dictionary<string, string> { ["terms"] = sources[obligation.Id] }, null, proposal.SourceLabel, ct, optIn);
            var before = live.GetValueOrDefault(obligation.Id, []);
            var after = afterOf[row.Id];
            var gone = before.Where(b => !after.Contains(b.Key)).Select(b => b.Value).ToList();
            if (gone.Count > 0) await db.ObligationTerms.Where(l => l.ObligationId == obligation.Id && gone.Contains(l.TermId)).ExecuteDeleteAsync(ct);
            foreach (var reference in after.Where(r => !before.ContainsKey(r)))
                db.ObligationTerms.Add(new ObligationTerm { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, TermId = added[reference].Id });
            await Audit("obligation.scope_changed", "obligation", obligation.Id, obligation.StableKey,
                $"Re-tagged {obligation.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
                before: new { terms = before.Keys.Order(StringComparer.Ordinal).ToList() },
                after: new { terms = after, proposal = proposal.Id.ToString(), batchRow = row.Id.ToString(), decision = "approved" });
        }
        await Reindex(ids, ct);
    }

    public static List<string> BatchTerms(string json) =>
        JsonNode.Parse(json)?["terms"]?.AsArray().Select(t => t!.GetValue<string>()).ToList() ?? [];

    // --- Provisions (INV-02, INV-08, D-142) ---

    private void ProvisionTexts(Guid versionId, ILawText payload)
    {
        var official = payload.OfficialLanguages ?? [];
        foreach (var (language, text) in payload.Texts)
        {
            var (isOriginal, isMachine) = TextRules.LawTextMarks(language, payload.OriginalLanguage, !official.Contains(language));
            db.ProvisionTexts.Add(new ProvisionText { Id = Guid.CreateVersion7(), VersionId = versionId, LanguageId = language, Text = text, IsOriginal = isOriginal, IsMachine = isMachine });
        }
    }

    /// <summary>Tie each obligation to the provision it cites, a pair already held left alone; the keys newly tied.</summary>
    private async Task<List<string>> Cite(Guid provisionId, List<Obligation> obligations, CancellationToken ct)
    {
        if (obligations.Count == 0) return [];
        var ids = obligations.Select(o => o.Id).ToList();
        var held = await db.ObligationProvisions.Where(l => l.ProvisionId == provisionId && ids.Contains(l.ObligationId)).Select(l => l.ObligationId).ToListAsync(ct);
        var tied = obligations.Where(o => !held.Contains(o.Id)).ToList();
        foreach (var obligation in tied)
            db.ObligationProvisions.Add(new ObligationProvision { Id = Guid.CreateVersion7(), ObligationId = obligation.Id, ProvisionId = provisionId });
        return [.. tied.Select(o => o.StableKey)];
    }

    private async Task IndexProvision(Guid provisionId, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        foreach (var hook in index) await hook.Provision(provisionId, ct);
    }

    private async Task NewProvision(ProvisionPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var (instrument, parent, kind, obligations) = await checks.ValidatedProvision(payload, ct);
        await Lock("instrument", instrument.Id, ct);
        instrument = await db.Instruments.Include(i => i.Level).FirstAsync(i => i.Id == instrument.Id, ct);
        await checks.CheckStandards(proposal.Kind, instrument, null, Sources(proposal), null, proposal.SourceLabel, ct);
        var provision = new Provision
        {
            Id = Guid.CreateVersion7(), StableKey = payload.Key, InstrumentId = instrument.Id, ParentId = parent?.Id, KindId = kind.Id,
            RefLabel = payload.RefLabel, Heading = payload.Heading, Path = $"{(parent is null ? instrument.ShortName : parent.Path)} > {payload.RefLabel}",
            SortOrder = payload.SortOrder, Status = "active",
        };
        db.Provisions.Add(provision);
        var version = new ProvisionVersion
        {
            Id = Guid.CreateVersion7(), ProvisionId = provision.Id, VersionNumber = 1, EffectiveFrom = payload.EffectiveFrom,
            EffectiveFromPrecision = payload.EffectiveFromPrecision, EffectiveToPrecision = "day", TransitionalNote = "",
            AppliedByProposalId = proposal.Id, CreatedAt = Now,
        };
        db.ProvisionVersions.Add(version);
        ProvisionTexts(version.Id, payload);
        var cited = await Cite(provision.Id, obligations, ct);
        await IndexProvision(provision.Id, ct);
        await Audit("provision.created", "provision", provision.Id, provision.StableKey,
            $"Added the provision {provision.StableKey} under {instrument.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new
            {
                stableKey = provision.StableKey, instrument = instrument.StableKey, versionNumber = 1, versionId = version.Id.ToString(),
                languages = payload.Texts.Keys.Order(StringComparer.Ordinal).ToList(), obligations = cited, proposal = proposal.Id.ToString(),
            });
    }

    private async Task ProvisionVersion(ProvisionVersionPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        await Lock("provision", proposal.TargetId!.Value, ct);
        var (provision, obligations) = await checks.ValidatedProvisionVersion(payload, proposal.TargetId.Value, ct);
        await checks.CheckStandards(proposal.Kind, provision.Instrument, null, Sources(proposal), null, proposal.SourceLabel, ct);
        var highest = await db.ProvisionVersions.Where(v => v.ProvisionId == provision.Id).MaxAsync(v => (int?)v.VersionNumber, ct);
        var version = new ProvisionVersion
        {
            Id = Guid.CreateVersion7(), ProvisionId = provision.Id, VersionNumber = (highest ?? 0) + 1, EffectiveFrom = payload.EffectiveFrom,
            EffectiveFromPrecision = payload.EffectiveFromPrecision, EffectiveToPrecision = "day", TransitionalNote = "",
            AppliedByProposalId = proposal.Id, CreatedAt = Now,
        };
        db.ProvisionVersions.Add(version);
        ProvisionTexts(version.Id, payload);
        var cited = await Cite(provision.Id, obligations, ct);
        await IndexProvision(provision.Id, ct);
        await Audit("provision.version_applied", "provision", provision.Id, provision.StableKey,
            $"Filed version {version.VersionNumber} of {provision.StableKey} (proposal {proposal.Id}).", reviewer, stepUp,
            before: new { versionNumber = highest },
            after: new
            {
                versionNumber = version.VersionNumber, versionId = version.Id.ToString(), effectiveFrom = payload.EffectiveFrom,
                effectiveFromPrecision = payload.EffectiveFromPrecision, languages = payload.Texts.Keys.Order(StringComparer.Ordinal).ToList(),
                obligations = cited, proposal = proposal.Id.ToString(),
            });
    }

    // --- Vocabulary rows (VOC-02, VOC-07, D-94) ---

    private async Task<VocabularyList> Entry(string name, string kind, IEnumerable<string> keys, CancellationToken ct)
    {
        var list = VocabularyLists.Find(name) ?? throw Problems.Of("unknown_key", $"'{name}' is a tenant list; its admin writes it.");
        await checks.RefuseVocabularyChange(list, kind, keys, ct);
        return list;
    }

    /// <summary>A value of a list row's statement as a parameter of its own: EF Core gives a bare null or
    /// DBNull no type, and refuses it, where Npgsql lets the column type it.</summary>
    private static object NullableParameter(object? value) => new NpgsqlParameter { Value = value ?? DBNull.Value };

    private async Task<VocabRow> LockedRow(VocabularyList list, string key, CancellationToken ct) =>
        await VocabularyLists.Row(db, list, key, ct) ?? throw Problems.Of("not_found", $"'{key}' is not a row of '{list.Name}'.");

    /// <summary>Whether a write of wording re-stamps the row (INV-05, D-62): a person's approval stamps `user`
    /// only once nothing the agents confirmed is left, so their wording never reads as a person's check.</summary>
    private static bool Restamps(Reviewer reviewer, string verifiedOrigin, bool anyMachineLabel, string usageNote, bool usageNoteWritten) =>
        reviewer.AgentId is not null || verifiedOrigin != "agent" || !(anyMachineLabel || (usageNote.Length > 0 && !usageNoteWritten));

    private async Task VocabularyCreate(VocabularyCreatePayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var list = await Entry(payload.List, proposal.Kind, [payload.Key], ct);
        if (await VocabularyLists.KeyTaken(db, list, payload.Key, ct))
            throw Problems.Of("duplicate_key", $"'{payload.Key}' already exists on '{payload.List}'.");
        var highest = await VocabularyLists.HighestSortOrder(db, list, ct);
        var extra = await VocabularyLists.ExtraColumns(db, list, payload.Extra, ct);
        var columns = new List<string> { "id", "key", "kind", "usage_note", "sort_order", "active", "is_system", "is_default", "created", "version", "verified_origin", "applied_by_proposal_id", "verified_by_agent_id" };
        var id = Guid.CreateVersion7();
        var values = new List<object?>
        {
            id, payload.Key, list.Kinds.Length > 0 ? payload.Kind : null, payload.UsageNote, payload.SortOrder ?? (highest is null ? 0 : highest + 1),
            true, false, false, Now, 1, VerifiedOrigin(reviewer), proposal.Id, reviewer.AgentId,
        };
        foreach (var column in list.Extra)
        {
            columns.Add(column.Column);
            values.Add(extra.TryGetValue(column, out var value) ? value.Stored : column.Type switch { "bool" => true, "int" => 0, _ => null });
        }
        var placeholders = string.Join(", ", values.Select((_, i) => $"{{{i}}}"));
        await db.Database.ExecuteSqlRawAsync(ListSql.Of($"INSERT INTO {list.Name} ({string.Join(", ", columns)}) VALUES ({placeholders})"),
            values.Select(NullableParameter), ct);
        await VocabularyLists.WriteLabels(db, list, id, payload.Labels, reviewer.AgentId is not null, ct);
        await Audit("vocabulary.created", "vocabulary", id, $"{payload.List}:{payload.Key}",
            $"Added {payload.Key} to {payload.List} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new { list = payload.List, key = payload.Key, labels = payload.Labels, proposal = proposal.Id.ToString() });
    }

    private async Task VocabularyRelabel(VocabularyRelabelPayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var list = await Entry(payload.List, proposal.Kind, [payload.Key], ct);
        var row = await LockedRow(list, payload.Key, ct);
        var before = (await VocabularyLists.Labels(db, list, row.Id, ct)).ToDictionary(l => l.Language, l => l.Text);
        if (payload.Labels.Count > 0) await VocabularyLists.WriteLabels(db, list, row.Id, payload.Labels, reviewer.AgentId is not null, ct);
        var columns = await VocabularyLists.ExtraColumns(db, list, payload.Extra, ct);
        var was = new Dictionary<string, JsonNode?>();
        foreach (var column in columns.Keys) was[column.Camel] = await VocabularyLists.CurrentExtra(db, list, column, row.Id, ct);
        var usageNote = payload.UsageNote ?? row.UsageNote;
        var sets = new List<string> { "usage_note = {0}", "sort_order = {1}" };
        var values = new List<object?> { usageNote, payload.SortOrder ?? row.SortOrder };
        foreach (var (column, value) in columns)
        {
            sets.Add($"{column.Column} = {{{values.Count}}}");
            values.Add(value.Stored);
        }
        if (payload.Labels.Count > 0 || payload.UsageNote is not null || columns.Count > 0)
        {
            var machine = (await VocabularyLists.Labels(db, list, row.Id, ct)).Any(l => l.IsMachine);
            if (Restamps(reviewer, row.VerifiedOrigin, machine, usageNote, payload.UsageNote is not null))
            {
                sets.Add($"verified_origin = {{{values.Count}}}");
                values.Add(VerifiedOrigin(reviewer));
                sets.Add($"verified_by_agent_id = {{{values.Count}}}");
                values.Add(reviewer.AgentId);
                sets.Add($"applied_by_proposal_id = {{{values.Count}}}");
                values.Add(proposal.Id);
            }
        }
        values.Add(row.Id);
        await db.Database.ExecuteSqlRawAsync(ListSql.Of($"UPDATE {list.Name} SET version = version + 1, {string.Join(", ", sets)} WHERE id = {{{values.Count - 1}}}"),
            values.Select(NullableParameter), ct);
        if (list.Name == "jurisdiction") await MirroredTermFollows(row.Id, row.Key, row.Active, payload.Labels, payload.SortOrder, proposal, reviewer, stepUp, ct);
        var labelsAfter = new Dictionary<string, string>(before);
        foreach (var (language, text) in payload.Labels) labelsAfter[language] = text;
        await Audit("vocabulary.updated", "vocabulary", row.Id, $"{payload.List}:{payload.Key}",
            $"Changed {payload.Key} on {payload.List} (proposal {proposal.Id}).", reviewer, stepUp,
            before: columns.Count > 0 ? new { labels = before, extra = was } : new { labels = before },
            after: columns.Count > 0
                ? new { labels = labelsAfter, extra = columns.ToDictionary(c => c.Key.Camel, c => c.Value.Shown), proposal = proposal.Id.ToString() }
                : (object)new { labels = labelsAfter, proposal = proposal.Id.ToString() });
    }

    private async Task VocabularyActive(VocabularyRetirePayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, bool active, CancellationToken ct)
    {
        var list = await Entry(payload.List, proposal.Kind, [payload.Key], ct);
        var row = await LockedRow(list, payload.Key, ct);
        // On a list of fixed keys every row is the seed's, so being seeded cannot keep a row: retiring is how a market leaves (D-94).
        if (!active && row.IsSystem && !list.FixedKeys)
            throw Problems.Of("system_row", $"{payload.Key} is a system value: it can be relabelled but not retired.");
        if (row.Active == active)
            throw Problems.Of("invalid_transition", $"{payload.Key} is already {(active ? "active" : "retired")}.");
        await db.Database.ExecuteSqlRawAsync(ListSql.Of($"UPDATE {list.Name} SET active = {{0}}, version = version + 1 WHERE id = {{1}}"), [active, row.Id], ct);
        if (list.Name == "jurisdiction") await MirroredTermFollows(row.Id, row.Key, active, [], null, proposal, null, stepUp, ct, reviewer.Actor);
        await Audit(active ? "vocabulary.restored" : "vocabulary.retired", "vocabulary", row.Id, $"{payload.List}:{payload.Key}",
            $"{(active ? "Restored" : "Retired")} {payload.Key} on {payload.List} (proposal {proposal.Id}).", reviewer, stepUp,
            before: new { active = !active }, after: new { active, proposal = proposal.Id.ToString() });
    }

    private async Task VocabularyMerge(VocabularyMergePayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var list = await Entry(payload.List, proposal.Kind, [payload.Key, payload.Into], ct);
        var (source, target) = await VocabularyLists.MergePair(db, list, payload.Key, payload.Into, true, ct);
        if (source.IsSystem) throw Problems.Of("system_row", $"{payload.Key} is a system value: it can be relabelled but not merged away.");
        Dictionary<string, Moved> moved;
        try
        {
            moved = await VocabularyLists.Repoint(db, list, source.Id, target.Id, ct);
        }
        catch (PostgresException e) when (e.SqlState.StartsWith("23", StringComparison.Ordinal))
        {
            throw Problems.Of("invalid_transition", $"{payload.Key} cannot be merged into {payload.Into}: a record that carries it cannot take {payload.Into}.");
        }
        await db.Database.ExecuteSqlRawAsync(ListSql.Of($"UPDATE {list.Name} SET active = false, version = version + 1 WHERE id = {{0}}"), [source.Id], ct);
        await Audit("vocabulary.merged", "vocabulary", source.Id, $"{payload.List}:{payload.Key}",
            $"Merged {payload.Key} into {payload.Into} on {payload.List} (proposal {proposal.Id}).", reviewer, stepUp,
            before: new Dictionary<string, object> { ["from"] = payload.Key, ["active"] = true },
            after: new
            {
                into = payload.Into, repointed = moved.Values.Sum(m => m.MovedIds.Count),
                moved = moved.ToDictionary(m => m.Key, m => m.Value.MovedIds.Count),
                rows = moved.ToDictionary(m => m.Key, m => new { moved = m.Value.MovedIds, dropped = m.Value.Dropped }),
                active = false, proposal = proposal.Id.ToString(),
            });
    }

    /// <summary>The term that mirrors a jurisdiction takes what the approval just wrote on the row, in the same
    /// transaction (FP-04, D-28, D-94): labels, sort order and `active`. No proposal changes a mirrored term itself.</summary>
    private async Task MirroredTermFollows(Guid jurisdictionId, string jurisdictionKey, bool active, Dictionary<string, string> labels, int? sortOrder,
        Proposal proposal, Reviewer? reviewer, Guid? stepUp, CancellationToken ct, Actor? actor = null)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM taxonomy_term WHERE jurisdiction_id = {0} ORDER BY id FOR UPDATE", [jurisdictionId], ct);
        var terms = await db.TaxonomyTerms.AsTracking().Include(t => t.Dimension).Where(t => t.JurisdictionId == jurisdictionId).OrderBy(t => t.Id).ToListAsync(ct);
        foreach (var term in terms)
        {
            if (labels.Count == 0 && sortOrder is null && term.Active == active) continue;
            var before = await db.TaxonomyTermLabels.Where(l => l.TermId == term.Id).ToDictionaryAsync(l => l.Language, l => l.Text, ct);
            var wasActive = term.Active;
            if (labels.Count > 0 && reviewer is not null)
            {
                await WriteTermLabels(term.Id, labels, reviewer.AgentId is not null, ct);
                await RestampTerm(term, proposal, reviewer, false, ct);
            }
            if (sortOrder is { } order) term.SortOrder = order;
            term.Active = active;
            term.Version += 1;
            await db.SaveChangesAsync(ct);
            var after = new Dictionary<string, string>(before);
            foreach (var (language, text) in labels) after[language] = text;
            await auditor.Record(new AuditEntry("taxonomy.term_updated", "taxonomy_term", term.Id, $"{term.Dimension.Key}:{term.Key}",
                $"The term {term.Key} in {term.Dimension.Key} followed the jurisdiction {jurisdictionKey} (proposal {proposal.Id}).",
                new { labels = before, active = wasActive }, new { labels = after, active = term.Active, proposal = proposal.Id.ToString() },
                Actor: reviewer?.Actor ?? actor, StepUpEventId: stepUp), ct);
        }
    }

    // --- Taxonomy terms ---

    private async Task WriteTermLabels(Guid termId, Dictionary<string, string> labels, bool isMachine, CancellationToken ct)
    {
        var existing = await db.TaxonomyTermLabels.AsTracking().Where(l => l.TermId == termId).ToDictionaryAsync(l => l.Language, ct);
        string? original = null;
        if (!existing.Values.Any(l => l.IsOriginal)) original = labels.ContainsKey("en") ? "en" : labels.Keys.FirstOrDefault();
        foreach (var (language, text) in labels)
        {
            if (existing.TryGetValue(language, out var label))
            {
                label.Text = text;
                label.IsMachine = isMachine;
            }
            else
            {
                db.TaxonomyTermLabels.Add(new TaxonomyTermLabel { Id = Guid.CreateVersion7(), TermId = termId, Language = language, Text = text, IsOriginal = language == original, IsMachine = isMachine });
            }
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task RestampTerm(TaxonomyTerm term, Proposal proposal, Reviewer reviewer, bool usageNoteWritten, CancellationToken ct)
    {
        var machine = await db.TaxonomyTermLabels.AnyAsync(l => l.TermId == term.Id && l.IsMachine, ct);
        if (!Restamps(reviewer, term.VerifiedOrigin, machine, term.UsageNote, usageNoteWritten)) return;
        term.VerifiedOrigin = VerifiedOrigin(reviewer);
        term.VerifiedByAgentId = reviewer.AgentId;
        term.AppliedByProposalId = proposal.Id;
    }

    private async Task<TermDimension> Dimension(string key, CancellationToken ct) =>
        await db.TermDimensions.Where(d => d.Key == key && d.Active).OrderBy(d => d.SortOrder).ThenBy(d => d.Key).FirstOrDefaultAsync(ct)
        ?? throw Problems.Of("unknown_key", $"'{key}' is not a taxonomy dimension.");

    private async Task TermCreate(TermCreatePayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var dimension = await Dimension(payload.Dimension, ct);
        await checks.RefuseMirrored([dimension.Id], ct);
        if ((await db.Database.SqlQuery<int>(
                $"SELECT count(*)::int AS \"Value\" FROM taxonomy_term WHERE dimension_id = {dimension.Id} AND lower(key) = lower({payload.Key})").ToListAsync(ct))[0] > 0)
            throw Problems.Of("duplicate_key", $"'{payload.Key}' already exists in '{payload.Dimension}'.");
        TaxonomyTerm? parent = null;
        if (!string.IsNullOrEmpty(payload.Parent))
        {
            parent = await db.TaxonomyTerms.Where(t => t.DimensionId == dimension.Id && t.Key == payload.Parent).OrderBy(t => t.SortOrder).ThenBy(t => t.Key).FirstOrDefaultAsync(ct)
                     ?? throw Problems.Of("unknown_key", $"'{payload.Parent}' is not a term of '{payload.Dimension}'.");
        }
        var highest = await db.TaxonomyTerms.Where(t => t.DimensionId == dimension.Id).MaxAsync(t => (int?)t.SortOrder, ct);
        var term = new TaxonomyTerm
        {
            Id = Guid.CreateVersion7(), DimensionId = dimension.Id, Key = payload.Key, ParentId = parent?.Id, UsageNote = payload.UsageNote,
            SortOrder = highest is null ? 0 : highest.Value + 1, Active = true, IsSystem = false, Version = 1, Created = Now,
            VerifiedOrigin = VerifiedOrigin(reviewer), VerifiedByAgentId = reviewer.AgentId, AppliedByProposalId = proposal.Id,
        };
        db.TaxonomyTerms.Add(term);
        await db.SaveChangesAsync(ct);
        await WriteTermLabels(term.Id, payload.Labels, reviewer.AgentId is not null, ct);
        await Audit("taxonomy.term_created", "taxonomy_term", term.Id, $"{payload.Dimension}:{payload.Key}",
            $"Added the term {payload.Key} to {payload.Dimension} (proposal {proposal.Id}).", reviewer, stepUp,
            after: new { dimension = payload.Dimension, key = payload.Key, labels = payload.Labels, proposal = proposal.Id.ToString() });
    }

    private async Task TermUpdate(TermUpdatePayload payload, Proposal proposal, Reviewer reviewer, Guid? stepUp, CancellationToken ct)
    {
        var dimension = await Dimension(payload.Dimension, ct);
        await checks.RefuseMirrored([dimension.Id], ct);
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM taxonomy_term WHERE dimension_id = {0} AND key = {1} FOR UPDATE", [dimension.Id, payload.Key], ct);
        var term = await db.TaxonomyTerms.AsTracking().Where(t => t.DimensionId == dimension.Id && t.Key == payload.Key)
                       .OrderBy(t => t.SortOrder).ThenBy(t => t.Key).FirstOrDefaultAsync(ct)
                   ?? throw Problems.Of("not_found", $"'{payload.Key}' is not a term of '{payload.Dimension}'.");
        var before = await db.TaxonomyTermLabels.Where(l => l.TermId == term.Id).ToDictionaryAsync(l => l.Language, l => l.Text, ct);
        if (payload.Labels.Count > 0) await WriteTermLabels(term.Id, payload.Labels, reviewer.AgentId is not null, ct);
        if (payload.UsageNote is not null) term.UsageNote = payload.UsageNote;
        if (payload.SortOrder is { } order) term.SortOrder = order;
        if (payload.Labels.Count > 0 || payload.UsageNote is not null) await RestampTerm(term, proposal, reviewer, payload.UsageNote is not null, ct);
        term.Version += 1;
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, string>(before);
        foreach (var (language, text) in payload.Labels) after[language] = text;
        await Audit("taxonomy.term_updated", "taxonomy_term", term.Id, $"{payload.Dimension}:{payload.Key}",
            $"Changed the term {payload.Key} in {payload.Dimension} (proposal {proposal.Id}).", reviewer, stepUp,
            before: new { labels = before }, after: new { labels = after, proposal = proposal.Id.ToString() });
    }

    // --- The organisation's own controls (OWN-05, REG-05, D-99) ---

    private async Task ApplyControl(Proposal proposal, ControlPayload payload, Reviewer reviewer, Guid userId, Guid? stepUp, CancellationToken ct)
    {
        if (!proposal.Private) throw Problems.Of("validation_error", "A control is only ever a record of your organisation's own.");
        await checks.ValidatedControl(payload, true, ct);
        var obligation = await checks.OwnObligation(payload.Obligation, ct);
        var kind = await db.LinkKinds.FirstOrDefaultAsync(k => k.Key == "control" && k.Active, ct)
                   ?? throw Problems.Of("unknown_key", "Controls are not on your list of link kinds.");
        var entry = await EnsureRegisterEntry(obligation, reviewer, ct);
        var item = await db.InternalItems.FirstOrDefaultAsync(i => i.KindId == kind.Id && i.Name == payload.Name, ct);
        if (item is { Active: false })
            throw Problems.Of("validation_error", "A control of that name was retired: restore it or reject this proposal.");
        if (item is null)
        {
            item = new InternalItem { Id = Guid.CreateVersion7(), KindId = kind.Id, Name = payload.Name, Reference = payload.Reference, Url = "", ExternalSystem = "", ExternalRef = "", Active = true };
            db.InternalItems.Add(item);
            await db.SaveChangesAsync(ct);
            await Audit("register.internal_item_created", "internal_item", item.Id, item.Name, "Internal item created.", reviewer, stepUp,
                after: new { kind = kind.Key, proposal = proposal.Id.ToString() });
        }
        else if (await db.InternalLinks.AnyAsync(l => l.TenantObligationId == entry.Id && l.InternalItemId == item.Id && l.RemovedAt == null, ct))
        {
            throw new ProblemException(409, "already_linked", "That control is already linked to this obligation.");
        }
        var link = new InternalLink
        {
            Id = Guid.CreateVersion7(), TenantObligationId = entry.Id, InternalItemId = item.Id, Label = item.Name, Url = "", ExternalRef = "",
            CreatedById = userId, CreatedAt = Now,
        };
        db.InternalLinks.Add(link);
        await db.SaveChangesAsync(ct);
        await Audit("register.internal_link_added", "internal_link", link.Id, link.Label, "Internal item linked.", reviewer, stepUp,
            after: new { obligationId = obligation.Id.ToString(), internalItemId = item.Id.ToString(), kind = kind.Key, proposal = proposal.Id.ToString() });
    }

    /// <summary>The register entry on an obligation, created on the first write that needs it, with the default compliance status.</summary>
    private async Task<TenantObligation> EnsureRegisterEntry(Obligation obligation, Reviewer reviewer, CancellationToken ct)
    {
        var existing = await db.TenantObligations.FirstOrDefaultAsync(e => e.ObligationId == obligation.Id, ct);
        if (existing is not null) return existing;
        var status = await db.ComplianceStatuses.FirstAsync(s => s.IsDefault && s.Active, ct);
        var entry = new TenantObligation
        {
            Id = Guid.CreateVersion7(), ObligationId = obligation.Id, ComplianceStatusId = status.Id, Applicability = "not_assessed",
            ApplicabilityReason = "", StatusNote = "", Process = "", System = "", EvidenceLocation = "", Version = 1, UpdatedAt = Now,
        };
        db.TenantObligations.Add(entry);
        await db.SaveChangesAsync(ct);
        var instrument = await db.Instruments.FirstAsync(i => i.Id == obligation.InstrumentId, ct);
        await auditor.Record(new AuditEntry("register.entry_created", "tenant_obligation", entry.Id,
            $"{TextRules.ShownShortName(instrument.ShortName, instrument.OfficialRef, checks.Settings.ShortNameMaxWords)}, {obligation.RefLabel}",
            "Register entry created.", After: new { obligationId = obligation.Id.ToString(), applicability = entry.Applicability }, Actor: reviewer.Actor), ct);
        return entry;
    }
}
