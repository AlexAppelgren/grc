using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Feedback;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Taxonomy;

internal sealed record ScopeItemInfo(
    Guid? Id, string Key, string Name, string Description, string OfficialReference, string SourceUrl, string Status, DateTime CreatedAt,
    Guid JurisdictionId, string JurisdictionKey, string? JurisdictionKind, bool JurisdictionActive, TermInfo Regime);

internal sealed record EntityLine(Guid UnitId, string UnitName, bool UnitActive, TermInfo Term);

internal sealed record RequestChanges(
    List<TermInfo> Adds, List<TermInfo> Removes, List<ScopeItemInfo> ItemAdds, List<ScopeItemInfo> ItemRemoves,
    List<EntityLine> Excludes, List<EntityLine> Includes);

/// <summary>
/// The regulatory scope (FP-01 to FP-05): the terms that decide what the organisation sees,
/// changed only by a request a second person approves with a fresh step-up (FP-02, four eyes;
/// D-125: the organisation's only holder of `footprint.approve` may approve their own request
/// while FOOTPRINT_SOLE_APPROVER_ALLOWED is on, marked `sole_approver`). Every term switched
/// writes a footprint_history row and an audit event in the approval's transaction.
/// </summary>
internal sealed class FootprintLogic(AppDb db, Caller caller, Auditor auditor, TaxonomySettings settings, TimeProvider clock)
{
    private const string SubjectType = "footprint";
    private const string RequestSubjectType = "footprint_change_request";
    private const int ScopeItemKeyMaxChars = 80;
    private const int NoteMaxChars = 2000;
    private static readonly string[] EntityScopeDimensions = ["regime", "service_type", "licensed_activity"];
    private static readonly string[] PrivateSuffixes = [".localhost", ".local", ".internal", ".home.arpa", ".lan", ".invalid", ".test", ".example"];

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private Task<List<string>> Order(CancellationToken ct) => Reading.LanguageOrder(db, caller, ct);

    // --- Reading ---

    public async Task<FootprintView> View(CancellationToken ct)
    {
        var order = await Order(ct);
        var dimensions = await db.TermDimensions.Where(d => d.Active).OrderBy(d => d.SortOrder).ThenBy(d => d.Key)
            .Select(d => new { d.Id, d.Key, d.Kind, d.RestrictsFootprint, Terms = d.TaxonomyTerms.Count(t => t.Active) }).ToListAsync(ct);
        var dimensionLabels = await Labels.For(db, "term_dimension", dimensions.Select(d => d.Id), ct);
        var selected = (await Terms.Infos(db.TaxonomyTerms.Where(t => db.FootprintTerms.Any(f => f.TermId == t.Id))).ToListAsync(ct)).InPickerOrder().ToList();
        var termLabels = await Labels.For(db, "taxonomy_term", selected.Select(t => t.Id), ct, owner: "term_id");
        var view = dimensions.Select(d =>
        {
            var terms = selected.Where(t => t.Dimension == d.Key)
                .Select(t => new VocabRef(t.Key, null, Reading.LabelOf(termLabels.Texts(t.Id), order, null, t.Key))).ToList();
            return new FootprintDimension(new VocabRef(d.Key, d.Kind, Reading.LabelOf(dimensionLabels.Texts(d.Id), order, null, d.Key)),
                d.RestrictsFootprint || d.Kind == "opt_in", terms, d.Terms > 0 && terms.Count == d.Terms);
        }).ToList();
        var pending = await db.FootprintChangeRequests.Where(r => r.Status == "pending").OrderBy(r => r.RequestedAt).ThenBy(r => r.Id).FirstOrDefaultAsync(ct);
        var items = await ScopeItems(db.ScopeItems.Where(s => s.Status == "in_scope").OrderBy(s => s.CreatedAt).ThenBy(s => s.Id), ct);
        return new FootprintView(view, pending is null ? null : (await RequestRows([pending], order, ct))[0], await Markets(order, ct), await ScopeItemRows(items, order, ct));
    }

