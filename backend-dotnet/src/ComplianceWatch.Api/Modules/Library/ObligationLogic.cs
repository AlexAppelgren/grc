using System.Globalization;
using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Library;

/// <summary>The filters of GET /obligations as they arrive, validated by the logic.</summary>
public sealed record ObligationFilters(
    string? Instrument, string? DutyType, string[]? Term, string[]? Tag, string[]? TenantTag, string[]? Jurisdiction, string? Q, string? AsOf,
    string? Footprint, string? Applicability, string? ComplianceStatus, string? Owner, string? OwnerTeam, string? OutsideFootprint);

/// <summary>
/// The obligations inventory and one duty's card, its diff, its sources and the
/// re-verification stamp (INV-03, INV-04, INV-05, INV-06, INV-07, FP-03, REG-01). Every read
/// runs through <see cref="LibraryCore.Reader"/>, so what a caller may not read is the same
/// 404 as an id that names nothing. The only write is the re-verification stamp, the single
/// exception to "a proposal is the only door into the library".
/// </summary>
public sealed class ObligationLogic(LibraryCore core, Caller caller, Auditor auditor, TimeProvider clock)
{
    private AppDb Db => core.Db;

    private sealed record Ob(
        Guid Id, string StableKey, string RefLabel, string ProductScope, string TriggerFrequency, string Retention, string SanctionExposure,
        string CreatedOrigin, string CreatedModel, DateTime CreatedAt, string SourceUrl, string SourceLabel, DateTime? LastVerifiedAt, NamedRef? VerifiedBy,
        bool Private, Guid DutyTypeId, Guid InstrumentId, string InstrumentKey, string ShortName, string OfficialRef, bool Binding, Guid LevelId,
        string? LevelKind, Guid JurisdictionId, Guid RegimeId, string ImplementsNote);

    private sealed record Version(
        Guid Id, Guid ObligationId, int VersionNumber, DateOnly? EffectiveFrom, string Precision, DateTime? ApprovedAt, string VerifiedOrigin,
        AgentRef? Confirmed, AgentRef? Proposed, string? FieldSources, string ProposalSourceLabel, bool FromProposal) : IVersioned
    {
        public VersionConfirmation Confirmation => new(VerifiedOrigin, Confirmed, Proposed);
    }

    private sealed record Overlay(string Applicability, VocabRef? ComplianceStatus, NamedRef? FirstLineOwner, VocabRef? OwnerTeam);

    private static readonly Overlay NotAssessed = new("under_assessment", null, null, null);

    private static readonly string[] FootprintValues = ["in", "all", "watched"];
    private static readonly string[] Answers = ["applies", "not_applicable", "under_assessment"];
    private static readonly string[] Outcomes = ["no_change", "change_found", "source_unavailable"];

    // --- GET /obligations ---

    public async Task<ObligationPage> List(ObligationFilters filters, (int Limit, int Offset) page, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var footprint = Footprint(filters.Footprint, filters.OutsideFootprint);
        var asOf = AsOf(filters.AsOf) ?? reader.Today;
        var args = new SqlArgs();
        var where = await Where(filters, reader, footprint, args, ct);

        var from = $"FROM obligation o JOIN instrument i ON i.id = o.instrument_id WHERE {string.Join(" AND ", where)}";
        var total = (await Db.Rows($"SELECT count(*)::int {from}", args.Values, r => r.GetInt32(0), ct))[0];
        var limit = args.P(page.Limit);
        var offset = args.P(page.Offset);
        var ids = await Db.Rows($"SELECT o.id {from} ORDER BY o.stable_key LIMIT {limit} OFFSET {offset}", args.Values, r => r.GetGuid(0), ct);
        return new ObligationPage(await Rows(ids.ToArray(), reader, asOf, ct), total);
    }

