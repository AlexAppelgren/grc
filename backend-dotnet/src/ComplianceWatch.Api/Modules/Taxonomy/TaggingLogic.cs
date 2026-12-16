using ComplianceWatch.Data;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>
/// The organisation's own tags on records (VOC-08). A record is tagged only when the caller
/// can read it: a record they cannot read answers 404 like one that does not exist. One audit
/// event per call; a bulk tagging writes one event naming every id.
/// </summary>
internal sealed class TaggingLogic(AppDb db, Caller caller, Auditor auditor, TaxonomySettings settings)
{
    private const string NotFound = "There is nothing at this address in your organisation.";

    // subject type -> (permission to read it, the SQL answering its title)
    private static readonly Dictionary<string, (string Permission, string Title)> Subjects = new()
    {
        ["obligation"] = (Permissions.LibraryRead, "SELECT stable_key FROM obligation WHERE id = $1"),
        ["change"] = (Permissions.WatchRead, "SELECT title FROM regulatory_change WHERE id = $1"),
        ["change_case"] = (Permissions.CasesRead, "SELECT c.title FROM change_case k JOIN regulatory_change c ON c.id = k.change_id WHERE k.id = $1"),
        ["tenant_obligation"] = (Permissions.RegisterRead, "SELECT o.stable_key FROM tenant_obligation t JOIN obligation o ON o.id = t.obligation_id WHERE t.id = $1"),
    };

    // subject type -> its table, which is also the kind its audit rows are filed under, so a
    // tag on a regulatory change reads in that change's own history.
    private static readonly Dictionary<string, string> Tables = new()
    {
        ["obligation"] = "obligation", ["change"] = "regulatory_change", ["change_case"] = "change_case", ["tenant_obligation"] = "tenant_obligation",
    };

    private static (string Permission, string Title) KindOf(string subjectType) => Subjects.TryGetValue(subjectType, out var found)
        ? found
        : throw Problems.Of("unsupported_subject", $"'{subjectType}' records cannot be tagged; tag an obligation, a change, a case or a register entry.");

    private async Task<(Guid Id, string Key)> Tag(string key, bool applying, CancellationToken ct)
    {
        var found = await db.Rows("SELECT id, active FROM tenant_tag WHERE key = $1", [key], r => (r.GetGuid(0), r.GetBoolean(1)), ct);
        if (found.Count == 0 || (applying && !found[0].Item2)) throw Problems.Of("unknown_key", $"'{key}' is not one of your organisation's tags.");
        return (found[0].Item1, key);
    }

    private async Task<string> TitleOf(string subjectType, Guid subjectId, CancellationToken ct)
    {
        var (permission, sql) = KindOf(subjectType);
        var title = caller.Has(permission) ? (await db.Rows(sql, [subjectId], r => r.GetString(0), ct)).FirstOrDefault() : null;
        return title ?? throw Problems.NotFound(NotFound);
    }

    public async Task<TaggingRecordTags> Add(TaggingBody body, CancellationToken ct)
    {
        KindOf(body.SubjectType);
        var tag = await Tag(body.TagKey, applying: true, ct);
        var title = await TitleOf(body.SubjectType, body.SubjectId, ct);
        var created = await db.Execute("INSERT INTO tagging (id, subject_type, subject_id, created_at, tag_id) VALUES ($1, $2, $3, now(), $4) " +
                                       "ON CONFLICT (tag_id, subject_type, subject_id) DO NOTHING", [Guid.CreateVersion7(), body.SubjectType, body.SubjectId, tag.Id], ct) > 0;
        await auditor.Record(new AuditEntry("taggings.added", Tables[body.SubjectType], body.SubjectId, title,
            created ? $"Tagged with {tag.Key}." : $"Already tagged with {tag.Key}; nothing changed.", After: new { tag = tag.Key, changed = created }), ct);
        return await TagsOf(body.SubjectType, body.SubjectId, ct);
    }