    public async Task<FootprintRequestPage> Requests((int Limit, int Offset) page, CancellationToken ct)
    {
        var requests = await db.FootprintChangeRequests.OrderByDescending(r => r.RequestedAt).ThenBy(r => r.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var rows = await RequestRows(requests, await Order(ct), ct);
        return new FootprintRequestPage(rows, await db.FootprintChangeRequests.CountAsync(ct), await SoleApprover(caller.RequireUserId(), ct));
    }

    private static IQueryable<ScopeItemInfo> ScopeItemInfos(IQueryable<ScopeItem> query) => query.Select(s => new ScopeItemInfo(
        s.Id, s.Key, s.Name, s.Description, s.OfficialReference, s.SourceUrl, s.Status, s.CreatedAt, s.JurisdictionId, s.Jurisdiction.Key,
        s.Jurisdiction.Kind, s.Jurisdiction.Active, new TermInfo(s.RegimeTerm.Id, s.RegimeTerm.Key, s.RegimeTerm.Dimension.Key,
            s.RegimeTerm.Dimension.SortOrder, s.RegimeTerm.SortOrder, s.RegimeTerm.Active, s.RegimeTerm.Dimension.Active, s.RegimeTerm.JurisdictionId)));

    private static Task<List<ScopeItemInfo>> ScopeItems(IQueryable<ScopeItem> query, CancellationToken ct) => ScopeItemInfos(query).ToListAsync(ct);

    private async Task<List<ScopeItemRow>> ScopeItemRows(IReadOnlyList<ScopeItemInfo> items, IReadOnlyList<string> order, CancellationToken ct)
    {
        var labels = await Labels.For(db, "jurisdiction", items.Select(i => i.JurisdictionId), ct);
        var regimes = await Terms.Refs(db, items.Select(i => i.Regime).ToList(), order, ct);
        return items.Select((item, i) => new ScopeItemRow(item.Id, item.Key, item.Name, item.Description,
            new VocabRef(item.JurisdictionKey, item.JurisdictionKind, Reading.LabelOf(labels.Texts(item.JurisdictionId), order, labels.Original(item.JurisdictionId), item.JurisdictionKey)),
            regimes[i], item.OfficialReference, item.SourceUrl, item.Status, item.Status == "in_scope" ? "waiting_for_agent" : null)).ToList();
    }

    private async Task<RequestChanges> ChangesOf(Guid requestId, CancellationToken ct)
    {
        var adds = await Terms.Infos(db.TaxonomyTerms.Where(t => db.FootprintChangeAdds.Any(a => a.RequestId == requestId && a.TermId == t.Id))).ToListAsync(ct);
        var removes = await Terms.Infos(db.TaxonomyTerms.Where(t => db.FootprintChangeRemoves.Any(a => a.RequestId == requestId && a.TermId == t.Id))).ToListAsync(ct);
        var links = await db.FootprintChangeScopeItems.Where(l => l.RequestId == requestId).OrderBy(l => l.CreatedAt).ThenBy(l => l.Id)
            .Select(l => new { l.Action, l.ScopeItemId }).ToListAsync(ct);
        var ids = links.Select(l => l.ScopeItemId).ToList();
        var items = await ScopeItems(db.ScopeItems.Where(s => ids.Contains(s.Id)), ct);
        var entity = await db.FootprintChangeEntityTerms.Where(l => l.RequestId == requestId).Select(l => new
        {
            l.Action, Line = new EntityLine(l.OrgUnitId, l.OrgUnit.Name, l.OrgUnit.Active, new TermInfo(l.Term.Id, l.Term.Key, l.Term.Dimension.Key,
                l.Term.Dimension.SortOrder, l.Term.SortOrder, l.Term.Active, l.Term.Dimension.Active, l.Term.JurisdictionId)),
        }).ToListAsync(ct);
        var entityOrdered = entity.OrderBy(e => e.Line.UnitName, StringComparer.Ordinal).ThenBy(e => e.Line.Term.DimensionOrder)
            .ThenBy(e => e.Line.Term.SortOrder).ThenBy(e => e.Line.Term.Key, StringComparer.Ordinal).ToList();
        List<ScopeItemInfo> Items(string action) => links.Where(l => l.Action == action).Select(l => items.First(i => i.Id == l.ScopeItemId)).ToList();
        return new RequestChanges(adds.InPickerOrder().ToList(), removes.InPickerOrder().ToList(), Items("added"), Items("removed"),
            entityOrdered.Where(e => e.Action == "removed").Select(e => e.Line).ToList(), entityOrdered.Where(e => e.Action == "added").Select(e => e.Line).ToList());
    }

    private async Task<List<FootprintRequestRow>> RequestRows(IReadOnlyList<FootprintChangeRequest> requests, IReadOnlyList<string> order, CancellationToken ct)
    {
        var people = requests.SelectMany(r => new[] { r.RequestedById, r.DecidedById ?? Guid.Empty }).Distinct().ToList();
        var names = await db.AppUsers.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        NamedRef? Person(Guid? id) => id is Guid value && names.TryGetValue(value, out var name) ? new NamedRef(value, name) : null;
        var rows = new List<FootprintRequestRow>();
        foreach (var request in requests)
        {
            var changes = await ChangesOf(request.Id, ct);
            // A waiting request is counted again on every read; a decided one keeps what it counted at the decision.
            var preview = request.Status == "pending"
                ? await Preview(changes.Adds, changes.Removes, ct)
                : JsonSerializer.Deserialize<FootprintPreview>(request.Preview, JsonOptions.Api) ?? EmptyPreview;
            rows.Add(new FootprintRequestRow(request.Id, request.Status, Person(request.RequestedById), request.RequestedAt,
                await Terms.Refs(db, changes.Adds, order, ct), await Terms.Refs(db, changes.Removes, order, ct),
                await ScopeItemRows(changes.ItemAdds, order, ct), await ScopeItemRows(changes.ItemRemoves, order, ct),
                await EntityRefs(changes.Excludes, order, ct), await EntityRefs(changes.Includes, order, ct), preview,
                Person(request.DecidedById), request.DecidedAt, request.DecisionNote, request.Version));
        }
        return rows;
    }

    private static readonly FootprintPreview EmptyPreview = new(new FootprintPreviewCount(0, 0, false), new FootprintPreviewCount(0, 0, false));

    private async Task<List<FootprintEntityTermRef>> EntityRefs(IReadOnlyList<EntityLine> lines, IReadOnlyList<string> order, CancellationToken ct)
    {
        var refs = await Terms.Refs(db, lines.Select(l => l.Term).ToList(), order, ct);
        return lines.Select((l, i) => new FootprintEntityTermRef(new NamedRef(l.UnitId, l.UnitName), refs[i])).ToList();
    }

    // --- The matching rule and the preview (FP-01, AC-FP1) ---

    internal async Task<Dictionary<string, HashSet<string>>> Footprint(CancellationToken ct)
    {
        var rows = await db.Rows("SELECT d.key, t.key FROM footprint_term f JOIN taxonomy_term t ON t.id = f.term_id JOIN term_dimension d ON d.id = t.dimension_id",
            [], r => (r.GetString(0), r.GetString(1)), ct);
        return rows.GroupBy(r => r.Item1).ToDictionary(g => g.Key, g => g.Select(r => r.Item2).ToHashSet());
    }

    /// <summary>The dimensions that narrow what is seen: those flagged `restricts_footprint`, and every opt-in one whatever its flag says.</summary>
    internal async Task<(HashSet<string> All, HashSet<string> OptIn)> Restricting(CancellationToken ct)
    {
        var rows = await db.TermDimensions.Where(d => d.Active && (d.RestrictsFootprint || d.Kind == "opt_in")).Select(d => new { d.Key, d.Kind }).ToListAsync(ct);
        return (rows.Select(r => r.Key).ToHashSet(), rows.Where(r => r.Kind == "opt_in").Select(r => r.Key).ToHashSet());
    }

    /// <summary>
    /// FP-01: for every restricting dimension a record carries terms in, at least one is in the
    /// footprint. An empty footprint dimension does not restrict, except an opt-in one, which
    /// matches only what it names. The SQL function `taxonomy_in_footprint` is the same rule.
    /// </summary>
    internal static bool InFootprint(IReadOnlyDictionary<string, HashSet<string>> record, IReadOnlyDictionary<string, HashSet<string>> footprint,
        (HashSet<string> All, HashSet<string> OptIn) restricting)
    {
        foreach (var (dimension, keys) in record)
        {
            if (!restricting.All.Contains(dimension) || keys.Count == 0) continue;
            if (!footprint.TryGetValue(dimension, out var have) || have.Count == 0)
            {
                if (restricting.OptIn.Contains(dimension)) return false;
                continue;
            }
            if (!keys.Overlaps(have)) return false;
        }
        return true;
    }

    // An obligation's scope: its own terms plus its instrument's regime and the terms mirroring
    // every jurisdiction its rules reach (its own, and those whose parent it is; FP-04, D-28).
    private const string ObligationScopes =
        "SELECT ot.obligation_id, d.key, t.key FROM obligation_term ot JOIN taxonomy_term t ON t.id = ot.term_id JOIN term_dimension d ON d.id = t.dimension_id " +
        "UNION SELECT o.id, d.key, t.key FROM obligation o JOIN instrument i ON i.id = o.instrument_id " +
        "JOIN taxonomy_term t ON t.id = i.regime_id OR (t.jurisdiction_id IS NOT NULL AND (t.jurisdiction_id = i.jurisdiction_id " +
        "OR t.jurisdiction_id IN (SELECT j.id FROM jurisdiction j WHERE j.parent_id = i.jurisdiction_id))) JOIN term_dimension d ON d.id = t.dimension_id";

    // An open case's scope: its change's terms and the jurisdictions its authority reaches.
    private const string OpenCaseScopes =
        "SELECT k.id, d.key, t.key FROM change_case k JOIN change_term ct ON ct.change_id = k.change_id JOIN taxonomy_term t ON t.id = ct.term_id " +
        "JOIN term_dimension d ON d.id = t.dimension_id WHERE k.status NOT IN ('closed', 'dismissed') " +
        "UNION SELECT k.id, d.key, t.key FROM change_case k JOIN regulatory_change c ON c.id = k.change_id JOIN authority a ON a.id = c.authority_id " +
        "JOIN taxonomy_term t ON t.jurisdiction_id IS NOT NULL AND (t.jurisdiction_id = a.jurisdiction_id " +
        "OR t.jurisdiction_id IN (SELECT j.id FROM jurisdiction j WHERE j.parent_id = a.jurisdiction_id)) " +
        "JOIN term_dimension d ON d.id = t.dimension_id WHERE k.status NOT IN ('closed', 'dismissed')";

    /// <summary>How many obligations and open cases a change hides and reveals (AC-FP1), counted with the rule in <see cref="InFootprint"/>.</summary>
    internal async Task<FootprintPreview> Preview(IReadOnlyList<TermInfo> adds, IReadOnlyList<TermInfo> removes, CancellationToken ct)
    {
        var now = await Footprint(ct);
        var after = now.ToDictionary(p => p.Key, p => p.Value.ToHashSet());
        foreach (var term in adds)
        {
            if (!after.TryGetValue(term.Dimension, out var keys)) after[term.Dimension] = keys = [];
            keys.Add(term.Key);
        }
        foreach (var term in removes) after.GetValueOrDefault(term.Dimension)?.Remove(term.Key);
        var restricting = await Restricting(ct);
        async Task<FootprintPreviewCount> Count(string sql)
        {
            var rows = await db.Rows(sql, [], r => (Id: r.GetGuid(0), Dimension: r.GetString(1), Key: r.GetString(2)), ct);
            int hidden = 0, revealed = 0;
            foreach (var record in rows.GroupBy(r => r.Id))
            {
                var scope = record.GroupBy(r => r.Dimension).ToDictionary(g => g.Key, g => g.Select(r => r.Key).ToHashSet());
                var was = InFootprint(scope, now, restricting);
                var will = InFootprint(scope, after, restricting);
                if (was && !will) hidden++;
                else if (will && !was) revealed++;
            }
            return new FootprintPreviewCount(hidden, revealed, true);
        }
        return new FootprintPreview(await Count(ObligationScopes), await Count(OpenCaseScopes));
    }

    // --- Asking for a change ---

    public async Task<object> Create(FootprintRequestBody body, bool dryRun, CancellationToken ct)
    {
        var order = await Order(ct);
        var maxTerms = settings.FootprintChangeMaxTerms;
        var maxEntity = settings.FootprintEntityChangeMax;
        Cap("adds", body.Adds?.Count, maxTerms);
        Cap("removes", body.Removes?.Count, maxTerms);
        Cap("scopeItemAdds", body.ScopeItemAdds?.Count, maxTerms);
        Cap("scopeItemRemoves", body.ScopeItemRemoves?.Count, maxTerms);
        Cap("entityExclusions", body.EntityExclusions?.Count, maxEntity);
        Cap("entityInclusions", body.EntityInclusions?.Count, maxEntity);
        var adds = new List<TermInfo>();
        foreach (var s in body.Adds ?? []) adds.Add(await Terms.TermByRef(db, s.Dimension, s.Key, ct));
        var removes = new List<TermInfo>();
        foreach (var s in body.Removes ?? []) removes.Add(await Terms.TermByRef(db, s.Dimension, s.Key, ct));
        var itemAdds = await ScopeItemDrafts(body.ScopeItemAdds ?? [], ct);
        var itemRemoves = await ScopeItemsInScope(body.ScopeItemRemoves ?? [], ct);
        var excludes = await EntityLines(body.EntityExclusions ?? [], exclude: true, ct);
        var includes = await EntityLines(body.EntityInclusions ?? [], exclude: false, ct);
        if (adds.Count + removes.Count + itemAdds.Count + itemRemoves.Count + excludes.Count + includes.Count == 0)
            throw Problems.Invalid("adds", "required", "Choose at least one term, scope item or company line to change.");
        if (adds.DistinctBy(t => t.Id).Count() < adds.Count || removes.DistinctBy(t => t.Id).Count() < removes.Count)
            throw Problems.Invalid("adds", "duplicate", "Name each term once in a change.");
        if (adds.Any(a => removes.Any(r => r.Id == a.Id)))
            throw Problems.Invalid("adds", "conflict", "A term cannot be added and removed in the same change.");
        var preview = await Preview(adds, removes, ct);
        if (dryRun)
            return new FootprintDryRun(await Terms.Refs(db, adds, order, ct), await Terms.Refs(db, removes, order, ct), await ScopeItemRows(itemAdds, order, ct),
                await ScopeItemRows(itemRemoves, order, ct), await EntityRefs(excludes, order, ct), await EntityRefs(includes, order, ct), preview, true);

        var userId = caller.RequireUserId();
        // One waiting request at a time (FP-S6): the partial unique index decides between two at once.
        if (await db.FootprintChangeRequests.AnyAsync(r => r.Status == "pending", ct)) throw RequestPending();
        var request = new FootprintChangeRequest
        {
            Id = Guid.CreateVersion7(), RequestedAt = Now, Preview = JsonSerializer.Serialize(preview, JsonOptions.Api), Status = "pending",
            DecisionNote = "", SoleApprover = false, Version = 1, RequestedById = userId, RequesterSoleApprover = await SoleApprover(userId, ct),
        };
        db.FootprintChangeRequests.Add(request);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { ConstraintName: "footprint_change_request_one_pending" })
        {
            throw RequestPending();
        }
        foreach (var term in adds) db.FootprintChangeAdds.Add(new FootprintChangeAdd { Id = Guid.CreateVersion7(), CreatedAt = Now, RequestId = request.Id, TermId = term.Id });
        foreach (var term in removes) db.FootprintChangeRemoves.Add(new FootprintChangeRemove { Id = Guid.CreateVersion7(), CreatedAt = Now, RequestId = request.Id, TermId = term.Id });
        var saved = new List<ScopeItemInfo>();
        foreach (var item in itemAdds)
        {
            var id = Guid.CreateVersion7();
            db.ScopeItems.Add(new ScopeItem
            {
                Id = id, Key = item.Key, Name = item.Name, Description = item.Description, OfficialReference = item.OfficialReference, SourceUrl = item.SourceUrl,
                Status = "requested", CreatedAt = Now, RegimeTermId = item.Regime.Id, JurisdictionId = item.JurisdictionId,
            });
            db.FootprintChangeScopeItems.Add(new FootprintChangeScopeItem { Id = Guid.CreateVersion7(), Action = "added", CreatedAt = Now, RequestId = request.Id, ScopeItemId = id });
            saved.Add(item with { Id = id, Status = "requested" });
        }
        foreach (var item in itemRemoves)
            db.FootprintChangeScopeItems.Add(new FootprintChangeScopeItem { Id = Guid.CreateVersion7(), Action = "removed", CreatedAt = Now, RequestId = request.Id, ScopeItemId = item.Id!.Value });
        foreach (var (lines, action) in new[] { (excludes, "removed"), (includes, "added") })
            foreach (var line in lines)
                db.FootprintChangeEntityTerms.Add(new FootprintChangeEntityTerm { Id = Guid.CreateVersion7(), Action = action, CreatedAt = Now, RequestId = request.Id, OrgUnitId = line.UnitId, TermId = line.Term.Id });
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("footprint.change_requested", RequestSubjectType, request.Id,
            $"{adds.Count + itemAdds.Count} added, {removes.Count + itemRemoves.Count} removed", "Requested a regulatory scope change.",
            After: new
            {
                adds = adds.Select(t => $"{t.Dimension}:{t.Key}").ToList(),
                removes = removes.Select(t => $"{t.Dimension}:{t.Key}").ToList(),
                scopeItemAdds = saved.Select(i => ItemState(i, null)).ToList(),
                scopeItemRemoves = itemRemoves.Select(i => ItemState(i, null)).ToList(),
                entityExclusions = excludes.Select(l => EntityState(l, null)).ToList(),
                entityInclusions = includes.Select(l => EntityState(l, null)).ToList(),
            }), ct);
        return (await RequestRows([request], order, ct))[0];
    }

    private static ProblemException RequestPending() => Problems.Of("request_pending", "A regulatory scope change is already waiting for a decision.");

    private static void Cap(string field, int? count, int max)
    {
        if (count > max) throw Problems.Invalid(field, "too_many", $"{field}: at most {max} lines in one change.");
    }

    /// <summary>
    /// D-125: the organisation's only active member holding `footprint.approve` may approve
    /// their own request while FOOTPRINT_SOLE_APPROVER_ALLOWED is on.
    /// </summary>
    internal async Task<bool> SoleApprover(Guid userId, CancellationToken ct)
    {
        if (!settings.FootprintSoleApproverAllowed) return false;
        var holders = await db.Rows(
            "SELECT DISTINCT m.user_id FROM membership m JOIN membership_role mr ON mr.membership_id = m.id JOIN tenant_role r ON r.id = mr.role_id " +
            "WHERE m.deactivated_at IS NULL AND $1 = ANY(r.permissions)", [Permissions.FootprintApprove], r => r.GetGuid(0), ct);
        return holders.Count == 1 && holders[0] == userId;
    }

    private async Task<List<ScopeItemInfo>> ScopeItemDrafts(IReadOnlyList<ScopeItemInput> inputs, CancellationToken ct)
    {
        var drafts = new List<ScopeItemInfo>();
        var taken = (await db.ScopeItems.Select(s => s.Key).ToListAsync(ct)).ToHashSet();
        foreach (var input in inputs)
        {
            var name = (input.Name ?? "").Trim();
            if (name.Length is 0 or > 200) throw Problems.Invalid("scopeItemAdds.name", "length", "Give the scope item a name of 1 to 200 characters.");
            if ((input.OfficialReference ?? "").Length > 200) throw Problems.Invalid("scopeItemAdds.officialReference", "length", "Keep the official reference to 200 characters.");
            if (!IsPublicHttps(input.SourceUrl ?? "")) throw Problems.Of("source_not_public", "sourceUrl: give the address of a public https page.");
            var description = input.Description ?? "";
            if (description.Length > settings.ScopeItemDescriptionMaxChars)
                throw Problems.Of("description_too_long", $"Keep the description to {settings.ScopeItemDescriptionMaxChars} characters.");
            var slug = Text.Slug(name);
            var keyBase = (slug.Length > ScopeItemKeyMaxChars ? slug[..ScopeItemKeyMaxChars] : slug).TrimEnd('_');
            if (keyBase.Length == 0) keyBase = "scope_item";
            var (key, number) = (keyBase, 1);
            while (taken.Contains(key))
            {
                var suffix = $"_{++number}";
                key = keyBase[..Math.Min(keyBase.Length, ScopeItemKeyMaxChars - suffix.Length)].TrimEnd('_') + suffix;
            }
            taken.Add(key);
            var jurisdiction = await db.Jurisdictions.Where(j => j.Key == input.Jurisdiction && j.Active).Select(j => new { j.Id, j.Key, j.Kind }).FirstOrDefaultAsync(ct);
            if (jurisdiction is null)
            {
                var valid = await db.Jurisdictions.Where(j => j.Active).OrderBy(j => j.SortOrder).ThenBy(j => j.Key).Select(j => j.Key).ToListAsync(ct);
                throw Problems.Of("unknown_key", $"'{input.Jurisdiction}' is not an active jurisdiction. Valid keys: {string.Join(", ", valid)}.");
            }
            var regime = await Terms.TermByRef(db, "regime", input.RegimeTerm, ct);
            drafts.Add(new ScopeItemInfo(null, key, name, description, input.OfficialReference ?? "", input.SourceUrl!, "requested", Now,
                jurisdiction.Id, jurisdiction.Key, jurisdiction.Kind, true, regime));
        }
        return drafts;
    }

    /// <summary>A scope item's source is an https page on a public host (OWN-01, D-91): no credentials, no other port, no private address or name.</summary>
    internal static bool IsPublicHttps(string value)
    {
        if (value.Length > 2000 || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        if (uri.UserInfo.Length > 0 || uri.Port != 443) return false;
        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant().Trim('[', ']');
        if (IPAddress.TryParse(host, out var address)) return IsGlobal(address);
        return host != "localhost" && host.Contains('.', StringComparison.Ordinal) && !PrivateSuffixes.Any(s => host.EndsWith(s, StringComparison.Ordinal));
    }

    private static bool IsGlobal(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return false;
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal || address.Equals(IPAddress.IPv6Any) || address.IsIPv4MappedToIPv6);
        var b = address.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] >= 224 || (b[0] == 169 && b[1] == 254) || (b[0] == 172 && b[1] is >= 16 and <= 31)
                 || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && b[1] is >= 64 and <= 127) || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)
                 || (b[0] == 198 && b[1] is 18 or 19) || (b[0] == 198 && b[1] == 51 && b[2] == 100) || (b[0] == 203 && b[1] == 0 && b[2] == 113));
    }

    private async Task<List<ScopeItemInfo>> ScopeItemsInScope(IReadOnlyList<string> keys, CancellationToken ct)
    {
        if (keys.Distinct().Count() < keys.Count) throw Problems.Invalid("scopeItemRemoves", "duplicate", "Name each scope item once in a change.");
        var found = await ScopeItems(db.ScopeItems.Where(s => keys.Contains(s.Key) && s.Status == "in_scope"), ct);
        var missing = keys.FirstOrDefault(k => found.All(f => f.Key != k));
        if (missing is not null)
        {
            var valid = await db.ScopeItems.Where(s => s.Status == "in_scope").OrderBy(s => s.Key).Select(s => s.Key).ToListAsync(ct);
            throw Problems.Of("unknown_key", $"'{missing}' is not a scope item in the regulatory scope. Valid keys: {(valid.Count > 0 ? string.Join(", ", valid) : "none")}.");
        }
        return keys.Select(k => found.First(f => f.Key == k)).ToList();
    }

    /// <summary>A legal entity's own scope narrows the regime, service type and licensed activity dimensions only (FP-05).</summary>
    private async Task<List<EntityLine>> EntityLines(IReadOnlyList<FootprintEntityTermSelector> selectors, bool exclude, CancellationToken ct)
    {
        if (selectors.Count == 0) return [];
        var unitIds = selectors.Select(s => s.OrgUnitId).Distinct().ToList();
        var units = await db.OrgUnits.Where(u => unitIds.Contains(u.Id) && u.Kind == "legal_entity" && u.Active)
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var outside = (await db.EntityScopeExclusions.Where(e => unitIds.Contains(e.OrgUnitId)).Select(e => new { e.OrgUnitId, e.TermId }).ToListAsync(ct))
            .Select(e => (e.OrgUnitId, e.TermId)).ToHashSet();
        var found = new List<EntityLine>();
        foreach (var line in selectors)
        {
            if (!units.TryGetValue(line.OrgUnitId, out var name))
                throw Problems.Of("not_a_legal_entity", "orgUnitId: name an active legal entity of this organisation.");
            if (!EntityScopeDimensions.Contains(line.Dimension))
                throw Problems.Of("dimension_not_narrowable",
                    $"'{line.Dimension}' is not a dimension a company's own scope narrows. Valid dimensions: {string.Join(", ", EntityScopeDimensions)}.");
            var term = await Terms.TermByRef(db, line.Dimension, line.Key, ct);
            if (outside.Contains((line.OrgUnitId, term.Id)) == exclude)
                throw Problems.Invalid("orgUnitId", "state", $"{line.Dimension}:{line.Key} is {(exclude ? "already outside" : "not outside")} {name}'s own scope.");
            found.Add(new EntityLine(line.OrgUnitId, name, true, term));
        }
        if (found.Select(l => (l.UnitId, l.Term.Id)).Distinct().Count() < found.Count)
            throw Problems.Invalid("orgUnitId", "duplicate", "Name each company line once in a change.");
        return found;
    }

    // --- Deciding ---

    private async Task<FootprintChangeRequest> Decidable(Guid requestId, int? expectedVersion, CancellationToken ct)
    {
        // Locked before it is read, so a second decision reads what the first committed.
        await db.Execute("SELECT 1 FROM footprint_change_request WHERE id = $1 FOR UPDATE", [requestId], ct);
        var request = await db.FootprintChangeRequests.AsTracking().FirstOrDefaultAsync(r => r.Id == requestId, ct)
                      ?? throw Problems.NotFound("That regulatory scope change is not here.");
        if (request.Status != "pending") throw Problems.Of("invalid_transition", "This regulatory scope change has already been decided.");
        if (expectedVersion is int expected) IfMatch.Check(expected, request.Version);
        return request;
    }

    public async Task<FootprintRequestRow> Approve(Guid requestId, int? expectedVersion, FootprintDecisionBody body, Guid stepUpEventId, CancellationToken ct)
    {
        var note = Note(body);
        var request = await Decidable(requestId, expectedVersion, ct);
        var userId = caller.RequireUserId();
        if (request.RequestedById == userId)
        {
            if (!(request.RequesterSoleApprover && await SoleApprover(userId, ct)))
                throw Problems.Of("four_eyes_violation", "A regulatory scope change is approved by someone other than the person who asked for it.");
            request.SoleApprover = true;
        }
        var changes = await ChangesOf(request.Id, ct);
        if (changes.Adds.Any(t => !t.Active || !t.DimensionActive)
            || changes.ItemAdds.Any(i => !i.JurisdictionActive || !i.Regime.Active)
            || changes.Excludes.Concat(changes.Includes).Any(l => !l.UnitActive || !l.Term.Active))
            throw Problems.Of("stale_write", "A term in this change was retired after it was asked for. Reject the change so it can be asked for again.");
        var counted = await Preview(changes.Adds, changes.Removes, ct);

        foreach (var term in changes.Adds)
        {
            if (await db.FootprintTerms.AnyAsync(f => f.TermId == term.Id, ct)) continue;
            var row = new FootprintTerm { Id = Guid.CreateVersion7(), AddedAt = Now, TermId = term.Id, AddedById = userId };
            db.FootprintTerms.Add(row);
            History(term.Id, null, null, "added", request.Id, stepUpEventId);
            await db.SaveChangesAsync(ct);
            await auditor.Record(new AuditEntry("footprint.term_added", SubjectType, row.Id, $"{term.Dimension}:{term.Key}",
                $"Added {term.Dimension}:{term.Key} to the regulatory scope.", After: TermState(term, request.Id), StepUpEventId: stepUpEventId), ct);
        }
        foreach (var term in changes.Removes)
        {
            var row = await db.FootprintTerms.AsTracking().FirstOrDefaultAsync(f => f.TermId == term.Id, ct);
            if (row is null) continue;
            db.FootprintTerms.Remove(row);
            History(term.Id, null, null, "removed", request.Id, stepUpEventId);
            await db.SaveChangesAsync(ct);
            await auditor.Record(new AuditEntry("footprint.term_removed", SubjectType, row.Id, $"{term.Dimension}:{term.Key}",
                $"Removed {term.Dimension}:{term.Key} from the regulatory scope.", Before: TermState(term, request.Id), StepUpEventId: stepUpEventId), ct);
        }
        foreach (var (items, added) in new[] { (changes.ItemAdds, true), (changes.ItemRemoves, false) })
        {
            foreach (var item in items)
            {
                await db.ScopeItems.Where(s => s.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, added ? "in_scope" : "removed"), ct);
                History(null, item.Id, null, added ? "added" : "removed", request.Id, stepUpEventId);
                await db.SaveChangesAsync(ct);
                var state = ItemState(item, request.Id);
                await auditor.Record(new AuditEntry($"scope_item.{(added ? "added" : "removed")}", "scope_item", item.Id, item.Key,
                    $"{(added ? "Added" : "Removed")} scope item {item.Key} {(added ? "to" : "from")} the regulatory scope.",
                    Before: added ? null : state, After: added ? state : null, Payload: state, StepUpEventId: stepUpEventId), ct);
            }
        }
        foreach (var (lines, excluded) in new[] { (changes.Excludes, true), (changes.Includes, false) })
        {
            foreach (var line in lines)
            {
                var held = await db.EntityScopeExclusions.AsTracking().FirstOrDefaultAsync(e => e.OrgUnitId == line.UnitId && e.TermId == line.Term.Id, ct);
                if (excluded == (held is not null)) continue;
                if (excluded)
                    db.EntityScopeExclusions.Add(new EntityScopeExclusion { Id = Guid.CreateVersion7(), AddedAt = Now, RequestId = request.Id, TermId = line.Term.Id, AddedById = userId, OrgUnitId = line.UnitId });
                else
                    db.EntityScopeExclusions.Remove(held!);
                History(line.Term.Id, null, line.UnitId, excluded ? "removed" : "added", request.Id, stepUpEventId);
                await db.SaveChangesAsync(ct);
                var state = EntityState(line, request.Id);
                await auditor.Record(new AuditEntry($"footprint.entity_term_{(excluded ? "excluded" : "included")}", "org_unit", line.UnitId, line.UnitName,
                    $"{(excluded ? "Took" : "Put")} {line.Term.Dimension}:{line.Term.Key} {(excluded ? "out of" : "back into")} {line.UnitName}'s own scope.",
                    Before: excluded ? state : null, After: excluded ? null : state, StepUpEventId: stepUpEventId), ct);
            }
        }
        return await Decide(request, userId, note, "approved", "footprint.change_approved", stepUpEventId, counted, ct);
    }

    public async Task<FootprintRequestRow> Reject(Guid requestId, int? expectedVersion, FootprintDecisionBody body, CancellationToken ct)
    {
        var note = Note(body);
        var request = await Decidable(requestId, expectedVersion, ct);
        var userId = caller.RequireUserId();
        if (request.RequestedById == userId)
            throw Problems.Of("four_eyes_violation", "A regulatory scope change is decided by someone other than the person who asked for it.");
        var changes = await ChangesOf(request.Id, ct);
        return await Decide(request, userId, note, "rejected", "footprint.change_rejected", null, await Preview(changes.Adds, changes.Removes, ct), ct);
    }

    /// <summary>Only the person who asked withdraws a request; anyone else is refused as lacking `footprint.request` for it.</summary>
    public async Task<FootprintRequestRow> Withdraw(Guid requestId, int? expectedVersion, CancellationToken ct)
    {
        var requestedBy = await db.FootprintChangeRequests.Where(r => r.Id == requestId).Select(r => (Guid?)r.RequestedById).FirstOrDefaultAsync(ct)
                          ?? throw Problems.NotFound("That regulatory scope change is not here.");
        if (requestedBy != caller.RequireUserId()) throw VocabularyLogic.Deny(Permissions.FootprintRequest);
        var request = await Decidable(requestId, expectedVersion, ct);
        var changes = await ChangesOf(request.Id, ct);
        return await Decide(request, null, "", "withdrawn", "footprint.change_withdrawn", null, await Preview(changes.Adds, changes.Removes, ct), ct);
    }

    private static string Note(FootprintDecisionBody? body)
    {
        var note = body?.Note ?? "";
        return note.Length > NoteMaxChars ? throw Problems.Invalid("note", "too_long", $"Keep the note to {NoteMaxChars} characters.") : note;
    }

    private async Task<FootprintRequestRow> Decide(FootprintChangeRequest request, Guid? decider, string note, string status, string action,
        Guid? stepUpEventId, FootprintPreview preview, CancellationToken ct)
    {
        var before = new { status = request.Status, version = request.Version };
        request.Status = status;
        request.DecidedById = decider;
        request.DecidedAt = Now;
        request.DecisionNote = note;
        request.Version += 1;
        request.Preview = JsonSerializer.Serialize(preview, JsonOptions.Api);
        await db.SaveChangesAsync(ct);
        var after = new Dictionary<string, object?> { ["status"] = status, ["version"] = request.Version, ["preview"] = preview };
        if (request.SoleApprover) after["soleApprover"] = true;
        if (status != "approved")
        {
            // Scope items asked for by a request that was not approved are declined, never left waiting.
            var declined = await db.ScopeItems.Where(s => s.Status == "requested" &&
                    db.FootprintChangeScopeItems.Any(l => l.RequestId == request.Id && l.Action == "added" && l.ScopeItemId == s.Id))
                .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).Select(s => new { s.Id, s.Key }).ToListAsync(ct);
            if (declined.Count > 0)
            {
                var ids = declined.Select(d => d.Id).ToList();
                await db.ScopeItems.Where(s => ids.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "declined"), ct);
                after["scopeItemsDeclined"] = declined.Select(d => new { scopeItemId = d.Id.ToString(), key = d.Key }).ToList();
            }
        }
        await auditor.Record(new AuditEntry(action, RequestSubjectType, request.Id, request.Id.ToString(), $"Regulatory scope change {status}.",
            Before: before, After: after, StepUpEventId: stepUpEventId), ct);
        return (await RequestRows([request], await Order(ct), ct))[0];
    }

    private void History(Guid? termId, Guid? scopeItemId, Guid? orgUnitId, string action, Guid requestId, Guid stepUpEventId) =>
        db.FootprintHistories.Add(new FootprintHistory
        {
            Action = action, ChangedAt = Now, StepUpEventId = stepUpEventId, Reason = "", RequestId = requestId, ScopeItemId = scopeItemId,
            TermId = termId, ChangedById = caller.UserId, OrgUnitId = orgUnitId,
        });

    private static Dictionary<string, string> TermState(TermInfo term, Guid? request) => WithRequest(new() { ["dimension"] = term.Dimension, ["term"] = term.Key }, request);

    private static Dictionary<string, string> ItemState(ScopeItemInfo item, Guid? request) => WithRequest(new()
    {
        ["scopeItemId"] = item.Id.ToString() ?? "", ["key"] = item.Key, ["jurisdiction"] = item.JurisdictionKey, ["regimeTerm"] = item.Regime.Key,
    }, request);

    private static Dictionary<string, string> EntityState(EntityLine line, Guid? request) =>
        WithRequest(new() { ["orgUnitId"] = line.UnitId.ToString(), ["dimension"] = line.Term.Dimension, ["term"] = line.Term.Key }, request);

    private static Dictionary<string, string> WithRequest(Dictionary<string, string> state, Guid? request)
    {
        if (request is Guid id) state["request"] = id.ToString();
        return state;
    }

    // --- Markets (FP-04): a country is operating when the scope names it, watching when watched ---

    internal async Task<List<MarketRow>> Markets(IReadOnlyList<string> order, CancellationToken ct)
    {
        var operating = (await db.FootprintTerms.Where(f => f.Term.JurisdictionId != null).Select(f => f.Term.JurisdictionId!.Value).ToListAsync(ct)).ToHashSet();
        var watched = (await db.WatchedMarkets.Select(w => w.JurisdictionId).ToListAsync(ct)).ToHashSet();
        var countries = await db.Jurisdictions.Where(j => j.Active && j.Kind == "country").OrderBy(j => j.SortOrder).ThenBy(j => j.Key)
            .Select(j => new { j.Id, j.Key, j.Kind }).ToListAsync(ct);
        var labels = await Labels.For(db, "jurisdiction", countries.Select(c => c.Id), ct);
        return countries.Select(c => new MarketRow(new VocabRef(c.Key, c.Kind, Reading.LabelOf(labels.Texts(c.Id), order, labels.Original(c.Id), c.Key)),
            operating.Contains(c.Id) ? "operating" : watched.Contains(c.Id) ? "watching" : "not_followed")).ToList();
    }

    private async Task<Guid> Country(string key, CancellationToken ct)
    {
        var found = await db.Jurisdictions.Where(j => j.Key == key).Select(j => new { j.Id, j.Active, j.Kind }).FirstOrDefaultAsync(ct);
        if (found is null || !found.Active) throw Problems.Of("unknown_key", $"'{key}' is not a known, active jurisdiction.");
        if (found.Kind != "country") throw Problems.Of("not_a_country", $"'{key}' is not a country; only a country can be watched.");
        return found.Id;
    }

    private async Task<MarketRow> MarketRow(string key, CancellationToken ct) => (await Markets(await Order(ct), ct)).First(m => m.Jurisdiction.Key == key);

    public async Task<MarketRow> Watch(MarketWatchBody body, CancellationToken ct)
    {
        var jurisdictionId = await Country(body.Jurisdiction, ct);
        if (await db.WatchedMarkets.AnyAsync(w => w.JurisdictionId == jurisdictionId, ct))
            throw Problems.Of("already_watching", $"'{body.Jurisdiction}' is already watched.");
        var row = new WatchedMarket { Id = Guid.CreateVersion7(), AddedAt = Now, AddedById = caller.UserId, JurisdictionId = jurisdictionId };
        db.WatchedMarkets.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { ConstraintName: "watched_market_unique" })
        {
            throw Problems.Of("already_watching", $"'{body.Jurisdiction}' is already watched.");
        }
        await auditor.Record(new AuditEntry("markets.watch_added", "watched_market", row.Id, body.Jurisdiction, $"Started watching {body.Jurisdiction}.",
            After: new { jurisdiction = body.Jurisdiction }), ct);
        return await MarketRow(body.Jurisdiction, ct);
    }

    public async Task<MarketRow> Unwatch(MarketWatchBody body, CancellationToken ct)
    {
        var jurisdictionId = await Country(body.Jurisdiction, ct);
        var row = await db.WatchedMarkets.AsTracking().FirstOrDefaultAsync(w => w.JurisdictionId == jurisdictionId, ct)
                  ?? throw Problems.NotFound($"'{body.Jurisdiction}' is not watched.");
        db.WatchedMarkets.Remove(row);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry("markets.watch_removed", "watched_market", row.Id, body.Jurisdiction, $"Stopped watching {body.Jurisdiction}.",
            Before: new { jurisdiction = body.Jurisdiction }), ct);
        return await MarketRow(body.Jurisdiction, ct);
    }
}