    /// <summary>
    /// The conditions of an obligation read over <c>o</c> joined to its instrument <c>i</c>: every filter of
    /// GET /obligations, the footprint view and the reader's reach, each value checked and refused as
    /// GET /obligations refuses it. GET /instruments narrows its rows by the same conditions.
    /// </summary>
    public async Task<List<string>> Where(ObligationFilters filters, LibraryReader reader, string footprint, SqlArgs args, CancellationToken ct)
    {
        Key("instrument", filters.Instrument);
        Key("dutyType", filters.DutyType);
        Key("complianceStatus", filters.ComplianceStatus);
        Key("ownerTeam", filters.OwnerTeam);
        var terms = Keys("term", filters.Term);
        var tags = Keys("tag", filters.Tag);
        var tenantTags = Keys("tenantTag", filters.TenantTag);
        var jurisdictions = Keys("jurisdiction", filters.Jurisdiction);
        Phrase(filters.Q);
        if (filters.Applicability is { } answer && !Answers.Contains(answer))
            throw Problems.Invalid("applicability", "invalid", "applicability is applies, not_applicable or under_assessment.");
        Guid? owner = filters.Owner is null ? null
            : Guid.TryParse(filters.Owner, out var o) ? o : throw Problems.Invalid("owner", "invalid", "owner is a person's id, a UUID.");
        var overlayFilters = filters.Applicability is not null || filters.ComplianceStatus is not null || owner is not null || filters.OwnerTeam is not null;
        var bankFilters = tenantTags.Length > 0 || overlayFilters;
        // The overlay is the register: only a reader of the register narrows by it, so the filters cannot answer what the rows withhold.
        if (!reader.OverlayShown && overlayFilters)
            throw new ProblemException(403, "permission_denied", "applicability, complianceStatus, owner and ownerTeam filter by the register, which needs register.read.")
            { RequiredPermission = Permissions.RegisterRead };
        RefuseBeyond(reader, footprint, bankFilters);

        var where = new List<string>();
        var scope = LibraryCore.ObligationScopeSql("o", "i");
        if (filters.Instrument is not null) where.Add($"i.stable_key = {args.P(filters.Instrument)}");
        if (filters.DutyType is not null) where.Add($"o.duty_type_id IN (SELECT id FROM duty_type WHERE key = {args.P(filters.DutyType)})");
        if (jurisdictions.Length > 0) where.Add($"i.jurisdiction_id IN (SELECT id FROM jurisdiction WHERE key = ANY({args.P(jurisdictions)}))");
        if (terms.Length > 0) where.Add($"{scope} @> {args.P(await TermIds(terms, ct))}");
        if (filters.Q is { Length: > 0 } phrase)
        {
            var p = args.P(phrase);
            where.Add($"(strpos(lower(o.ref_label), lower({p})) > 0 OR EXISTS (SELECT 1 FROM obligation_title ft WHERE ft.obligation_id = o.id AND strpos(lower(ft.text), lower({p})) > 0))");
        }
        where.Add(LibraryCore.ViewSql(footprint, reach => LibraryCore.ObligationScopeSql("o", "i", reach), "i"));
        foreach (var id in await TagIds("library_tag", tags, "Not a library tag: {0}. GET /vocab/library_tag lists the library's tags.", ct))
            where.Add($"EXISTS (SELECT 1 FROM obligation_tag ftg WHERE ftg.obligation_id = o.id AND ftg.tag_id = {args.P(id)})");
        foreach (var id in await TagIds("tenant_tag", tenantTags, "Not one of your organisation's tags: {0}. GET /vocab/tenant_tag lists them.", ct))
            where.Add($"EXISTS (SELECT 1 FROM tagging ftt WHERE ftt.subject_type = 'obligation' AND ftt.subject_id = o.id AND ftt.tag_id = {args.P(id)})");
        var entry = "SELECT 1 FROM tenant_obligation te WHERE te.obligation_id = o.id";
        if (filters.Applicability == "under_assessment") where.Add($"NOT EXISTS ({entry} AND {AnswerSql} <> 'under_assessment')");
        else if (filters.Applicability is not null) where.Add($"EXISTS ({entry} AND {AnswerSql} = {args.P(filters.Applicability)})");
        if (filters.ComplianceStatus is not null)
            where.Add($"EXISTS ({entry} AND {AnswerSql} = 'applies' AND {ShownStatusSql} IN (SELECT id FROM compliance_status WHERE key = {args.P(filters.ComplianceStatus)}))");
        if (owner is not null) where.Add($"EXISTS ({entry} AND te.first_line_owner_id = {args.P(owner)})");
        if (filters.OwnerTeam is not null) where.Add($"EXISTS ({entry} AND te.owner_team_id IN (SELECT id FROM team WHERE key = {args.P(filters.OwnerTeam)}))");
        where.Add(LibraryCore.ReachSql(reader, "o", scope, args));
        // A filter over the organisation's layer never tells an agent what was decided under a standard.
        if (reader.Confined && bankFilters) where.Add("NOT EXISTS (SELECT 1 FROM instrument_level fl WHERE fl.id = i.level_id AND fl.kind = 'standard')");
        return where;
    }