    public async Task<TaggingRecordTags> Remove(TaggingBody body, CancellationToken ct)
    {
        KindOf(body.SubjectType);
        var tag = await Tag(body.TagKey, applying: false, ct);
        var title = await TitleOf(body.SubjectType, body.SubjectId, ct);
        var deleted = await db.Execute("DELETE FROM tagging WHERE tag_id = $1 AND subject_type = $2 AND subject_id = $3", [tag.Id, body.SubjectType, body.SubjectId], ct) > 0;
        await auditor.Record(new AuditEntry("taggings.removed", Tables[body.SubjectType], body.SubjectId, title,
            deleted ? $"Removed the tag {tag.Key}." : $"Was not tagged with {tag.Key}; nothing changed.",
            Before: deleted ? new { tag = tag.Key } : null, After: new { tag = tag.Key, changed = deleted }), ct);
        return await TagsOf(body.SubjectType, body.SubjectId, ct);
    }

    private async Task<TaggingRecordTags> TagsOf(string subjectType, Guid subjectId, CancellationToken ct)
    {
        var tags = await db.Rows("SELECT t.id, t.key FROM tenant_tag t JOIN tagging g ON g.tag_id = t.id WHERE g.subject_type = $1 AND g.subject_id = $2 ORDER BY t.sort_order, t.key",
            [subjectType, subjectId], r => (Id: r.GetGuid(0), Key: r.GetString(1)), ct);
        return new TaggingRecordTags(subjectType, subjectId, await Refs(tags, ct));
    }

    private async Task<List<VocabRef>> Refs(List<(Guid Id, string Key)> tags, CancellationToken ct)
    {
        var order = await Reading.LanguageOrder(db, caller, ct);
        var labels = await Labels.For(db, "tenant_tag", tags.Select(t => t.Id), ct);
        return tags.Select(t => new VocabRef(t.Key, null, Reading.LabelOf(labels.Texts(t.Id), order, labels.Original(t.Id), t.Key))).ToList();
    }

    /// <summary>One tag on many records (VOC-08): previewed on a dry run, then one write and one audit event naming every id.</summary>
    public async Task<TaggingBatchOutcome> Batch(TaggingBatchBody body, bool dryRun, CancellationToken ct)
    {
        var (permission, _) = KindOf(body.SubjectType);
        var ids = (body.SubjectIds ?? []).Distinct().ToList();
        if (ids.Count == 0) throw Problems.Invalid("subjectIds", "required", "Choose at least one record.");
        if (ids.Count > settings.BulkTaggingMaxRecords)
            throw Problems.Of("too_many_records", $"Tag at most {settings.BulkTaggingMaxRecords} records at a time; {ids.Count} were selected.");
        var tag = await Tag(body.TagKey, applying: true, ct);
        var reached = caller.Has(permission)
            ? (await db.Rows($"SELECT id FROM {Tables[body.SubjectType]} WHERE id = ANY($1)", [ids.ToArray()], r => r.GetGuid(0), ct)).ToHashSet()
            : [];
        var carried = (await db.Rows("SELECT subject_id FROM tagging WHERE tag_id = $1 AND subject_type = $2 AND subject_id = ANY($3)",
            [tag.Id, body.SubjectType, reached.ToArray()], r => r.GetGuid(0), ct)).ToHashSet();
        var gained = ids.Where(i => reached.Contains(i) && !carried.Contains(i)).ToList();
        var already = ids.Where(carried.Contains).ToList();
        var skipped = ids.Count - gained.Count - already.Count;
        if (!dryRun)
        {
            foreach (var id in gained)
                await db.Execute("INSERT INTO tagging (id, subject_type, subject_id, created_at, tag_id) VALUES ($1, $2, $3, now(), $4) " +
                                 "ON CONFLICT (tag_id, subject_type, subject_id) DO NOTHING", [Guid.CreateVersion7(), body.SubjectType, id, tag.Id], ct);
            await auditor.Record(new AuditEntry("taggings.batch_added", "tenant_tag", tag.Id, tag.Key,
                $"Tagged {gained.Count} {body.SubjectType} records with {tag.Key}; {already.Count} already carried it and {skipped} were skipped.",
                After: new { tag = tag.Key, subjectType = body.SubjectType, ids = gained.Concat(already).ToList(), added = gained, skipped }), ct);
        }
        var label = (await Refs([tag], ct))[0];
        return new TaggingBatchOutcome(label, body.SubjectType, new TaggingIds(gained.Count, gained), new TaggingIds(already.Count, already), new TaggingSkipped(skipped));
    }
}
