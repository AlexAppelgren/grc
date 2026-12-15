using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Feedback;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>
/// Library lists and terms are never written by a route (VOC-07): every change becomes an open
/// proposal, and nothing changes until a second, independent person or agent approves it in
/// the proposals queue. The checks a change obeys are made here before it is filed, so the
/// queue never holds a proposal its approval would refuse.
/// </summary>
internal sealed class LibraryProposals(AppDb db, Caller caller, Auditor auditor, VocabularyLogic lists, TimeProvider clock)
{
    private const string MirroredRefusal =
        "Those terms mirror the markets the platform covers and follow them on every deploy: none is added or renamed through a " +
        "proposal, and a record is never tagged with one. A record's market comes from its instrument or its authority.";

    private static string LabelOf(IReadOnlyDictionary<string, string> labels) => labels.TryGetValue("en", out var en) ? en : labels.Values.FirstOrDefault() ?? "";

    /// <summary>A list of fixed keys (the jurisdictions, D-94) is never added to or merged; a dimension whose terms mirror the jurisdictions is never changed (FP-04).</summary>
    private async Task RefuseVocabularyChange(VocabList entry, string kind, string[] keys, CancellationToken ct)
    {
        if (entry.FixedKeys && kind is "vocabulary_create" or "vocabulary_merge")
            throw Problems.Invalid("key", "fixed_keys",
                $"The keys of '{entry.Name}' are fixed: a proposal relabels, retires or restores a value, and never adds one or merges one away.");
        if (entry.Name == "term_dimension" && keys.Length > 0 && await db.TaxonomyTerms.AnyAsync(t => keys.Contains(t.Dimension.Key) && t.JurisdictionId != null, ct))
            throw Problems.Of("jurisdiction_term_mirrored", MirroredRefusal);
    }

    private async Task RefuseMirrored(Guid dimensionId, CancellationToken ct)
    {
        if (await db.TaxonomyTerms.AnyAsync(t => t.DimensionId == dimensionId && t.JurisdictionId != null, ct))
            throw Problems.Of("jurisdiction_term_mirrored", MirroredRefusal);
    }

    public async Task<ProposalAccepted> ProposeCreate(VocabList entry, VocabularyCreateBody body, CancellationToken ct)
    {
        await RefuseVocabularyChange(entry, "vocabulary_create", [], ct);
        var labels = await lists.ValidatedLabels(body.Labels, ct);
        var key = Text.KeyFor(labels, body.Key);
        await lists.CheckDuplicate(entry, key, ct);
        await lists.CheckNearDuplicate(entry, labels, body.Force ?? false, ct);
        var payload = new
        {
            list = entry.Name, key, labels, usageNote = (body.UsageNote ?? "").Trim(), kind = VocabularyLogic.ValidatedKind(entry, body.Kind),
            sortOrder = body.SortOrder, extra = await lists.ExtraPayload(entry, body.Extra, ct),
        };
        return await File("vocabulary_create", $"Add {LabelOf(labels)} to {entry.Name}", payload, entry.Name, null, ct);
    }

    public async Task<ProposalAccepted> ProposeRelabel(VocabList entry, string key, int? expectedVersion, VocabularyPatchBody body, CancellationToken ct)
    {
        var row = await lists.RowByKey(entry, key, ct);
        if (expectedVersion is int expected) IfMatch.Check(expected, row.Version);
        var labels = body.Labels is { Count: > 0 } ? await lists.ValidatedLabels(body.Labels, ct) : [];
        var extra = await lists.ExtraPayload(entry, body.Extra, ct);
        var payload = new { list = entry.Name, key, labels, usageNote = body.UsageNote, sortOrder = body.SortOrder, extra = extra.Count > 0 ? extra : null };
        return await File("vocabulary_relabel", $"Change {key} on {entry.Name}", payload, entry.Name, row.Id, ct);
    }

    public async Task<ProposalAccepted> ProposeRetire(VocabList entry, string key, bool confirm, CancellationToken ct)
    {
        var row = await lists.RowByKey(entry, key, ct);
        await RefuseVocabularyChange(entry, "vocabulary_retire", [key], ct);
        if (row.IsSystem && !entry.FixedKeys) throw Problems.Of("system_row", $"{key} is a system value: it can be relabelled but not retired.");
        if (row.UsageCount > 0 && !confirm)
            throw new ProblemException(409, "in_use", $"{key} is used by {row.UsageCount} records. Retiring keeps them readable and removes it from pickers.")
                { Extra = new Dictionary<string, object?> { ["usageCount"] = row.UsageCount } };
        if (!row.Active) throw Problems.Of("invalid_transition", $"{key} is already retired.");
        return await File("vocabulary_retire", $"Retire {key} from {entry.Name}", new { list = entry.Name, key }, entry.Name, row.Id, ct);
    }

    public async Task<ProposalAccepted> ProposeRestore(VocabList entry, string key, CancellationToken ct)
    {
        var row = await lists.RowByKey(entry, key, ct);
        if (row.Active) throw Problems.Of("invalid_transition", $"{key} is not retired.");
        return await File("vocabulary_restore", $"Restore {key} to {entry.Name}", new { list = entry.Name, key }, entry.Name, row.Id, ct);
    }