    /// <summary>The rows of GET /obligations for these ids, in their order, in a fixed number of queries.</summary>
    public async Task<List<ObligationRow>> Rows(Guid[] ids, LibraryReader reader, DateOnly asOf, CancellationToken ct)
    {
        var obligations = await Load(ids, ct);
        var versions = await Versions(ids, ct);
        var titles = await core.Texts("obligation_title", "obligation_id", ids, ct);
        var scopes = await core.ObligationScopes(ids, ct);
        var tagPairs = await Tags(ids, ct);
        var order = reader.Order;
        var termRefs = await core.Refs("taxonomy_term", scopes.Values.SelectMany(s => s.Values.SelectMany(t => t)).Select(t => t.Id), order, ct);
        var tagRefs = await core.Refs("library_tag", tagPairs.Select(p => p.Tag), order, ct);
        var dutyRefs = await core.Refs("duty_type", obligations.Select(o => o.DutyTypeId), order, ct);
        var levelRefs = await core.Refs("instrument_level", obligations.Select(o => o.LevelId), order, ct);
        var jurisdictionRefs = await core.Refs("jurisdiction", obligations.Select(o => o.JurisdictionId), order, ct);
        var shown = Layered(reader, obligations);
        var bankTags = await TenantTags(shown, order, ct);
        var overlay = await Overlays(shown, order, ct);
        var rows = new List<ObligationRow>();
        foreach (var o in ids.Select(id => obligations.Single(x => x.Id == id)))
        {
            var (carried, outside) = await core.Verdict(scopes.GetValueOrDefault(o.Id, []), termRefs, order, ct);
            var own = versions.Where(v => v.ObligationId == o.Id).ToList();
            var bank = reader.OverlayShown ? overlay.GetValueOrDefault(o.Id, NotAssessed) : NotAssessed;
            rows.Add(new ObligationRow(
                o.Id, o.StableKey, o.RefLabel, LibraryText.Localized(titles.GetValueOrDefault(o.Id, []), order),
                new ObligationInstrumentRef(o.InstrumentId, o.InstrumentKey, core.ShortName(o.ShortName, o.OfficialRef)),
                levelRefs[o.LevelId], o.Binding, dutyRefs[o.DutyTypeId],
                tagPairs.Where(p => p.Obligation == o.Id).Select(p => tagRefs[p.Tag]).ToList(),
                bankTags.GetValueOrDefault(o.Id, []), o.Private, carried,
                VersionRef(LibraryText.InForce(own, asOf)), VersionRef(LibraryText.Upcoming(own, asOf)),
                jurisdictionRefs[o.JurisdictionId], outside.Count == 0, outside, o.LastVerifiedAt, o.VerifiedBy, 0,
                bank.Applicability, bank.ComplianceStatus, bank.FirstLineOwner, bank.OwnerTeam));
        }
        return rows;
    }

    // --- GET /obligations/{id} ---

