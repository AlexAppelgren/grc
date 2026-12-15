using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Watch;

internal sealed class CoverageRow
{
    public Guid Id { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public string? LastStatus { get; set; }
    public string? LastError { get; set; }
    public DateTime? LastOkAt { get; set; }
    public DateTime? NthSweepAt { get; set; }
}

/// <summary>
/// The source registry and the coverage log (WAT-01, AGT-01, ADM-02, AUD-01). A library editor
/// (sources.manage) registers and edits sources; an agent (sources:write) logs one line against
/// a run it has open, naming the source by the name it read at run start. Staleness is computed,
/// never stored, and only sweeps count. A standards publisher is registered with its checks off
/// until a lawyer has read its terms (WAT-07, D-45).
/// </summary>
public sealed class SourcesLogic(AppDb db, Caller caller, Auditor auditor, WatchSettings settings, TimeProvider clock)
{
    private static readonly string[] Frequencies = ["daily", "weekly", "monthly"];
    private static readonly Dictionary<string, TimeSpan> Cadence = new()
    {
        ["daily"] = TimeSpan.FromDays(1), ["weekly"] = TimeSpan.FromDays(7), ["monthly"] = TimeSpan.FromDays(30),
    };

    /// <summary>
    /// The registry's readers: a person with watch.read or sources.manage, or an agent with
    /// library:read so a run knows what to check. An agent access credential reads the library,
    /// not the registry.
    /// </summary>
    public void RequireReader()
    {
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.Kind == CallerKind.Machine)
        {
            if (caller.AgentAccessId is not null)
                throw Problems.Of("permission_denied", "An agent access credential reads the library, not the source registry.");
            if (!caller.HasScope(Permissions.Scopes.LibraryRead))
                throw new ProblemException(403, "scope_missing", $"This credential does not hold the scope {Permissions.Scopes.LibraryRead}.") { RequiredPermission = Permissions.Scopes.LibraryRead };
            return;
        }
        if (!caller.Has(Permissions.WatchRead) && !caller.Has(Permissions.SourcesManage))
            throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = Permissions.WatchRead };
    }

    public async Task<IReadOnlyList<WatchSourceOut>> List(CancellationToken ct)
    {
        RequireReader();
        return await Out(await db.Sources.OrderBy(s => s.Name).ToListAsync(ct), ct);
    }

    public async Task<IReadOnlyList<WatchSourceCoverage>> Coverage(CancellationToken ct)
    {
        RequireReader();
        var sources = await db.Sources.OrderBy(s => s.Name).ToListAsync(ct);
        var rows = (await db.Database.SqlQueryRaw<CoverageRow>("""
            SELECT s.id AS "Id",
              (SELECT c.checked_at FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' ORDER BY c.checked_at DESC, c.id DESC LIMIT 1) AS "LastCheckedAt",
              (SELECT c.status FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' ORDER BY c.checked_at DESC, c.id DESC LIMIT 1) AS "LastStatus",
              (SELECT c.error FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' ORDER BY c.checked_at DESC, c.id DESC LIMIT 1) AS "LastError",
              (SELECT c.checked_at FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' AND c.status = 'ok' ORDER BY c.checked_at DESC, c.id DESC LIMIT 1) AS "LastOkAt",
              (SELECT c.checked_at FROM source_check c WHERE c.source_id = s.id AND c.kind = 'sweep' ORDER BY c.checked_at DESC, c.id DESC OFFSET @n LIMIT 1) AS "NthSweepAt"
            FROM source s
            """, new NpgsqlParameter("n", settings.SourceStaleAfterChecks - 1)).ToListAsync(ct)).ToDictionary(r => r.Id);
        var outs = await Out(sources, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var grace = TimeSpan.FromHours(settings.SourceStaleGraceHours);
        return outs.Select(o =>
        {
            var r = rows[o.Id];
            return new WatchSourceCoverage(o, r.LastCheckedAt, r.LastStatus ?? "never", string.IsNullOrEmpty(r.LastError) ? null : r.LastError, Overdue(o, r, now, grace));
        }).ToList();
    }

    /// <summary>The stale rule. A source with checks off is never stale: nobody can act on it.</summary>
    private static bool Overdue(WatchSourceOut source, CoverageRow row, DateTime now, TimeSpan grace)
    {
        if (!source.Active) return false;
        if (row.NthSweepAt is not null && (row.LastOkAt is null || row.NthSweepAt > row.LastOkAt)) return true;
        if (row.LastOkAt is null) return false;
        return now - row.LastOkAt.Value > Cadence[source.CheckFrequency] + grace;
    }

    public Task<WatchSourceOut> Create(WatchSourceInput body, CancellationToken ct) => Create(body, caller.Actor, ct);

    /// <summary>Register a source as `actor`: the caller, or the library baseline's command, which registers the
    /// pages its records came from (D-118).</summary>
    public async Task<WatchSourceOut> Create(WatchSourceInput body, Actor actor, CancellationToken ct)
    {
        var name = Check.Text("name", body.Name, 1, 200);
        Check.Text("kind", body.Kind, 1, 80);
        var url = Check.OptionalUrl("url", body.Url) ?? "";
        var frequency = Check.OneOf("checkFrequency", body.CheckFrequency, Frequencies);
        var kind = await db.SourceKinds.FirstOrDefaultAsync(k => k.Key == body.Kind && k.Active, ct);
        if (kind is null)
        {
            var valid = await db.SourceKinds.Where(k => k.Active).OrderBy(k => k.SortOrder).ThenBy(k => k.Key).Select(k => k.Key).ToListAsync(ct);
            throw Problems.Of("unknown_key", $"Not a source_kind key: {body.Kind}. Valid keys: {string.Join(", ", valid)}.");
        }
        if (body.AuthorityId is { } authorityId && !await db.Authorities.AnyAsync(a => a.Id == authorityId, ct))
            throw Problems.Of("unknown_key", $"Not an authority of the library: {authorityId}. GET /authorities lists them.");
        if (await db.Sources.AnyAsync(s => s.Name == name, ct))
            throw Problems.Of("duplicate_key", "A source with this name is already registered. The registry is shared, so one name names one place; change the one that exists instead.");
        var source = new Source
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Url = url,
            KindId = kind.Id,
            AuthorityId = body.AuthorityId,
            CheckFrequency = frequency,
            Active = !(kind.Key == "standards_body" || OnAPublisherHost(url)),
        };
        await using (await WatchDoor.Open(db, ct))
        {
            db.Sources.Add(source);
            await auditor.Record(new AuditEntry("source.registered", "source", source.Id, source.Name,
                $"{actor.Label} registered a source for the agents to check.", After: Values(source), Actor: actor), ct);
        }
        return (await Out([source], ct))[0];
    }

    public async Task<WatchSourceOut> Update(Guid id, WatchSourcePatch body, CancellationToken ct)
    {
        var source = await db.Sources.AsTracking().FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw Problems.NotFound();
        var before = Values(source);
        if (body.Url is not null) source.Url = Check.Url("url", body.Url);
        if (body.CheckFrequency is not null) source.CheckFrequency = Check.OneOf("checkFrequency", body.CheckFrequency, Frequencies);
        if (body.Active is not null) source.Active = body.Active.Value;
        if (source.Active && OnAPublisherHost(source.Url))
            throw Problems.Of("validation_error", "This address is a standards publisher's, which no run reads until a lawyer has cleared its terms. Its checks stay off; the host leaves STANDARDS_PUBLISHER_HOSTS when they are cleared.");
        await using (await WatchDoor.Open(db, ct))
        {
            await auditor.Record(new AuditEntry("source.updated", "source", source.Id, source.Name,
                $"{caller.Label} changed a registered source.", Before: before, After: Values(source)), ct);
        }
        return (await Out([source], ct))[0];
    }

    /// <summary>
    /// One line of the coverage log against an open run of this principal. Every refusal comes
    /// before the write; a re-check past WATCH_RUN_MAX_RECHECKS is run_budget_exhausted (H41).
    /// </summary>
    public async Task RecordCheck(Guid runId, WatchSourceCheckInput body, CancellationToken ct)
    {
        Check.Text("sourceName", body.SourceName, 1, 300);
        Check.OneOf("status", body.Status, ["ok", "failed"]);
        Check.OneOf("kind", body.Kind, ["sweep", "recheck"]);
        if (body.SubjectType is not null) Check.OneOf("subjectType", body.SubjectType, ["instrument", "provision", "obligation"]);
        if (body.ItemsFound < 0) throw Problems.Invalid("itemsFound", "out_of_range", "itemsFound is 0 or more.");
        var run = await Runs.RequireOpen(db, caller, runId, ct);
        var source = await db.Sources.FirstOrDefaultAsync(s => s.Name == body.SourceName, ct)
                     ?? throw Problems.Of("unknown_source", $"Not a registered source: {body.SourceName}. GET /sources lists the ones a run may report on; an agent never registers one.");
        if (!source.Active)
            throw Problems.Of("source_inactive", $"{source.Name} is registered with its automated checks off, so no run reads it. A standards publisher stays that way until its terms allow an automated check.");
        var failed = body.Status == "failed";
        string subjectType;
        Guid? subjectId;
        if (body.Kind == "recheck")
        {
            if (body.SubjectType is null || body.SubjectId is null)
                throw Problems.Of("validation_error", "A re-check names the library record it re-checked, as `subjectType` and `subjectId`.");
            (subjectType, subjectId) = (body.SubjectType, body.SubjectId);
        }
        else
        {
            if (body.SubjectType is not null || body.SubjectId is not null)
                throw Problems.Of("validation_error", "A sweep looks for new documents and names no library record. Send `kind` 'recheck' to log a re-check of one.");
            (subjectType, subjectId) = ("", null);
        }
        if (failed && string.IsNullOrEmpty(body.Error)) throw Problems.Of("validation_error", "A failed check says what went wrong.");
        if (!failed && !string.IsNullOrEmpty(body.Error)) throw Problems.Of("validation_error", "A check that succeeded carries no error.");
        await using (await WatchDoor.Open(db, ct))
        {
            if (body.Kind == "recheck")
                await Runs.Spend(db, run.Id, () => db.SourceChecks.CountAsync(c => c.AgentRunId == run.Id && c.Kind == "recheck", ct),
                    settings.WatchRunMaxRechecks, "re-check", "re-checks", ct);
            var check = new SourceCheck
            {
                Id = Guid.CreateVersion7(),
                SourceId = source.Id,
                AgentRunId = run.Id,
                CheckedAt = (body.CheckedAt ?? clock.GetUtcNow().UtcDateTime).ToUniversalTime(),
                Status = body.Status,
                ItemsFound = failed ? 0 : body.ItemsFound ?? 0,
                Error = body.Error ?? "",
                Kind = body.Kind,
                SubjectType = subjectType,
                SubjectId = subjectId,
            };
            db.SourceChecks.Add(check);
            await auditor.Record(new AuditEntry("source_check.logged", "source_check", check.Id, source.Name,
                $"{caller.Label} logged a {body.Kind} of a source.",
                After: new { source = source.Name, status = check.Status, kind = check.Kind, itemsFound = check.ItemsFound, agentRunId = run.Id }), ct);
        }
    }

    /// <summary>Whether an address is on a STANDARDS_PUBLISHER_HOSTS host or a subdomain of one (D-45).</summary>
    private bool OnAPublisherHost(string url)
    {
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant().TrimEnd('.') : "";
        return host.Length > 0 && settings.StandardsPublisherHosts.Any(listed => host == listed || host.EndsWith("." + listed, StringComparison.Ordinal));
    }

    private static object Values(Source s) => new { name = s.Name, url = s.Url.Length == 0 ? null : s.Url, checkFrequency = s.CheckFrequency, active = s.Active };

    private async Task<List<WatchSourceOut>> Out(List<Source> sources, CancellationToken ct)
    {
        var order = await WatchRead.LanguageOrder(db, caller, ct);
        var kinds = await WatchRead.Refs(db, WatchRead.SourceKind, sources.Select(s => s.KindId), order, ct);
        return sources.Select(s => new WatchSourceOut(s.Id, s.Name, WatchRead.Blank(s.Url), kinds[s.KindId], s.AuthorityId, s.CheckFrequency, s.Active)).ToList();
    }
}