    /// <summary>A merge proposal, or its preview: the rows its approval would move, counted the way the approval moves them.</summary>
    public async Task<object> ProposeMerge(VocabList entry, string key, string into, bool dryRun, CancellationToken ct)
    {
        await RefuseVocabularyChange(entry, "vocabulary_merge", [key, into], ct);
        var source = await lists.RowByKey(entry, key, ct);
        var target = await lists.RowByKey(entry, into, ct);
        if (source.Id == target.Id) throw Problems.Invalid("into", "same_value", "Choose a different value to merge into.");
        if (!target.Active) throw Problems.Of("invalid_transition", $"{into} is retired: restore it before merging into it.");
        if ((source.Kind ?? "") != (target.Kind ?? ""))
            throw Problems.Of("invalid_transition", $"{key} and {into} are values of different kinds, so the records carrying {key} cannot take {into}.");
        if (source.UsageCount > 0 && entry.LinkList.Count == 0)
            throw Problems.Of("invalid_transition", $"{key} is in use and a merge on '{entry.Name}' moves none of what uses it: move or retire those first.");
        if (source.IsSystem) throw Problems.Of("system_row", $"{key} is a system value: it can be relabelled but not merged away.");
        if (dryRun)
        {
            var repointed = 0;
            foreach (var link in entry.LinkList)
            {
                var twin = string.Join(" AND ", link.UniqueWith.Select(c => $"w.{c} = u.{c}"));
                var notTwin = link.UniqueWith.Length == 0 ? "" : $" AND NOT EXISTS (SELECT 1 FROM {link.Table} w WHERE w.{link.Column} = $2 AND {twin})";
                repointed += await db.Scalar<int>($"SELECT count(*)::int FROM {link.Table} u WHERE u.{link.Column} = $1{notTwin}", [source.Id, target.Id], ct);
            }
            return new VocabularyMerged(key, into, source.UsageCount, repointed, true);
        }
        return await File("vocabulary_merge", $"Merge {key} into {into} on {entry.Name}", new { list = entry.Name, key, into }, entry.Name, source.Id, ct);
    }

    public async Task<ProposalAccepted> ProposeTermCreate(TaxonomyTermCreateBody body, CancellationToken ct)
    {
        var dimension = await Terms.DimensionByKey(db, body.Dimension, ct);
        await RefuseMirrored(dimension.Id, ct);
        var labels = await lists.ValidatedLabels(body.Labels, ct);
        var key = Text.KeyFor(labels, body.Key);
        if (await db.Scalar<bool>("SELECT EXISTS (SELECT 1 FROM taxonomy_term WHERE dimension_id = $1 AND lower(key) = lower($2))", [dimension.Id, key], ct))
            throw Problems.Of("duplicate_key", $"'{key}' already exists in '{body.Dimension}'.");
        if (!string.IsNullOrEmpty(body.Parent)) await Terms.TermByRef(db, body.Dimension, body.Parent, ct);
        var payload = new { dimension = body.Dimension, key, labels, usageNote = (body.UsageNote ?? "").Trim(), parent = body.Parent };
        return await File("term_create", $"Add the term {LabelOf(labels)} to {body.Dimension}", payload, "taxonomy_term", null, ct);
    }

    public async Task<ProposalAccepted> ProposeTermUpdate(Guid termId, int? expectedVersion, VocabularyPatchBody body, CancellationToken ct)
    {
        var term = await db.TaxonomyTerms.Where(t => t.Id == termId).Select(t => new { t.Id, t.Key, t.Version, t.DimensionId, Dimension = t.Dimension.Key })
                       .FirstOrDefaultAsync(ct) ?? throw Problems.NotFound("That term is not here.");
        await RefuseMirrored(term.DimensionId, ct);
        if (expectedVersion is int expected) IfMatch.Check(expected, term.Version);
        var labels = body.Labels is { Count: > 0 } ? await lists.ValidatedLabels(body.Labels, ct) : [];
        var payload = new { dimension = term.Dimension, key = term.Key, labels, usageNote = body.UsageNote, sortOrder = body.SortOrder };
        return await File("term_update", $"Change the term {term.Key} in {term.Dimension}", payload, "taxonomy_term", term.Id, ct);
    }

    /// <summary>
    /// Files an open proposal by the calling person and records `proposal.created` with it, in
    /// the request's transaction. The proposal is the only door into the library: approving it
    /// is the proposals queue's, by someone other than the proposer.
    /// </summary>
    private async Task<ProposalAccepted> File(string kind, string title, object payload, string targetType, Guid? targetId, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions.Api);
        var proposal = new Proposal
        {
            Id = Guid.CreateVersion7(), Kind = kind, TargetType = targetType, TargetId = targetId, Title = title.Trim(), Payload = json,
            FieldSources = "{}", SourceLabel = "", SourceUrl = "", RiskFlags = [], Origin = "user", Model = "", Status = "open",
            RejectionCode = "", ReviewNote = "", IsBatch = false, RowCount = 0, CreatedAt = clock.GetUtcNow().UtcDateTime,
            ProposedByUserId = caller.RequireUserId(), Private = false,
        };
        db.Proposals.Add(proposal);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("proposal.created", "proposal", proposal.Id, proposal.Title, $"Proposed: {proposal.Title}",
            After: new { kind, payload, origin = proposal.Origin }), ct);
        var name = await db.AppUsers.Where(u => u.Id == proposal.ProposedByUserId).Select(u => u.Name).FirstAsync(ct);
        return new ProposalAccepted(new ProposalRow(
            proposal.Id, kind, proposal.Status, proposal.Title, targetType, targetId, null, JsonElement.Parse(json),
            JsonElement.Parse("{}"), "", "", [], null, proposal.Origin, null, "", new NamedRef(proposal.ProposedByUserId.Value, name),
            null, false, null, null, null, null, null, "", "", null, false, 0, proposal.CreatedAt));
    }
}