    public async Task<ObligationDetail> Get(string address, string? asOfText, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        if (address.Length > 120 || !address.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw Problems.Invalid("obligation_id", "invalid", "Address the obligation by its id or its stable key: letters, digits, hyphens and underscores, at most 120 characters.");
        var asOfDate = AsOf(asOfText);
        var o = await Visible(reader, address, ct);
        var asOf = asOfDate ?? reader.Today;
        var order = reader.Order;
        var versions = await Versions([o.Id], ct);
        var current = LibraryText.InForce(versions, asOf);
        var summaries = current is null ? [] : (await core.Texts("obligation_summary", "version_id", [current.Id], ct)).GetValueOrDefault(current.Id, []);
        var scope = (await core.ObligationScopes([o.Id], ct)).GetValueOrDefault(o.Id, []);
        var tagPairs = await Tags([o.Id], ct);
        var termRefs = await core.Refs("taxonomy_term", scope.Values.SelectMany(t => t).Select(t => t.Id).Append(o.RegimeId), order, ct);
        var tagRefs = await core.Refs("library_tag", tagPairs.Select(p => p.Tag), order, ct);
        var (carried, outside) = await core.Verdict(scope, termRefs, order, ct);
        var rows = VersionRows(versions);
        var inForce = current is null ? null : rows.Single(r => r.VersionNumber == current.VersionNumber);
        var shown = Layered(reader, [o]);
        var bank = reader.OverlayShown ? (await Overlays(shown, order, ct)).GetValueOrDefault(o.Id, NotAssessed) : NotAssessed;
        var instrumentTitles = await core.Texts("instrument_title", "instrument_id", [o.InstrumentId], ct);
        return new ObligationDetail(
            o.Id, o.StableKey, o.RefLabel, LibraryText.Localized((await core.Texts("obligation_title", "obligation_id", [o.Id], ct)).GetValueOrDefault(o.Id, []), order),
            new ObligationInstrumentSummary(o.InstrumentId, o.InstrumentKey, core.ShortName(o.ShortName, o.OfficialRef),
                LibraryText.Localized(instrumentTitles.GetValueOrDefault(o.InstrumentId, []), order), o.OfficialRef, o.ImplementsNote),
            termRefs[o.RegimeId], (await core.Refs("instrument_level", [o.LevelId], order, ct))[o.LevelId], o.Binding,
            (await core.Refs("duty_type", [o.DutyTypeId], order, ct))[o.DutyTypeId],
            o.TriggerFrequency, o.Retention, o.SanctionExposure, o.ProductScope,
            tagPairs.Select(p => tagRefs[p.Tag]).ToList(), (await TenantTags(shown, order, ct)).GetValueOrDefault(o.Id, []), o.Private,
            carried, outside.Count == 0, outside,
            LibraryText.Localized(summaries, order), summaries.Select(LibraryText.Of).ToList(), inForce, rows,
            await CitedProvisions(o.Id, reader, asOf, ct), await Related(o.Id, reader, ct),
            new ObligationProvenance(o.CreatedOrigin, o.CreatedModel, o.CreatedAt, o.VerifiedBy, o.LastVerifiedAt, o.SourceUrl, o.SourceLabel,
                inForce?.VerifiedOrigin ?? "", inForce?.ConfirmedByAgent, inForce?.ProposedByAgent),
            bank.Applicability, bank.ComplianceStatus, bank.FirstLineOwner, bank.OwnerTeam);
    }

    /// <summary>A cited provision is read as its tree reads it: one whose instrument this caller may not read is left out.</summary>
    private async Task<List<ObligationProvisionRef>> CitedProvisions(Guid obligationId, LibraryReader reader, DateOnly asOf, CancellationToken ct)
    {
        var args = new SqlArgs();
        var sql = $"""
            SELECT p.id, p.ref_label, p.path, p.heading FROM obligation_provision op JOIN provision p ON p.id = op.provision_id
            WHERE op.obligation_id = {args.P(obligationId)} AND p.instrument_id IN ({LibraryCore.ReadableInstrumentsSql(reader, args)})
            ORDER BY p.sort_order, p.stable_key
            """;
        var provisions = await Db.Rows(sql, args.Values, r => (Id: r.GetGuid(0), Ref: r.GetString(1), Path: r.GetString(2), Heading: r.GetString(3)), ct);
        var versions = await InstrumentLogic.ProvisionVersions(Db, provisions.Select(p => p.Id).ToArray(), ct);
        var texts = await core.Texts("provision_text", "version_id", versions.Select(v => v.Id).ToArray(), ct);
        return provisions.Select(p =>
        {
            var current = LibraryText.InForce(versions.Where(v => v.ProvisionId == p.Id), asOf);
            return new ObligationProvisionRef(p.Id, p.Ref, p.Path, p.Heading.Length > 0 ? p.Heading : null,
                current is null ? [] : LibraryText.LawTexts(texts.GetValueOrDefault(current.Id, [])));
        }).ToList();
    }

    /// <summary>The duties filed beside this one that the caller may read; a relation to any other is never reported.</summary>
    private async Task<List<RelatedObligation>> Related(Guid obligationId, LibraryReader reader, CancellationToken ct)
    {
        var args = new SqlArgs();
        var sql = $"""
            SELECT r.to_obligation_id, r.relation_type_id, i.id, i.stable_key, i.short_name, i.official_ref, i.binding
            FROM obligation_relation r JOIN obligation o ON o.id = r.to_obligation_id JOIN instrument i ON i.id = o.instrument_id
            WHERE r.from_obligation_id = {args.P(obligationId)} AND r.to_obligation_id IN ({LibraryCore.ReadableObligationsSql(reader, args)})
            ORDER BY o.stable_key
            """;
        var relations = await Db.Rows(sql, args.Values, r => (To: r.GetGuid(0), Type: r.GetGuid(1),
            Instrument: new ObligationInstrumentRef(r.GetGuid(2), r.GetString(3), core.ShortName(r.GetString(4), r.GetString(5))), Binding: r.GetBoolean(6)), ct);
        var titles = await core.Texts("obligation_title", "obligation_id", relations.Select(r => r.To).ToArray(), ct);
        var types = await core.Refs("relation_type", relations.Select(r => r.Type), reader.Order, ct);
        return relations.Select(r => new RelatedObligation(r.To, LibraryText.Localized(titles.GetValueOrDefault(r.To, []), reader.Order), r.Instrument, r.Binding, types[r.Type])).ToList();
    }

    // --- GET /obligations/{id}/diff ---

    public async Task<VersionDiff> Diff(string id, int? fromVersion, int? toVersion, string? lang, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var obligationId = LibraryCore.ParseId(id, "obligation_id");
        CheckDiffQuery(fromVersion, toVersion, lang);
        var o = await Visible(reader, obligationId.ToString(), ct);
        var versions = await Versions([o.Id], ct);
        if (versions.Count < 2 && (fromVersion is null || toVersion is null))
            throw Problems.Invalid("from", "too_few_versions", "There are not two versions of this obligation to compare.");
        var older = fromVersion is { } f ? Numbered(versions, f) : versions[^2];
        var newer = toVersion is { } t ? Numbered(versions, t) : versions[^1];
        var texts = await core.Texts("obligation_summary", "version_id", [older.Id, newer.Id], ct);
        var compared = LibraryText.VersionDiff(texts.GetValueOrDefault(older.Id, []), texts.GetValueOrDefault(newer.Id, []), reader.Order, lang, core.Limits)
                       ?? throw Problems.Invalid("lang", "no_common_language", "These two versions have no language in common, so there is nothing to compare.");
        return new VersionDiff(older.VersionNumber, newer.VersionNumber, LibraryCore.Date(older.EffectiveFrom, older.Precision), LibraryCore.Date(newer.EffectiveFrom, newer.Precision),
            older.Confirmation, newer.Confirmation, compared.Language, compared.IsMachine, compared.Segments);
    }

    private static Version Numbered(List<Version> versions, int number) =>
        versions.FirstOrDefault(v => v.VersionNumber == number) ?? throw Problems.Of("unknown_key", $"This obligation has no version {number}.");

    public static void CheckDiffQuery(int? fromVersion, int? toVersion, string? lang)
    {
        if (fromVersion < 1) throw Problems.Invalid("from", "out_of_range", "from is a version number, 1 at the lowest.");
        if (toVersion < 1) throw Problems.Invalid("to", "out_of_range", "to is a version number, 1 at the lowest.");
        if (lang is { Length: > 8 }) throw Problems.Invalid("lang", "too_long", "lang is a language key of at most 8 characters.");
    }

    // --- GET /obligations/{id}/sources ---

    /// <summary>
    /// The citations behind the version in force today (INV-06, AGT-01): one per field the
    /// approved proposal behind it sourced, or the record's own source as one summary citation
    /// for a seeded version. A record whose versions all lie ahead is read by its first.
    /// </summary>
    public async Task<LibraryRecordSources> Sources(string id, CancellationToken ct)
    {
        var reader = await core.Reader(ct);
        var o = await Visible(reader, LibraryCore.ParseId(id, "obligation_id").ToString(), ct);
        var versions = await Versions([o.Id], ct);
        var version = LibraryText.InForce(versions, reader.Today) ?? versions.MinBy(v => v.VersionNumber)!;
        List<LibraryRecordSource> items;
        if (!version.FromProposal) items = [new LibraryRecordSource("summary", o.SourceUrl, o.SourceLabel, null, null, null)];
        else
        {
            using var sources = JsonDocument.Parse(version.FieldSources ?? "{}");
            items = sources.RootElement.EnumerateObject().Select(p =>
            {
                var url = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText();
                return new LibraryRecordSource(p.Name, url, version.ProposalSourceLabel.Length > 0 ? version.ProposalSourceLabel : url, null, null, null);
            }).ToList();
        }
        return new LibraryRecordSources(o.Id, version.VersionNumber, items);
    }

    // --- POST /obligations/{id}/verifications: the re-verification stamp ---

    /// <summary>
    /// Records that a person checked an obligation against its source (INV-06, INV-S8). Every
    /// outcome files a verification row; only no_change moves the stamp. It writes through the
    /// reverification door the database admits on obligation and verification alone, and
    /// nothing else: no text, date, scope or version. A private record is not the library
    /// team's to re-verify and answers 404 like an id that names nothing.
    /// </summary>
    public async Task<VerificationCreated> Reverify(string id, ReverificationBody body, CancellationToken ct)
    {
        var obligationId = LibraryCore.ParseId(id, "obligation_id");
        var note = (body.Note ?? "").Trim();
        if ((body.Note ?? "").Length > core.Limits.ReportTextMaxChars)
            throw Problems.Invalid("note", "too_long", $"Write at most {core.Limits.ReportTextMaxChars} characters.");
        if (body.Outcome is null || body.Outcome.Length is 0 or > 64)
            throw Problems.Invalid("outcome", "length", "outcome is one of no_change, change_found or source_unavailable.");
        var obligation = await Db.Obligations.Where(x => x.Id == obligationId && !x.Private)
                             .Select(x => new { x.Id, x.StableKey, x.LastVerifiedAt }).FirstOrDefaultAsync(ct)
                         ?? throw Problems.NotFound(LibraryCore.NotFound);
        if (!Outcomes.Contains(body.Outcome)) throw Problems.Of("unknown_key", $"'{body.Outcome}' is not a verification outcome.");
        var reviewer = caller.RequireUserId();
        var now = clock.GetUtcNow().UtcDateTime;
        var door = (await Db.Rows("SELECT coalesce(current_setting('cw.library_door', true), '')", r => r.GetString(0), ct))[0];
        await Db.Rows("SELECT set_config('cw.library_door', 'reverification', true)", r => r.GetString(0), ct);
        var verification = new Verification
        {
            Id = Guid.CreateVersion7(), SubjectType = "obligation", SubjectId = obligation.Id, VerifiedAt = now, Outcome = body.Outcome, Note = note, VerifiedById = reviewer,
        };
        Db.Verifications.Add(verification);
        await Db.SaveChangesAsync(ct);
        var stamped = obligation.LastVerifiedAt;
        if (body.Outcome == "no_change")
        {
            await Db.Obligations.Where(x => x.Id == obligation.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.LastVerifiedAt, now).SetProperty(x => x.VerifiedById, reviewer), ct);
            stamped = now;
        }
        await Db.Rows("SELECT set_config('cw.library_door', $1, true)", r => r.GetString(0), ct, door);
        await auditor.Record(new AuditEntry("library.reverified", "obligation", obligation.Id, obligation.StableKey,
            $"Re-verified {obligation.StableKey} against its source ({body.Outcome}).",
            Before: new { lastVerifiedAt = obligation.LastVerifiedAt },
            After: new { outcome = body.Outcome, verificationId = verification.Id, lastVerifiedAt = stamped }), ct);
        var verifier = await Db.Obligations.Where(x => x.Id == obligation.Id)
            .Select(x => x.VerifiedBy == null ? null : new NamedRef(x.VerifiedBy.Id, x.VerifiedBy.Name)).FirstAsync(ct);
        return new VerificationCreated(verification.Id, verification.Outcome, now, stamped, verifier);
    }

