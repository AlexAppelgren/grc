using System.Data.Common;
using System.Net.Mail;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>A list row as the generic routes read it, with its usage count and its own columns.</summary>
internal sealed record ListRow(
    Guid Id, string Key, string? Kind, string UsageNote, int SortOrder, bool Active, bool IsSystem, bool IsDefault, int Version,
    int UsageCount, Dictionary<string, object?> Extra, string VerifiedOrigin, AgentRef? ConfirmedBy, AgentRef? ProposedBy);

/// <summary>
/// The vocabulary lists (VOC-01 to VOC-04, VOC-07): one code path for every list in
/// <see cref="Registry"/>. The organisation's own lists are written here under `vocab.manage`
/// through the auditor; a library list is never written here: every write becomes a proposal
/// (<see cref="LibraryProposals"/>). Retire, never delete; a merge re-points in one audited
/// transaction; system rows are relabelled, never removed; a category never goes empty.
/// </summary>
internal sealed class VocabularyLogic(AppDb db, Caller caller, Auditor auditor, TaxonomySettings settings, TimeProvider clock)
{
    internal const string SubjectType = "vocabulary";
    private const double NearDuplicateRecall = 0.3;
    private const double NearDuplicateRatio = 0.8;
    private const int MaxCandidates = 5;
    private const int LabelMaxChars = 200;

    // --- Who may call (the logic gates of routes with more than one principal) ---

    internal static ProblemException Deny(string permission) =>
        new(403, "permission_denied", "You do not have access to this.") { RequiredPermission = permission };

    internal void RequireWriter(params string[] permissions)
    {
        if (!caller.IsPerson) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (permissions.Length > 0 && !permissions.Any(caller.Has)) throw Deny(permissions[0]);
        if (caller.IsReadOnlyCredential) throw Problems.Of("read_only_credential", "This credential can read but never change anything.");
    }

