using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// The register as an agent reads it (AGT-14): the bank's decisions on the obligations its
/// access entry may see, only while tenant reach is on for the bank and the entry. Never a
/// private obligation, never a standard's conformance obligation, never outside the footprint
/// or the entry's own departments and products. Read-only.
/// </summary>
public sealed class AgentRead(AppDb db, Caller caller, RegisterReading reading, EntryLogic entries)
{
    private async Task<Guid> RequireReach(CancellationToken ct)
    {
        if (caller.AgentAccessId is not { } entry)
            throw new ProblemException(403, "permission_denied", "Only an agent access entry's key or token reads the register.");
        if (!(await db.TenantReaches.AnyAsync(r => r.Enabled, ct) && await db.AgentAccesses.AnyAsync(a => a.Id == entry && a.Active && a.TenantReach, ct)))
            throw Problems.Of("tenant_reach_off", "Tenant reach is off for this agent, so it reads the library alone.");
        return entry;
    }

    private async Task<List<(Guid Id, string Key)>> Readable(Guid entry, Guid? only, CancellationToken ct)
    {
        var sql = $"""
            SELECT o.id AS "Id", o.stable_key AS "Key", EXISTS (SELECT 1 FROM tenant_obligation e WHERE e.obligation_id = o.id) AS "Decided"
            FROM obligation o JOIN instrument i ON i.id = o.instrument_id JOIN instrument_level l ON l.id = i.level_id
            WHERE NOT o.private AND l.kind IS DISTINCT FROM 'standard' AND (@only::uuid IS NULL OR o.id = @only)
              AND taxonomy_entry_admits(@entry, {RegisterReading.ScopeTermsSql})
            ORDER BY o.stable_key, o.id
            """;
#pragma warning disable EF1002 // the interpolated text is a module constant; the values are parameters
        var rows = await db.Database.SqlQueryRaw<ReadableRow>(sql,
            new Npgsql.NpgsqlParameter("only", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)only ?? DBNull.Value },
            new Npgsql.NpgsqlParameter("entry", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = entry }).ToListAsync(ct);
#pragma warning restore EF1002
        return [.. rows.Where(r => only is not null || r.Decided).Select(r => (r.Id, r.Key))];
    }

    private sealed class ReadableRow
    {
        public Guid Id { get; set; }
        public string Key { get; set; } = "";
        public bool Decided { get; set; }
    }

    public async Task<RegisterDecisionPage> List((int Limit, int Offset) page, CancellationToken ct)
    {
        var readable = await Readable(await RequireReach(ct), null, ct);
        var ids = readable.Skip(page.Offset).Take(page.Limit).Select(r => r.Id).ToList();
        return new RegisterDecisionPage(await Decisions(ids, ct), readable.Count);
    }

    /// <summary>The decisions on these obligations, by obligation: the ones the entry may read and somebody has decided.</summary>
    public async Task<Dictionary<Guid, RegisterDecision>> For(IReadOnlyCollection<Guid> obligationIds, CancellationToken ct)
    {
        var readable = (await Readable(await RequireReach(ct), null, ct)).Select(r => r.Id).ToHashSet();
        return (await Decisions([.. obligationIds.Where(readable.Contains)], ct)).ToDictionary(d => d.ObligationId);
    }

    public async Task<RegisterDecision> Read(Guid obligationId, CancellationToken ct)
    {
        var readable = await Readable(await RequireReach(ct), obligationId, ct);
        if (readable.Count == 0) throw Problems.NotFound("That obligation is not here.");
        var found = await Decisions([obligationId], ct);
        if (found.Count > 0) return found[0];
        var status = await entries.DefaultStatus(ct);
        var refs = await reading.Vocab("compliance_status", [status.Id], ct);
        return new RegisterDecision(obligationId, readable[0].Key, "under_assessment", null, refs[status.Id], null, null, null, null, null, null, null, [], []);
    }

    private async Task<List<RegisterDecision>> Decisions(List<Guid> obligationIds, CancellationToken ct)
    {
        var rows = await db.TenantObligations.Where(e => obligationIds.Contains(e.ObligationId)).Include(e => e.Obligation).Include(e => e.FirstLineOwner)
            .OrderBy(e => e.Obligation.StableKey).ThenBy(e => e.Id).ToListAsync(ct);
        var entryIds = rows.Select(e => e.Id).ToList();
        var scopes = (await db.TenantObligationScopes.Where(s => entryIds.Contains(s.TenantObligationId) && s.ProductId == null)
                .Include(s => s.OrgUnit).Include(s => s.Owner).Include(s => s.ComplianceStatus)
                .OrderBy(s => s.OrgUnit.Name).ThenBy(s => s.Id).ToListAsync(ct))
            .ToLookup(s => s.TenantObligationId);
        var readings = await db.Interpretations.Where(r => entryIds.Contains(r.TenantObligationId) && r.SupersededAt == null)
            .ToDictionaryAsync(r => r.TenantObligationId, r => r.Body, ct);
        var links = (await db.InternalLinks.Where(l => entryIds.Contains(l.TenantObligationId) && l.RemovedAt == null && l.InternalItemId != null)
                .Include(l => l.InternalItem).OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).ToListAsync(ct))
            .ToLookup(l => l.TenantObligationId);
        var all = scopes.SelectMany(g => g).ToList();
        var refs = await entries.Refs(rows.Select(e => e.ComplianceStatusId).Concat(all.Select(s => s.ComplianceStatusId)),
            rows.Select(e => e.RiskRatingId).Concat(all.Select(s => s.RiskRatingId)), rows.Select(e => e.OwnerTeamId).Concat(all.Select(s => s.OwnerTeamId)), ct);
        var kinds = await reading.Vocab("link_kind", links.SelectMany(g => g).Select(l => l.InternalItem!.KindId), ct);
        return [.. rows.Select(e =>
        {
            var worst = scopes[e.Id].Where(s => s.Applicability == RegisterReading.Applies).OrderBy(s => RegisterReading.Rank(s.ComplianceStatus.Kind)).FirstOrDefault();
            return new RegisterDecision(e.ObligationId, e.Obligation.StableKey, RegisterReading.WordOf[e.Applicability], EntryLogic.NullIfEmpty(e.ApplicabilityReason),
                refs.Status[worst?.ComplianceStatusId ?? e.ComplianceStatusId], EntryLogic.NullIfEmpty(e.StatusNote), RegisterReading.Person(e.FirstLineOwner),
                e.OwnerTeamId is { } team ? refs.Teams[team] : null, EntryLogic.NullIfEmpty(e.Process), EntryLogic.NullIfEmpty(e.System), e.NextReviewDate,
                readings.GetValueOrDefault(e.Id),
                [.. scopes[e.Id].Select(s => new RegisterDecisionEntity(s.OrgUnitId, s.OrgUnit.Name, RegisterReading.WordOf[s.Applicability],
                    EntryLogic.NullIfEmpty(s.ApplicabilityReason), refs.Status[s.ComplianceStatusId], EntryLogic.NullIfEmpty(s.StatusNote),
                    RegisterReading.Person(s.Owner), s.OwnerTeamId is { } t ? refs.Teams[t] : null, EntryLogic.NullIfEmpty(s.Process),
                    EntryLogic.NullIfEmpty(s.System), s.NextReviewDate))],
                [.. links[e.Id].Select(l => new RegisterDecisionItem(kinds[l.InternalItem!.KindId], l.Label, EntryLogic.NullIfEmpty(l.Url),
                    EntryLogic.NullIfEmpty(l.ExternalRef), EntryLogic.NullIfEmpty(l.InternalItem.ExternalSystem)))]);
        })];
    }
}