    // --- Shared pieces ---

    /// <summary>The obligation as the reader may address it, by id or stable key; anything else is the one 404 (INV-07).</summary>
    private async Task<Ob> Visible(LibraryReader reader, string address, CancellationToken ct)
    {
        var args = new SqlArgs();
        var wanted = Guid.TryParse(address, out var id) ? $"o.id = {args.P(id)}" : $"o.stable_key = {args.P(address)}";
        var sql = $"SELECT o.id FROM obligation o JOIN instrument i ON i.id = o.instrument_id WHERE {wanted} AND {LibraryCore.ReachSql(reader, "o", LibraryCore.ObligationScopeSql("o", "i"), args)}";
        var found = await Db.Rows(sql, args.Values, r => r.GetGuid(0), ct);
        if (found.Count == 0) throw Problems.NotFound(LibraryCore.NotFound);
        return (await Load([found[0]], ct))[0];
    }

    private Task<List<Ob>> Load(Guid[] ids, CancellationToken ct) => Db.Rows("""
        SELECT o.id, o.stable_key, o.ref_label, o.product_scope, o.trigger_frequency, o.retention, o.sanction_exposure,
               o.created_origin, o.created_model, o.created_at, o.source_url, o.source_label, o.last_verified_at, u.id, u.name,
               o.private, o.duty_type_id, i.id, i.stable_key, i.short_name, i.official_ref, i.binding, i.level_id, l.kind,
               i.jurisdiction_id, i.regime_id, i.implements_note
        FROM obligation o JOIN instrument i ON i.id = o.instrument_id JOIN instrument_level l ON l.id = i.level_id
        LEFT JOIN app_user u ON u.id = o.verified_by_id
        WHERE o.id = ANY($1)
        """, r => new Ob(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6),
        r.GetString(7), r.GetString(8), r.GetDateTime(9), r.GetString(10), r.GetString(11), r.Get<DateTime?>(12),
        r.IsDBNull(13) ? null : new NamedRef(r.GetGuid(13), r.GetString(14)), r.GetBoolean(15), r.GetGuid(16), r.GetGuid(17), r.GetString(18),
        r.GetString(19), r.GetString(20), r.GetBoolean(21), r.GetGuid(22), r.Get<string>(23), r.GetGuid(24), r.GetGuid(25), r.GetString(26)), ct, ids);

    /// <summary>Every version with who confirmed it and which agent proposed it; the proposer of a private proposal is withheld (PRO-03).</summary>
    private Task<List<Version>> Versions(Guid[] ids, CancellationToken ct) => Db.Rows("""
        SELECT v.id, v.obligation_id, v.version_number, v.effective_from, v.effective_from_precision, v.approved_at, v.verified_origin,
               ca.id, ca.key, pa.id, pa.key, p.field_sources::text, coalesce(p.source_label, ''), p.id IS NOT NULL
        FROM obligation_version v
        LEFT JOIN agent ca ON ca.id = v.verified_by_agent_id
        LEFT JOIN proposal p ON p.id = v.applied_by_proposal_id
        LEFT JOIN agent pa ON pa.id = p.proposed_by_agent_id AND NOT p.private
        WHERE v.obligation_id = ANY($1) ORDER BY v.version_number
        """, r => new Version(r.GetGuid(0), r.GetGuid(1), r.GetInt32(2), r.Get<DateOnly?>(3), r.GetString(4), r.Get<DateTime?>(5), r.GetString(6),
        r.IsDBNull(7) ? null : new AgentRef(r.GetGuid(7), r.GetString(8)), r.IsDBNull(9) ? null : new AgentRef(r.GetGuid(9), r.GetString(10)),
        r.Get<string>(11), r.GetString(12), r.GetBoolean(13)), ct, ids);

    private static ObligationVersionRef? VersionRef(Version? v) => v is null ? null
        : new ObligationVersionRef(v.VersionNumber, LibraryCore.Date(v.EffectiveFrom, v.Precision), v.ApprovedAt, v.VerifiedOrigin, v.Confirmed, v.Proposed);

    /// <summary>Every version by number with its end derived, never stored (INV-04): the day before the next one takes effect.</summary>
    private static List<ObligationVersionRow> VersionRows(List<Version> versions) => versions.Select((v, index) =>
    {
        var next = index + 1 < versions.Count ? versions[index + 1] : null;
        var ends = next?.EffectiveFrom is { } from && (v.EffectiveFrom is null || from > v.EffectiveFrom) ? new PartialDate(from.AddDays(-1), next.Precision) : null;
        return new ObligationVersionRow(v.VersionNumber, LibraryCore.Date(v.EffectiveFrom, v.Precision), ends, v.ApprovedAt, v.VerifiedOrigin, v.Confirmed, v.Proposed);
    }).ToList();

    private Task<List<(Guid Obligation, Guid Tag)>> Tags(Guid[] ids, CancellationToken ct) => Db.Rows(
        "SELECT ot.obligation_id, ot.tag_id FROM obligation_tag ot JOIN library_tag t ON t.id = ot.tag_id WHERE ot.obligation_id = ANY($1) ORDER BY t.sort_order, t.key",
        r => (r.GetGuid(0), r.GetGuid(1)), ct, ids);

    /// <summary>The obligations whose organisation layer (overlay and tags) this reader may be answered.</summary>
    private static Guid[] Layered(LibraryReader reader, IEnumerable<Ob> obligations) =>
        !reader.Confined ? obligations.Select(o => o.Id).ToArray()
        : !reader.BankLayer ? []
        : obligations.Where(o => o.LevelKind != "standard").Select(o => o.Id).ToArray();

    /// <summary>The organisation's own tags on each obligation, in the tag list's order.</summary>
    private async Task<Dictionary<Guid, List<VocabRef>>> TenantTags(Guid[] ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        var rows = await Db.Rows("""
            SELECT tg.subject_id, t.id, t.key FROM tagging tg JOIN tenant_tag t ON t.id = tg.tag_id
            WHERE tg.subject_type = 'obligation' AND tg.subject_id = ANY($1) ORDER BY t.sort_order, t.key
            """, r => (Subject: r.GetGuid(0), Tag: r.GetGuid(1), Key: r.GetString(2)), ct, ids);
        var labels = await core.Labels("tenant_tag_label", "vocabulary_id", rows.Select(r => r.Tag).Distinct().ToArray(), ct);
        return rows.GroupBy(r => r.Subject).ToDictionary(g => g.Key, g => g.Select(r =>
        {
            var set = labels.GetValueOrDefault(r.Tag);
            return new VocabRef(r.Key, null, LibraryText.LabelOf(set?.Texts ?? new Dictionary<string, string>(), order, set?.Original, r.Key));
        }).ToList());
    }

    // The register overlay (REG-01, REG-02): "applies" when the entry or any applying entity says so;
    // the status shown is the worst applying entity's (gap, partly, not assessed, compliant), else the entry's.
    private const string ApplyingSql =
        "EXISTS (SELECT 1 FROM tenant_obligation_scope sa WHERE sa.tenant_obligation_id = te.id AND sa.product_id IS NULL AND sa.applicability = 'applies')";

    public const string AnswerSql =
        $"(CASE WHEN te.applicability = 'applies' OR {ApplyingSql} THEN 'applies' WHEN te.applicability = 'does_not_apply' THEN 'not_applicable' ELSE 'under_assessment' END)";

    private const string ShownStatusSql = """
        coalesce((SELECT ss.compliance_status_id FROM tenant_obligation_scope ss
            JOIN compliance_status scs ON scs.id = ss.compliance_status_id JOIN org_unit su ON su.id = ss.org_unit_id
            WHERE ss.tenant_obligation_id = te.id AND ss.product_id IS NULL AND ss.applicability = 'applies'
            ORDER BY CASE scs.kind WHEN 'gap' THEN 0 WHEN 'partly' THEN 1 WHEN 'not_assessed' THEN 2 WHEN 'compliant' THEN 3 ELSE 4 END, su.name, ss.id
            LIMIT 1), te.compliance_status_id)
        """;

    private async Task<Dictionary<Guid, Overlay>> Overlays(Guid[] ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        var rows = await Db.Rows($"""
            SELECT te.obligation_id, {AnswerSql}, cs.id, cs.key, cs.kind, u.id, u.name, tm.id, tm.key, tm.kind
            FROM tenant_obligation te
            LEFT JOIN compliance_status cs ON cs.id = {ShownStatusSql}
            LEFT JOIN app_user u ON u.id = te.first_line_owner_id
            LEFT JOIN team tm ON tm.id = te.owner_team_id
            WHERE te.obligation_id = ANY($1)
            """, r => (Obligation: r.GetGuid(0), Answer: r.GetString(1), Status: r.Get<Guid?>(2), StatusKey: r.Get<string>(3), StatusKind: r.Get<string>(4),
            Owner: r.IsDBNull(5) ? null : new NamedRef(r.GetGuid(5), r.GetString(6)), Team: r.Get<Guid?>(7), TeamKey: r.Get<string>(8), TeamKind: r.Get<string>(9)), ct, ids);
        var statusLabels = await core.Labels("compliance_status_label", "vocabulary_id", rows.Where(r => r.Status is not null).Select(r => r.Status!.Value).Distinct().ToArray(), ct);
        var teamLabels = await core.Labels("team_label", "vocabulary_id", rows.Where(r => r.Team is not null).Select(r => r.Team!.Value).Distinct().ToArray(), ct);
        VocabRef Ref(Dictionary<Guid, LibraryCore.LabelSet> labels, Guid id, string key, string? kind)
        {
            var set = labels.GetValueOrDefault(id);
            return new VocabRef(key, kind, LibraryText.LabelOf(set?.Texts ?? new Dictionary<string, string>(), order, set?.Original, key));
        }
        return rows.ToDictionary(r => r.Obligation, r => new Overlay(
            r.Answer,
            r.Answer == "applies" && r.Status is { } s ? Ref(statusLabels, s, r.StatusKey!, r.StatusKind) : null,
            r.Owner,
            r.Team is { } t ? Ref(teamLabels, t, r.TeamKey!, r.TeamKind) : null));
    }

    /// <summary>
    /// An agent access entry reads inside the organisation's scope only, so all and watched are
    /// refused by name; and it narrows by the organisation's own layer only where it may read it.
    /// </summary>
    public static void RefuseBeyond(LibraryReader reader, string footprint, bool bankFilters)
    {
        if (!reader.Confined) return;
        if (footprint != "in")
            throw Problems.Of("unknown_filter", "An agent access credential reads inside the organisation's regulatory scope only, so footprint is in.");
        if (bankFilters && !reader.BankLayer)
            throw new ProblemException(403, "tenant_reach_off", "This agent does not read the organisation's register, so it reads the library alone.");
    }

    public static string Footprint(string? value, string? outsideFootprint)
    {
        if (outsideFootprint is not null)
            throw Problems.Invalid("outsideFootprint", "retired", "outsideFootprint is retired: send footprint=all instead.");
        var footprint = value ?? "in";
        return FootprintValues.Contains(footprint) ? footprint : throw Problems.Invalid("footprint", "invalid", "footprint is in, all or watched.");
    }

    public static void Key(string field, string? value)
    {
        if (value is { Length: > 80 }) throw Problems.Invalid(field, "too_long", $"{field} is at most 80 characters.");
    }

    public string[] Keys(string field, string[]? values)
    {
        var list = values ?? [];
        if (list.Length > core.Limits.TermFilterMax) throw Problems.Invalid(field, "too_many", $"Send at most {core.Limits.TermFilterMax} values of {field}.");
        foreach (var value in list) Key(field, value);
        return list;
    }

    public static void Phrase(string? q)
    {
        if (q is { Length: > 200 }) throw Problems.Invalid("q", "too_long", "q is at most 200 characters.");
    }

    public static DateOnly? AsOf(string? value) => value is null ? null
        : DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date
        : throw Problems.Invalid("asOf", "invalid", "asOf is a date such as 2026-06-30.");

    /// <summary>The active terms named dimension:key, in one query: 422 for a malformed one, 422 unknown_key naming every one that is not a term.</summary>
    private async Task<Guid[]> TermIds(string[] refs, CancellationToken ct)
    {
        foreach (var r in refs.Where(r => !r.Contains(':', StringComparison.Ordinal)))
            throw Problems.Invalid("term", "invalid", $"'{r}' is not a term. Write it as dimension:key, for example service_type:advice.");
        var found = await Db.Rows("""
            SELECT d.key || ':' || t.key, t.id FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id
            WHERE t.active AND d.active AND d.key || ':' || t.key = ANY($1)
            """, r => (Ref: r.GetString(0), Id: r.GetGuid(1)), ct, (object)refs.Select(r => r.Split(':', 2)).Select(p => p[0] + ":" + p[1]).ToArray());
        var unknown = refs.Where(r => found.All(f => f.Ref != r)).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", $"Not a term: {string.Join(", ", unknown)}. GET /taxonomy/terms lists the terms of every dimension.");
        return found.Select(f => f.Id).Distinct().ToArray();
    }

    private async Task<Guid[]> TagIds(string table, string[] keys, string unknownDetail, CancellationToken ct)
    {
        if (keys.Length == 0) return [];
        var found = await Db.Rows($"SELECT key, id FROM {table} WHERE key = ANY($1)", r => (Key: r.GetString(0), Id: r.GetGuid(1)), ct, (object)keys);
        var unknown = keys.Distinct().Where(k => found.All(f => f.Key != k)).ToList();
        if (unknown.Count > 0) throw Problems.Of("unknown_key", string.Format(CultureInfo.InvariantCulture, unknownDetail, string.Join(", ", unknown)));
        return keys.Distinct().Select(k => found.First(f => f.Key == k).Id).ToArray();
    }
}