    /// <summary>
    /// A person's session, or a machine holding `library:read` (AGT-02). The organisation's own
    /// lists are its own layer: an agent access credential reads them only with `tenant:read`
    /// and its tenant reach on (ACC-04, ACC-08).
    /// </summary>
    internal async Task RequireReader(bool library, CancellationToken ct)
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.Kind != CallerKind.Machine) return;
        if (!caller.HasScope(Permissions.Scopes.LibraryRead)) throw Deny(Permissions.Scopes.LibraryRead);
        if (library || caller.AgentAccessId is not Guid access) return;
        var reach = caller.HasScope(Permissions.Scopes.TenantRead) && await db.Scalar<bool>(
            "SELECT EXISTS (SELECT 1 FROM agent_access WHERE id = $1 AND active AND tenant_reach)", [access], ct);
        if (!reach)
            throw Problems.Of("tenant_reach_off", "This agent does not read the bank's register, so it reads the library alone.");
    }

    internal static VocabList Entry(string listName) => Registry.Find(listName) ?? throw Problems.NotFound(
        $"'{listName}' is not a vocabulary list. Valid lists: {string.Join(", ", Registry.Lists.Select(l => l.Name).Order(StringComparer.Ordinal))}.");

    internal Task<List<string>> Order(CancellationToken ct) => Reading.LanguageOrder(db, caller, ct);

    // --- Reading ---

    public async Task<VocabularyListPage> ListOfLists(CancellationToken ct)
    {
        var items = new List<VocabularyListEntry>();
        foreach (var entry in Registry.Lists)
        {
            var (total, retired) = (await db.Rows($"SELECT count(*)::int, count(*) FILTER (WHERE NOT active)::int FROM {entry.Table}", [],
                r => (r.GetInt32(0), r.GetInt32(1)), ct))[0];
            items.Add(new VocabularyListEntry(entry.Name, entry.Tier, entry.KindName, entry.KindValues, total - retired, retired, true));
        }
        return new VocabularyListPage(items, items.Count);
    }

    public async Task<VocabularyRowPage> RowsOf(string listName, bool includeRetired, CancellationToken ct)
    {
        var entry = Entry(listName);
        await RequireReader(entry.IsLibrary, ct);
        var rows = await ReadRows(entry, includeRetired ? "true" : "v.active", [], ct);
        var items = await ToRows(entry, rows, await Order(ct), ct);
        return new VocabularyRowPage(items, items.Count);
    }

    public async Task<VocabularyRowDetail> Detail(string listName, string key, CancellationToken ct)
    {
        var entry = Entry(listName);
        await RequireReader(entry.IsLibrary, ct);
        var row = await RowByKey(entry, key, ct);
        var labels = await Labels.For(db, entry.Table, [row.Id], ct);
        var b = Row(entry, row, labels, await Order(ct));
        return new VocabularyRowDetail(b.Key, b.Kind, b.Label, b.Labels, b.UsageNote, b.SortOrder, b.Active, b.IsSystem, b.IsDefault,
            b.UsageCount, b.Version, b.Extra, b.VerifiedOrigin, b.ConfirmedByAgent, b.ProposedByAgent, labels.Original(row.Id), labels.Machine(row.Id));
    }

    internal async Task<List<ListRow>> ReadRows(VocabList entry, string where, object?[] args, CancellationToken ct, bool forUpdate = false)
    {
        var library = entry.IsLibrary
            ? "v.verified_origin, ca.id, ca.key, pa.id, pa.key"
            : "''::text, NULL::uuid, NULL::text, NULL::uuid, NULL::text";
        var joins = entry.IsLibrary
            ? "LEFT JOIN agent ca ON ca.id = v.verified_by_agent_id LEFT JOIN proposal p ON p.id = v.applied_by_proposal_id LEFT JOIN agent pa ON pa.id = p.proposed_by_agent_id"
            : "";
        var extras = string.Concat(entry.ExtraColumns.Select(e => e.Type == ExtraType.JurisdictionRef
            ? $", (SELECT j.key FROM jurisdiction j WHERE j.id = v.{e.Column})"
            : $", v.{e.Column}"));
        if (forUpdate)
            await db.Execute($"SELECT 1 FROM {entry.Table} v WHERE {where} ORDER BY v.key FOR UPDATE", args, ct);
        var sql = $"SELECT v.id, v.key, v.kind, v.usage_note, v.sort_order, v.active, v.is_system, v.is_default, v.version, ({entry.Usage})::int, {library}{extras} " +
                  $"FROM {entry.Table} v {joins} WHERE {where} ORDER BY v.sort_order, v.key";
        return await db.Rows(sql, args, r => Map(entry, r), ct);
    }

    private static ListRow Map(VocabList entry, DbDataReader r)
    {
        var extra = new Dictionary<string, object?>();
        for (var i = 0; i < entry.ExtraColumns.Count; i++)
        {
            var column = entry.ExtraColumns[i];
            var at = 15 + i;
            extra[column.Name] = r.IsDBNull(at) ? null : column.Type switch
            {
                ExtraType.Bool => r.GetBoolean(at),
                ExtraType.PositiveInt or ExtraType.NullablePositiveInt => r.GetInt32(at),
                ExtraType.Department => r.GetGuid(at).ToString(),
                _ => r.GetString(at),
            };
        }
        AgentRef? Agent(int at) => r.IsDBNull(at) ? null : new AgentRef(r.GetGuid(at), r.GetString(at + 1));
        return new ListRow(r.GetGuid(0), r.GetString(1), r.NullableString(2), r.GetString(3), r.GetInt32(4), r.GetBoolean(5), r.GetBoolean(6),
            r.GetBoolean(7), r.GetInt32(8), r.GetInt32(9), extra, r.GetString(10), Agent(11), Agent(13));
    }

    internal async Task<ListRow> RowByKey(VocabList entry, string key, CancellationToken ct, bool forUpdate = false) =>
        (await ReadRows(entry, "v.key = $1", [key], ct, forUpdate)).FirstOrDefault()
        ?? throw Problems.NotFound($"'{key}' is not a row of '{entry.Name}'.");

    internal static VocabularyRow Row(VocabList entry, ListRow row, Labels labels, IReadOnlyList<string> order)
    {
        var texts = labels.Texts(row.Id);
        return new VocabularyRow(row.Key, row.Kind, Reading.LabelOf(texts, order, labels.Original(row.Id), row.Key), texts, row.UsageNote,
            row.SortOrder, row.Active, row.IsSystem, row.IsDefault, row.UsageCount, row.Version, row.Extra, row.VerifiedOrigin, row.ConfirmedBy, row.ProposedBy);
    }

    private async Task<List<VocabularyRow>> ToRows(VocabList entry, List<ListRow> rows, IReadOnlyList<string> order, CancellationToken ct)
    {
        var labels = await Labels.For(db, entry.Table, rows.Select(r => r.Id), ct);
        return rows.Select(r => Row(entry, r, labels, order)).ToList();
    }

    // --- Validation shared by create, suggest and the proposals ---

    /// <summary>Labels are translation rows keyed by an active content language (I18N-01), each at most 200 characters unless uncapped.</summary>
    internal async Task<Dictionary<string, string>> ValidatedLabels(IReadOnlyDictionary<string, string>? labels, CancellationToken ct, bool capped = true)
    {
        var cleaned = (labels ?? new Dictionary<string, string>())
            .Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value.Trim());
        if (cleaned.Count == 0) throw Problems.Invalid("labels", "required", "Give the value a label in at least one language.");
        var tooLong = cleaned.Where(p => capped && p.Value.Length > LabelMaxChars).Select(p => p.Key).Order(StringComparer.Ordinal).FirstOrDefault();
        if (tooLong is not null)
            throw Problems.Invalid($"labels.{tooLong}", "too_long", $"labels.{tooLong}: a label is at most {LabelMaxChars} characters; shorten it.");
        var known = await db.Languages.Where(l => l.Active).Select(l => l.Key).ToListAsync(ct);
        var unknown = cleaned.Keys.Except(known).Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
            throw Problems.Of("unknown_key", $"{string.Join(", ", unknown)} is not a content language. Valid languages: {string.Join(", ", known.Order(StringComparer.Ordinal))}.");
        return cleaned;
    }

    internal static string? ValidatedKind(VocabList entry, string? kind)
    {
        if (entry.KindValues.Count == 0) return null;
        if (string.IsNullOrEmpty(kind))
        {
            if (entry.KindRequired)
                throw Problems.Of("unknown_key", $"Choose a {entry.KindName}. Valid values: {string.Join(", ", entry.KindValues)}.");
            return null;
        }
        if (!entry.KindValues.Contains(kind))
            throw Problems.Of("unknown_key", $"'{kind}' is not a {entry.KindName}. Valid values: {string.Join(", ", entry.KindValues)}.");
        return kind;
    }

    /// <summary>
    /// The list's own columns from a write's `extra`, by column name or camelCase; any other
    /// key is dropped. Each value is checked here, so a wrong one is a 422 at the write or the
    /// proposal, never a failure later. Returns column → value as stored.
    /// </summary>
    internal async Task<Dictionary<Extra, object?>> ExtraColumns(VocabList entry, IReadOnlyDictionary<string, JsonElement>? extra, CancellationToken ct)
    {
        var columns = new Dictionary<Extra, object?>();
        foreach (var (name, value) in extra ?? new Dictionary<string, JsonElement>())
        {
            var column = entry.ExtraColumns.FirstOrDefault(e => e.Name == name || e.Column == name);
            if (column is null) continue;
            var isNull = value.ValueKind == JsonValueKind.Null;
            columns[column] = column.Type switch
            {
                ExtraType.Bool => value.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => throw Problems.Invalid(column.Name, "invalid", $"{column.Name}: must be true or false."),
                },
                ExtraType.PositiveInt => PositiveInt(column, value),
                ExtraType.NullablePositiveInt => isNull ? null : PositiveInt(column, value),
                ExtraType.Email => Email(column, value),
                ExtraType.JurisdictionRef => isNull ? null : await JurisdictionId(value, ct),
                ExtraType.Department => isNull ? null : await DepartmentId(value, ct),
                _ => null,
            };
        }
        return columns;
    }

    /// <summary>The list's own columns as a proposal stores and shows them: camelCased, a reference as the key it names.</summary>
    internal async Task<Dictionary<string, object?>> ExtraPayload(VocabList entry, IReadOnlyDictionary<string, JsonElement>? extra, CancellationToken ct)
    {
        var payload = new Dictionary<string, object?>();
        foreach (var (column, value) in await ExtraColumns(entry, extra, ct))
            payload[column.Name] = column.Type == ExtraType.JurisdictionRef && value is Guid id
                ? await db.Jurisdictions.Where(j => j.Id == id).Select(j => j.Key).FirstAsync(ct)
                : value;
        return payload;
    }

    private static int PositiveInt(Extra column, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0) return number;
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed) && parsed >= 0) return parsed;
        throw Problems.Invalid(column.Name, "invalid", $"{column.Name}: Ensure this value is a whole number of 0 or more.");
    }

    private static string Email(Extra column, JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : value.ValueKind == JsonValueKind.Null ? "" : null;
        if (text is null || text.Length > 254 || (text.Length > 0 && !MailAddress.TryCreate(text, out _)))
            throw Problems.Invalid(column.Name, "invalid", $"{column.Name}: Enter a valid email address.");
        return text;
    }

    private async Task<Guid> JurisdictionId(JsonElement value, CancellationToken ct)
    {
        var key = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var found = key is null ? null : await db.Jurisdictions.Where(j => j.Key == key && j.Active).Select(j => (Guid?)j.Id).FirstOrDefaultAsync(ct);
        if (found is Guid id) return id;
        var valid = await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).Select(j => j.Key).ToListAsync(ct);
        throw Problems.Of("unknown_key", $"'{key}' is not a jurisdiction. Valid values: {string.Join(", ", valid)}.");
    }

    /// <summary>A team sits in an active business area, business unit or function (TEN-02, D-21); a unit that does not exist is 404.</summary>
    private async Task<Guid> DepartmentId(JsonElement value, CancellationToken ct)
    {
        if (value.ValueKind != JsonValueKind.String || !Guid.TryParse(value.GetString(), out var id))
            throw Problems.Invalid("orgUnitId", "invalid", "orgUnitId: Choose a department of your organisation.");
        var unit = await db.OrgUnits.Where(u => u.Id == id).Select(u => new { u.Kind, u.Active }).FirstOrDefaultAsync(ct) ?? throw Problems.NotFound();
        if (unit.Kind is not ("business_area" or "business_unit" or "function") || !unit.Active)
            throw Problems.Invalid("orgUnitId", "invalid", "orgUnitId: A team sits in an active department, never in a group or a legal entity.");
        return id;
    }

    private async Task<List<(string Key, string Label)>> Candidates(VocabList entry, IEnumerable<string> keys, CancellationToken ct)
    {
        var rows = await ReadRows(entry, "v.key = ANY($1)", [keys.ToArray()], ct);
        var labels = await Labels.For(db, entry.Table, rows.Select(r => r.Id), ct);
        return rows.Select(r => (r.Key, Reading.LabelOf(labels.Texts(r.Id), [Reading.Fallback], null, r.Key))).ToList();
    }

    private static Dictionary<string, object?> CandidateExtra(List<(string Key, string Label)> found) =>
        new() { ["candidates"] = found.Select(c => new { key = c.Key, label = c.Label }).ToList() };

    /// <summary>Case-insensitive uniqueness: the 409 names the value that already has the key, so the screen can offer it.</summary>
    internal async Task CheckDuplicate(VocabList entry, string key, CancellationToken ct)
    {
        var clash = await db.Rows($"SELECT key FROM {entry.Table} WHERE lower(key) = lower($1) ORDER BY sort_order, key LIMIT 1", [key], r => r.GetString(0), ct);
        if (clash.Count == 0) return;
        throw new ProblemException(409, "duplicate_key", $"'{key}' already exists on this list.") { Extra = CandidateExtra(await Candidates(entry, clash, ct)) };
    }

    /// <summary>
    /// A near duplicate is a typo or a case variant, not a different value sharing words
    /// (AC-VOC3): trigram similarity recalls candidates, the edit ratio on the folded labels
    /// decides. `force` insists.
    /// </summary>
    internal async Task CheckNearDuplicate(VocabList entry, IReadOnlyDictionary<string, string> labels, bool force, CancellationToken ct)
    {
        if (force) return;
        var best = new Dictionary<string, double>();
        foreach (var text in labels.Values)
        {
            var wanted = Text.Fold(text);
            var matches = await db.Rows(
                $"SELECT v.key, l.text FROM {entry.Table}_label l JOIN {entry.Table} v ON v.id = l.vocabulary_id " +
                "WHERE v.active AND similarity(l.text, $1) >= $2 ORDER BY similarity(l.text, $1) DESC, l.language",
                [text, NearDuplicateRecall], r => (Key: r.GetString(0), Text: r.GetString(1)), ct);
            foreach (var (key, label) in matches)
            {
                var ratio = Text.Ratio(wanted, Text.Fold(label));
                if (ratio >= NearDuplicateRatio && (!best.TryGetValue(key, out var held) || held < ratio)) best[key] = ratio;
            }
        }
        if (best.Count == 0) return;
        var ranked = best.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(MaxCandidates).Select(p => p.Key).ToList();
        var found = await Candidates(entry, ranked, ct);
        found = ranked.Select(k => found.First(c => c.Key == k)).ToList();
        throw new ProblemException(422, "near_duplicate", $"Did you mean {found[0].Label}?") { Extra = CandidateExtra(found) };
    }

    /// <summary>Writes labels onto a row (D-12). The first labels a row gets name its original: English when among them, else the first.</summary>
    internal async Task WriteLabels(string table, string owner, Guid id, IReadOnlyDictionary<string, string> labels, CancellationToken ct)
    {
        var existing = await db.Rows($"SELECT language, is_original FROM {table}_label WHERE {owner} = $1", [id], r => (r.GetString(0), r.GetBoolean(1)), ct);
        var original = existing.Any(e => e.Item2) ? null : labels.ContainsKey("en") ? "en" : labels.Keys.FirstOrDefault();
        foreach (var (language, text) in labels)
        {
            if (existing.Any(e => e.Item1 == language))
                await db.Execute($"UPDATE {table}_label SET text = $3, is_machine = false WHERE {owner} = $1 AND language = $2", [id, language, text], ct);
            else
                await db.Execute($"INSERT INTO {table}_label (id, {owner}, language, text, is_original, is_machine) VALUES ($1, $2, $3, $4, $5, false)",
                    [Guid.CreateVersion7(), id, language, text, language == original], ct);
        }
    }

    // --- Writing the organisation's own lists (vocab.manage) ---

    public async Task<VocabularyRow> Create(VocabList entry, VocabularyCreateBody body, CancellationToken ct)
    {
        var labels = await ValidatedLabels(body.Labels, ct);
        var key = Text.KeyFor(labels, body.Key);
        // A list holds at most TENANT_LIST_MAX_ROWS rows, retired ones included, so a whole-list read stays bounded (H32).
        if (await db.Scalar<int>($"SELECT count(*)::int FROM {entry.Table}", [], ct) >= settings.TenantListMaxRows)
            throw Problems.Of("list_full", $"{entry.Name} already holds {settings.TenantListMaxRows} values, the most a list may hold; merge or reuse one instead.");
        await CheckDuplicate(entry, key, ct);
        await CheckNearDuplicate(entry, labels, body.Force, ct);
        var kind = ValidatedKind(entry, body.Kind);
        var extra = await ExtraColumns(entry, body.Extra, ct);
        // A column the body leaves out takes the model's default: on, nought, no address or no reference.
        foreach (var column in entry.ExtraColumns.Where(c => !extra.ContainsKey(c)))
            extra[column] = column.Type switch { ExtraType.Bool => true, ExtraType.PositiveInt => 0, ExtraType.Email => "", _ => null };
        var sortOrder = body.SortOrder ?? await db.Scalar<int>($"SELECT coalesce(max(sort_order) + 1, 0)::int FROM {entry.Table}", [], ct);
        var id = Guid.CreateVersion7();
        object?[] args = [id, key, kind, (body.UsageNote ?? "").Trim(), sortOrder, clock.GetUtcNow().UtcDateTime, .. extra.Values];
        var names = string.Concat(extra.Keys.Select(e => $", {e.Column}"));
        var values = string.Concat(extra.Keys.Select((_, i) => $", ${7 + i}"));
        await db.Execute($"INSERT INTO {entry.Table} (id, key, kind, usage_note, sort_order, active, is_system, is_default, created, version{names}) " +
                         $"VALUES ($1, $2, $3, $4, $5, true, false, false, $6, 1{values})", args, ct);
        await WriteLabels(entry.Table, "vocabulary_id", id, labels, ct);
        var row = await RowByKey(entry, key, ct);
        await auditor.Record(new AuditEntry("vocabulary.created", SubjectType, id, $"{entry.Name}:{key}", $"Added {key} to {entry.Name}.",
            After: new { list = entry.Name, key, labels, kind, extra = row.Extra }), ct);
        // Creating the value answers the suggestions that asked for it.
        await db.Execute("UPDATE vocabulary_suggestion SET status = 'accepted', resolved_at = $3 WHERE list_name = $1 AND key = $2 AND status = 'pending'",
            [entry.Name, key, clock.GetUtcNow().UtcDateTime], ct);
        return Row(entry, row, await Labels.For(db, entry.Table, [id], ct), await Order(ct));
    }

    public async Task<VocabularyRow> Patch(VocabList entry, string key, int? expectedVersion, VocabularyPatchBody body, CancellationToken ct)
    {
        var row = await RowByKey(entry, key, ct, forUpdate: true);
        if (expectedVersion is int expected) IfMatch.Check(expected, row.Version);
        var before = new { labels = (await Labels.For(db, entry.Table, [row.Id], ct)).Texts(row.Id), usageNote = row.UsageNote, extra = row.Extra };
        var labels = body.Labels is { Count: > 0 } ? await ValidatedLabels(body.Labels, ct) : [];
        var extra = await ExtraColumns(entry, body.Extra, ct);
        if (labels.Count > 0) await WriteLabels(entry.Table, "vocabulary_id", row.Id, labels, ct);
        object?[] args = [row.Id, body.UsageNote?.Trim() ?? row.UsageNote, body.SortOrder ?? row.SortOrder, .. extra.Values];
        var sets = string.Concat(extra.Keys.Select((e, i) => $", {e.Column} = ${4 + i}"));
        await db.Execute($"UPDATE {entry.Table} SET usage_note = $2, sort_order = $3, version = version + 1{sets} WHERE id = $1", args, ct);
        var fresh = await RowByKey(entry, key, ct);
        var freshLabels = await Labels.For(db, entry.Table, [row.Id], ct);
        await auditor.Record(new AuditEntry("vocabulary.updated", SubjectType, row.Id, $"{entry.Name}:{key}", $"Changed {key} on {entry.Name}.",
            Before: before, After: new { labels = labels.Count > 0 ? labels : before.labels, usageNote = fresh.UsageNote, extra = fresh.Extra }), ct);
        return Row(entry, fresh, freshLabels, await Order(ct));
    }

    public async Task<VocabularyRowPage> Reorder(VocabList entry, IReadOnlyList<string> keys, CancellationToken ct)
    {
        if (entry.IsLibrary) throw Deny(Permissions.LibraryVocabManage);
        var rows = await ReadRows(entry, "true", [], ct, forUpdate: true);
        var unknown = keys.Where(k => rows.All(r => r.Key != k)).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"{string.Join(", ", unknown)} is not on '{entry.Name}'.");
        var named = keys.Distinct().ToList();
        var ordered = named.Concat(rows.Select(r => r.Key).Where(k => !named.Contains(k))).ToList();
        for (var position = 0; position < ordered.Count; position++)
        {
            var row = rows.First(r => r.Key == ordered[position]);
            if (row.SortOrder != position)
                await db.Execute($"UPDATE {entry.Table} SET sort_order = $2 WHERE id = $1", [row.Id, position], ct);
        }
        await auditor.Record(new AuditEntry("vocabulary.reordered", SubjectType, null, entry.Name, $"Reordered {entry.Name}.",
            Before: rows.ToDictionary(r => r.Key, r => r.SortOrder), After: ordered.Select((k, i) => (k, i)).ToDictionary(p => p.k, p => p.i)), ct);
        var items = await ToRows(entry, await ReadRows(entry, "v.active", [], ct), await Order(ct), ct);
        return new VocabularyRowPage(items, items.Count);
    }

    public async Task<VocabularyRetired> Retire(VocabList entry, string key, bool confirm, CancellationToken ct)
    {
        var row = await RowByKey(entry, key, ct, forUpdate: true);
        // VOC-04: a list whose values sit inside fixed categories keeps an active value in each.
        if (entry.KindRequired && row.Kind is not null && row.Active && !await db.Scalar<bool>(
                $"SELECT EXISTS (SELECT 1 FROM {entry.Table} WHERE kind = $1 AND active AND id <> $2)", [row.Kind, row.Id], ct))
            throw Problems.Of("category_empty", $"{row.Key} is the last value under {row.Kind} on {entry.Name}: add another there before retiring it.");
        if (row.IsSystem) throw Problems.Of("system_row", $"{row.Key} is a system value: it can be relabelled but not retired.");
        if (entry.TeamOpenWork && row.Active)
        {
            var open = await TeamOpenWork(row.Id, ct);
            if (open.Count > 0)
                throw new ProblemException(409, "open_work", $"{row.Key} still owns {open.Values.Sum()} open records; move them to another owner first.")
                    { Extra = new Dictionary<string, object?> { ["openWork"] = open } };
        }
        if (row.UsageCount > 0 && !confirm)
            throw new ProblemException(409, "in_use", $"{key} is used by {row.UsageCount} records. Retiring keeps them readable and removes it from pickers.")
                { Extra = new Dictionary<string, object?> { ["usageCount"] = row.UsageCount } };
        if (!row.Active) throw Problems.Of("invalid_transition", $"{key} is already retired.");
        await db.Execute($"UPDATE {entry.Table} SET active = false, version = version + 1 WHERE id = $1", [row.Id], ct);
        await auditor.Record(new AuditEntry("vocabulary.retired", SubjectType, row.Id, $"{entry.Name}:{key}", $"Retired {key} from {entry.Name}.",
            Before: new { active = true }, After: new { active = false, usageCount = row.UsageCount }), ct);
        return new VocabularyRetired(key, row.UsageCount, true);
    }

    /// <summary>What a team owns that is still open (TEN-03), per table; tables with none are left out.</summary>
    private async Task<Dictionary<string, int>> TeamOpenWork(Guid teamId, CancellationToken ct)
    {
        var counts = await db.Rows(
            "SELECT 'tenant_obligation', count(*)::int FROM tenant_obligation WHERE owner_team_id = $1 " +
            "UNION ALL SELECT 'tenant_obligation_scope', count(*)::int FROM tenant_obligation_scope WHERE owner_team_id = $1 " +
            "UNION ALL SELECT 'gap', count(*)::int FROM gap g JOIN gap_status s ON s.id = g.status_id WHERE g.owner_team_id = $1 AND s.kind IS DISTINCT FROM 'closed' " +
            "UNION ALL SELECT 'licence', count(*)::int FROM licence WHERE owner_team_id = $1 AND withdrawn_on IS NULL " +
            "UNION ALL SELECT 'internal_item', count(*)::int FROM internal_item WHERE owner_team_id = $1 AND active",
            [teamId], r => (r.GetString(0), r.GetInt32(1)), ct);
        return counts.Where(c => c.Item2 > 0).ToDictionary(c => c.Item1, c => c.Item2);
    }

    public async Task<VocabularyRestored> Restore(VocabList entry, string key, CancellationToken ct)
    {
        var row = await RowByKey(entry, key, ct, forUpdate: true);
        if (row.Active) throw Problems.Of("invalid_transition", $"{key} is not retired.");
        await db.Execute($"UPDATE {entry.Table} SET active = true, version = version + 1 WHERE id = $1", [row.Id], ct);
        await auditor.Record(new AuditEntry("vocabulary.restored", SubjectType, row.Id, $"{entry.Name}:{key}", $"Restored {key} to {entry.Name}.",
            Before: new { active = false }, After: new { active = true }), ct);
        return new VocabularyRestored(key, row.UsageCount, true);
    }

    /// <summary>
    /// Merge re-points duplicates in one audited transaction (VOC-02), previewed first. A
    /// record that already carries the target keeps one link, so `repointed` is never
    /// inflated by the twins a unique constraint drops.
    /// </summary>
    public async Task<VocabularyMerged> Merge(VocabList entry, string key, string into, bool dryRun, CancellationToken ct)
    {
        var rows = await ReadRows(entry, "v.key = ANY($1)", [new[] { key, into }], ct, forUpdate: true);
        var source = rows.FirstOrDefault(r => r.Key == key) ?? throw Problems.NotFound($"'{key}' is not a row of '{entry.Name}'.");
        var target = rows.FirstOrDefault(r => r.Key == into) ?? throw Problems.NotFound($"'{into}' is not a row of '{entry.Name}'.");
        if (source.Id == target.Id) throw Problems.Invalid("into", "same_value", "Choose a different value to merge into.");
        if (source.IsSystem) throw Problems.Of("system_row", $"{key} is a system value: it can be relabelled but not merged away.");
        if (entry.KindRequired && source.Kind != target.Kind)
            throw Problems.Invalid("into", "different_kind", $"{key} is under {source.Kind} and {into} under {target.Kind}: merge only values of the same {entry.KindName}.");
        var moves = new Dictionary<string, (List<Guid> Moved, List<Guid> Dropped)>();
        foreach (var link in entry.LinkList)
        {
            var (moving, twins) = await Split(link, source.Id, target.Id, lockRows: !dryRun, ct);
            if (twins.Count > 0 && !link.DropTwins)
                throw Problems.Of("duplicate_key", $"{twins.Count} {link.Table} rows already exist under the value merged into; rename or retire them first.");
            if (!dryRun) await Move(link, moving, twins, target.Id, ct);
            moves[link.Table] = (moving, twins);
        }
        var repointed = moves.Values.Sum(m => m.Moved.Count);
        if (dryRun) return new VocabularyMerged(key, into, source.UsageCount, repointed, true);
        await db.Execute($"UPDATE {entry.Table} SET active = false, version = version + 1 WHERE id = $1", [source.Id], ct);
        await auditor.Record(new AuditEntry("vocabulary.merged", SubjectType, source.Id, $"{entry.Name}:{key}", $"Merged {key} into {into} on {entry.Name}.",
            Before: new { from = key, usageCount = source.UsageCount, active = true },
            After: new { into, repointed, rows = moves.ToDictionary(m => m.Key, m => new { moved = m.Value.Moved, dropped = m.Value.Dropped }), active = false }), ct);
        return new VocabularyMerged(key, into, source.UsageCount, repointed, false);
    }

    /// <summary>The ids of a link's rows holding the source that move, and of the twins whose unique key the target already holds (nulls compared as equal).</summary>
    private async Task<(List<Guid>, List<Guid>)> Split(Link link, Guid source, Guid target, bool lockRows, CancellationToken ct)
    {
        var live = link.Removable ? " AND removed_at IS NULL" : "";
        var unique = link.UniqueWith.Length == 0 ? "''" : $"jsonb_build_array({string.Join(", ", link.UniqueWith)})::text";
        var taken = (await db.Rows($"SELECT {unique} FROM {link.Table} WHERE {link.Column} = $1{live}", [target], r => r.GetString(0), ct)).ToHashSet();
        var rows = await db.Rows($"SELECT id, {unique} FROM {link.Table} WHERE {link.Column} = $1{live} ORDER BY id{(lockRows ? " FOR UPDATE" : "")}",
            [source], r => (Id: r.GetGuid(0), Unique: r.GetString(1)), ct);
        var twins = link.UniqueWith.Length == 0 ? [] : rows.Where(r => taken.Contains(r.Unique)).Select(r => r.Id).ToList();
        return (rows.Select(r => r.Id).Except(twins).ToList(), twins);
    }

    private async Task Move(Link link, List<Guid> moving, List<Guid> twins, Guid target, CancellationToken ct)
    {
        if (twins.Count > 0 && link.Removable)
            await db.Execute($"UPDATE {link.Table} SET removed_at = $2, removed_by_id = $3 WHERE id = ANY($1)",
                [twins.ToArray(), clock.GetUtcNow().UtcDateTime, caller.UserId], ct);
        else if (twins.Count > 0)
            await db.Execute($"DELETE FROM {link.Table} WHERE id = ANY($1)", [twins.ToArray()], ct);
        if (moving.Count > 0)
            await db.Execute($"UPDATE {link.Table} SET {link.Column} = $2{(link.Versioned ? ", version = version + 1" : "")} WHERE id = ANY($1)",
                [moving.ToArray(), target], ct);
    }

    // --- Suggestions (VOC-03): "create where you use it" for people without vocab.manage ---

    public async Task<VocabularySuggestionRow> Suggest(VocabList entry, VocabularySuggestBody body, CancellationToken ct)
    {
        var labels = await ValidatedLabels(body.Labels, ct);
        var key = Text.KeyFor(labels, body.Key);
        await CheckDuplicate(entry, key, ct);
        await CheckNearDuplicate(entry, labels, false, ct);
        var suggestion = new VocabularySuggestion
        {
            Id = Guid.CreateVersion7(), ListName = entry.Name, Key = key, Labels = JsonSerializer.Serialize(labels),
            UsageNote = (body.UsageNote ?? "").Trim(), CreatedAt = clock.GetUtcNow().UtcDateTime, Status = "pending", SuggestedById = caller.RequireUserId(),
        };
        db.VocabularySuggestions.Add(suggestion);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("vocabulary.suggested", "vocabulary_suggestion", suggestion.Id, $"{entry.Name}:{key}",
            $"Suggested {key} for {entry.Name}.", After: new { list = entry.Name, key, labels }), ct);
        return (await Suggestions(db.VocabularySuggestions.Where(s => s.Id == suggestion.Id), (1, 0), ct)).Items[0];
    }

    public async Task<VocabularySuggestionPage> SuggestionsOf(string listName, (int, int) page, CancellationToken ct)
    {
        Entry(listName);
        var found = await Suggestions(db.VocabularySuggestions.Where(s => s.ListName == listName && s.Status == "pending"), page, ct);
        return new VocabularySuggestionPage(found.Items, found.Total);
    }

    public async Task<VocabularySuggestionRow> Decline(string listName, Guid suggestionId, CancellationToken ct)
    {
        Entry(listName);
        var suggestion = await db.VocabularySuggestions.AsTracking().FirstOrDefaultAsync(s => s.Id == suggestionId && s.ListName == listName, ct)
                         ?? throw Problems.NotFound("That suggestion is not here.");
        if (suggestion.Status != "pending") throw Problems.Of("invalid_transition", "That suggestion has already been answered.");
        suggestion.Status = "declined";
        suggestion.ResolvedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("vocabulary.suggestion_declined", "vocabulary_suggestion", suggestion.Id, $"{listName}:{suggestion.Key}",
            $"Declined the suggestion {suggestion.Key} for {listName}.", Before: new { status = "pending" }, After: new { status = "declined" }), ct);
        return (await Suggestions(db.VocabularySuggestions.Where(s => s.Id == suggestionId), (1, 0), ct)).Items[0];
    }

    private static async Task<Page<VocabularySuggestionRow>> Suggestions(IQueryable<VocabularySuggestion> query, (int, int) page, CancellationToken ct)
    {
        var found = await query.OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.ListName, s.Key, s.Labels, s.UsageNote, s.SuggestedById, Name = s.SuggestedBy.Name, s.Status, s.CreatedAt })
            .ToPage(page, ct);
        return new Page<VocabularySuggestionRow>(found.Items.Select(s => new VocabularySuggestionRow(s.Id, s.ListName, s.Key,
            JsonElement.Parse(s.Labels), s.UsageNote, new NamedRef(s.SuggestedById, s.Name), s.Status, s.CreatedAt)).ToList(), found.Total);
    }
}
