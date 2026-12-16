using System.Text.Json;
using System.Text.Json.Nodes;
using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Modules.Collab;
using ComplianceWatch.Platform.Adapters;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Db;
using ComplianceWatch.Platform.Jobs;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace ComplianceWatch.Modules.Search;

/// <summary>
/// A library door (ADR 0058): the trigger on a library table accepts a write only while the
/// transaction names a door the table admits. Opened for one piece of work, then the door the
/// transaction had before is put back: nothing else rides through this one, and an approval that
/// moves the index goes on through its own.
/// </summary>
public static class Door
{
    public static async Task<T> Through<T>(AppDb db, string door, Func<Task<T>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A library door opens inside a transaction");
        var before = await db.Query<string>("SELECT coalesce(current_setting('cw.library_door', true), '') AS \"Value\"").SingleAsync(ct);
        await db.Execute("SELECT set_config('cw.library_door', @door, true)", ct, ("door", door));
        try { return await work(); }
        finally { await db.Execute("SELECT set_config('cw.library_door', @door, true)", CancellationToken.None, ("door", before)); }
    }
}

/// <summary>
/// The search index (search/indexing.py, search/sources.py; SRC-01, SRC-02, D-10): one chunk
/// per obligation version per summary language, per provision version per text language, and
/// per content language for an active registered change. The title is the citation line, so
/// an identifier is won by the keyword leg; validity is copied so "as of" needs no join. Shared
/// records only (private skipped). Writes compare before they write, so a replay rewrites
/// nothing; a changed text loses its vector and the embedder refills it. Never a chunk's text
/// in a log or an event.
/// </summary>
public sealed class SearchIndex(AppDb db, IEmbedder embedder, SearchSettings settings, TimeProvider clock, ILogger<SearchIndex> log, Auditor auditor)
    : Proposals.IProposalIndex
{
    public const string Rebuilt = "search.index_rebuilt";
    private const int RebuildBatch = 200;

    // An approval moves the index with the library, in its own transaction (SRC-02). The vectors follow from the worker.
    Task Proposals.IProposalIndex.Obligations(IReadOnlyCollection<Guid> obligationIds, CancellationToken ct) => ReindexObligations(obligationIds, ct);

    Task Proposals.IProposalIndex.Provision(Guid provisionId, CancellationToken ct) => ReindexProvision(provisionId, ct);

    /// <summary>
    /// Rebuilds the whole index from the library (SRC-01), after a seed or a change to how a chunk is
    /// built. Safe to run any time and twice: only what differs is written and embeddings are kept.
    /// Each piece (a batch of obligations, a provision, a change) commits on its own, so the rebuild
    /// holds no row for longer than one piece takes and an approval that moves the same record waits
    /// that long at most; a search meanwhile reads an index part rebuilt. Then one audit row with the
    /// counts, whose outbox event has the worker fill the owed embeddings.
    /// </summary>
    public async Task<Counts> ReindexAll(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) throw new InvalidOperationException("A rebuild commits as it goes, so it runs outside a transaction");
        var total = new Counts(0, 0, 0, 0);
        async Task Add(Task<Counts> written)
        {
            var c = await written;
            total = new Counts(total.Created + c.Created, total.Updated + c.Updated, total.Unchanged + c.Unchanged, total.Deleted + c.Deleted);
            // Each piece is saved; nothing it tracked is needed after it.
            db.ChangeTracker.Clear();
        }
        foreach (var batch in (await db.Obligations.OrderBy(o => o.Id).Select(o => o.Id).ToListAsync(ct)).Chunk(RebuildBatch)) await Add(ReindexObligations(batch, ct));
        foreach (var id in await db.Provisions.OrderBy(p => p.Id).Select(p => p.Id).ToListAsync(ct)) await Add(ReindexProvision(id, ct));
        foreach (var id in await db.RegulatoryChanges.OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(ct)) await Add(ReindexChange(id, ct));
        await db.InTransaction(() => auditor.Record(new AuditEntry(Rebuilt, "search_index", null, "The search index",
            $"Rebuilt the search index from the library: {total.Created} written, {total.Updated} rewritten, {total.Unchanged} unchanged, {total.Deleted} removed.",
            After: new { created = total.Created, updated = total.Updated, unchanged = total.Unchanged, deleted = total.Deleted }, Actor: Actor.System("search_index")), ct), ct);
        return total;
    }

    public sealed record Chunk(Guid SourceId, string Lang, string Title, string Body, string Path, DateOnly? ValidFrom, DateOnly? ValidTo, string Metadata);

    public sealed record Counts(int Created, int Updated, int Unchanged, int Deleted);

    private static string Meta(Guid? instrumentId, Guid? obligationId, string? regime, bool? binding, IEnumerable<Guid> termIds, string? jurisdiction, string? dutyType, string? authority) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["instrument_id"] = instrumentId, ["obligation_id"] = obligationId, ["regime"] = regime, ["binding"] = binding,
            ["term_ids"] = termIds.ToList(), ["jurisdiction"] = jurisdiction, ["duty_type"] = dutyType, ["authority"] = authority,
        });

    private static string Citation(string officialRef, string refLabel, string text)
    {
        var citation = string.Join(' ', new[] { officialRef, refLabel }.Where(p => p.Length > 0));
        return text.Length > 0 ? $"{citation} — {text}" : citation;
    }

    private static string PathOf(string officialRef, string refLabel) => string.Join(" > ", new[] { officialRef, refLabel }.Where(p => p.Length > 0));

    /// <summary>The draft a correction replaced before anyone could read it: the next version began on or before this one.</summary>
    private static bool SupersededAtBirth(DateOnly? start, bool hasNext, DateOnly? nextStart) =>
        hasNext && (nextStart is null || (start is { } s && nextStart <= s));

    private static DateOnly? InForceUntil(DateOnly? start, DateOnly? nextStart) =>
        nextStart is null || (start is { } s && nextStart <= s) ? null : nextStart.Value.AddDays(-1);

    public async Task<Counts> ReindexObligations(IReadOnlyCollection<Guid> obligationIds, CancellationToken ct)
    {
        var ids = obligationIds.ToList();
        var obligations = await db.Obligations.Where(o => ids.Contains(o.Id)).Select(o => new
        {
            o.Id, o.RefLabel, o.Private, InstrumentPrivate = o.Instrument.Private, o.InstrumentId, o.Instrument.OfficialRef, Regime = o.Instrument.Regime.Key,
            o.Instrument.Binding, Jurisdiction = o.Instrument.Jurisdiction.Key, DutyType = o.DutyType.Key,
            Terms = o.ObligationTerms.Select(t => t.TermId).ToList(),
            Versions = o.ObligationVersions.OrderBy(v => v.VersionNumber).Select(v => new { v.Id, v.EffectiveFrom }).ToList(),
        }).ToListAsync(ct);
        // The translations are read on their own: one row per language, never a single navigation.
        var titles = (await db.ObligationTitles.Where(t => ids.Contains(t.ObligationId)).Select(t => new { t.ObligationId, t.LanguageId, t.Text, t.IsOriginal }).ToListAsync(ct))
            .ToLookup(t => t.ObligationId);
        var versionIds = obligations.SelectMany(o => o.Versions.Select(v => v.Id)).ToList();
        var summaries = (await db.ObligationSummaries.Where(s => versionIds.Contains(s.VersionId)).OrderBy(s => s.LanguageId).Select(s => new { s.VersionId, s.LanguageId, s.Text }).ToListAsync(ct))
            .ToLookup(s => s.VersionId);
        var sourceIds = versionIds;
        var chunks = new List<Chunk>();
        foreach (var o in obligations.Where(o => !o.Private && !o.InstrumentPrivate))
        {
            var meta = Meta(o.InstrumentId, o.Id, o.Regime, o.Binding, o.Terms, o.Jurisdiction, o.DutyType, null);
            var own = titles[o.Id].ToList();
            var original = own.FirstOrDefault(t => t.IsOriginal)?.Text ?? "";
            for (var i = 0; i < o.Versions.Count; i++)
            {
                var v = o.Versions[i];
                var next = i + 1 < o.Versions.Count ? o.Versions[i + 1] : null;
                if (SupersededAtBirth(v.EffectiveFrom, next is not null, next?.EffectiveFrom)) continue;
                var until = InForceUntil(v.EffectiveFrom, next?.EffectiveFrom);
                foreach (var s in summaries[v.Id])
                {
                    var title = own.FirstOrDefault(t => t.LanguageId == s.LanguageId)?.Text is { Length: > 0 } translated ? translated : original;
                    chunks.Add(new Chunk(v.Id, s.LanguageId, Citation(o.OfficialRef, o.RefLabel, title), s.Text, PathOf(o.OfficialRef, o.RefLabel), v.EffectiveFrom, until, meta));
                }
            }
        }
        return await Write("obligation_version", sourceIds, chunks, ct);
    }

    public async Task<Counts> ReindexProvision(Guid provisionId, CancellationToken ct)
    {
        var p = await db.Provisions.Where(x => x.Id == provisionId).Select(x => new
        {
            x.RefLabel, x.Heading, x.Path, x.InstrumentId, x.Instrument.OfficialRef, x.Instrument.Private, Regime = x.Instrument.Regime.Key, x.Instrument.Binding,
            Jurisdiction = x.Instrument.Jurisdiction.Key,
            Versions = x.ProvisionVersions.OrderBy(v => v.VersionNumber).Select(v => new { v.Id, v.EffectiveFrom, v.EffectiveTo }).ToList(),
        }).FirstOrDefaultAsync(ct);
        if (p is null) return await Write("provision_version", [], [], ct);
        var sourceIds = p.Versions.Select(v => v.Id).ToList();
        var texts = (await db.ProvisionTexts.Where(t => sourceIds.Contains(t.VersionId)).OrderBy(t => t.LanguageId).Select(t => new { t.VersionId, t.LanguageId, t.Text }).ToListAsync(ct))
            .ToLookup(t => t.VersionId);
        var chunks = new List<Chunk>();
        if (!p.Private)
        {
            var meta = Meta(p.InstrumentId, null, p.Regime, p.Binding, [], p.Jurisdiction, null, null);
            var path = p.Path is { Length: > 0 } ? p.Path : PathOf(p.OfficialRef, p.RefLabel);
            for (var i = 0; i < p.Versions.Count; i++)
            {
                var v = p.Versions[i];
                var next = i + 1 < p.Versions.Count ? p.Versions[i + 1] : null;
                if (SupersededAtBirth(v.EffectiveFrom, next is not null, next?.EffectiveFrom)) continue;
                var until = v.EffectiveTo ?? InForceUntil(v.EffectiveFrom, next?.EffectiveFrom);
                chunks.AddRange(texts[v.Id].Select(t => new Chunk(v.Id, t.LanguageId, Citation(p.OfficialRef, p.RefLabel, p.Heading), t.Text, path, v.EffectiveFrom, until, meta)));
            }
        }
        return await Write("provision_version", sourceIds, chunks, ct);
    }

    /// <summary>One chunk per content language while the change is active; none once withdrawn or superseded.</summary>
    public async Task<Counts> ReindexChange(Guid changeId, CancellationToken ct)
    {
        var c = await db.RegulatoryChanges.Where(x => x.Id == changeId).Select(x => new
        {
            x.Id, x.Status, x.Title, x.Summary, x.AuthorityLabel, x.PublishedOn,
            Authority = x.Authority == null ? null : x.Authority.Key, Jurisdiction = x.Authority == null ? null : x.Authority.Jurisdiction.Key,
            Terms = x.ChangeTerms.Where(t => t.TermId != null).OrderBy(t => t.TermId).Select(t => t.TermId!.Value).ToList(),
        }).FirstOrDefaultAsync(ct);
        if (c is null) return await Write("change", [], [], ct);
        if (c.Status != "active") return await Write("change", [c.Id], [], ct);
        var meta = Meta(null, null, null, null, c.Terms, c.Jurisdiction, null, c.Authority);
        return await Write("change", [c.Id], SearchLogic.Configs.Keys.Select(lang => new Chunk(c.Id, lang, c.Title, c.Summary, c.AuthorityLabel, c.PublishedOn, null, meta)).ToList(), ct);
    }

    /// <summary>Makes one record's chunks say what the library says and removes what it does not, through the index door.</summary>
    private Task<Counts> Write(string sourceType, IReadOnlyCollection<Guid> sourceIds, List<Chunk> chunks, CancellationToken ct) => db.InTransaction(() =>
        Door.Through(db, "index", async () =>
        {
            var ids = sourceIds.ToList();
            var existing = await db.SearchChunks.AsTracking().Where(c => c.SourceType == sourceType && ids.Contains(c.SourceId)).ToListAsync(ct);
            var wanted = chunks.ToDictionary(c => (c.SourceId, c.Lang));
            var stale = existing.Where(e => !wanted.ContainsKey((e.SourceId, e.Lang))).ToList();
            int created = 0, updated = 0;
            foreach (var chunk in chunks)
            {
                var row = existing.FirstOrDefault(e => e.SourceId == chunk.SourceId && e.Lang == chunk.Lang);
                if (row is null)
                {
                    db.SearchChunks.Add(new SearchChunk
                    {
                        Id = Guid.CreateVersion7(), SourceType = sourceType, SourceId = chunk.SourceId, Lang = chunk.Lang, Title = chunk.Title, Body = chunk.Body,
                        HierarchyPath = chunk.Path, ValidFrom = chunk.ValidFrom, ValidTo = chunk.ValidTo, Metadata = chunk.Metadata, EmbeddingModel = "", EmbeddingVersion = "",
                    });
                    created++;
                }
                else if (row.Title != chunk.Title || row.Body != chunk.Body || row.HierarchyPath != chunk.Path || row.ValidFrom != chunk.ValidFrom || row.ValidTo != chunk.ValidTo
                         || !JsonNode.DeepEquals(JsonNode.Parse(row.Metadata), JsonNode.Parse(chunk.Metadata)))
                {
                    (row.Title, row.Body, row.HierarchyPath, row.ValidFrom, row.ValidTo, row.Metadata) = (chunk.Title, chunk.Body, chunk.Path, chunk.ValidFrom, chunk.ValidTo, chunk.Metadata);
                    // The vector was made from text this chunk no longer holds; the embedder refills it.
                    (row.Embedding, row.EmbeddingModel, row.EmbeddingVersion, row.EmbeddedAt) = (null, "", "", null);
                    updated++;
                }
            }
            db.SearchChunks.RemoveRange(stale);
            await db.SaveChangesAsync(ct);
            return new Counts(created, updated, chunks.Count - created - updated, stale.Count);
        }, ct), ct);

    /// <summary>
    /// Fills at most one batch of owed embeddings (SEARCH_EMBED_BATCH_SIZE). One embedder at a time, by a
    /// session lock that is tried, never waited for: a delivery and the sweep never pay twice for the same
    /// chunks, and the one that finds it held leaves the backlog to the one that holds it. The model is asked
    /// with no transaction open and no chunk locked, so an approval that rewrites a chunk never waits on the
    /// model; a vector is stored only on a chunk still owed whose words are still the ones embedded. Shared
    /// chunks only: an organisation's own record never reaches a model. Answers how many it stored, or null
    /// when another embedder holds the lock.
    /// </summary>
    public async Task<int?> EmbedBatch(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) throw new InvalidOperationException("The embedder asks the model outside a transaction");
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            if (!await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_lock(hashtext({EmbedLock})) AS \"Value\"").SingleAsync(ct)) return null;
            try { return await EmbedHeld(ct); }
            finally { await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock(hashtext({EmbedLock}))", CancellationToken.None); }
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private const string EmbedLock = "search.embed";

    private async Task<int> EmbedHeld(CancellationToken ct)
    {
        var owed = await db.SearchChunks.FromSql($"SELECT * FROM search_chunk WHERE embedding IS NULL AND NOT private ORDER BY id LIMIT {settings.EmbedBatchSize}")
            .Select(c => new { c.Id, Text = c.Title + "\n\n" + c.Body }).ToListAsync(ct);
        if (owed.Count == 0) return 0;
        // The same words are embedded once: a change holds one chunk per content language, all alike.
        var asked = owed.Select(c => c.Text).Distinct().ToList();
        Dictionary<string, Vector> vectors;
        try
        {
            vectors = asked.Zip(await embedder.Embed(asked, "RETRIEVAL_DOCUMENT", ct)).ToDictionary(p => p.First, p => new Vector(p.Second));
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // A model that is down takes no delivery with it: the chunks stay owed, found by their words, and the
            // sweep asks again. Only the kind of failure is logged, never a chunk's text.
            log.LogWarning("search chunks not embedded, left to the sweep: {Chunks} chunks, {Error}", owed.Count, e.GetType().Name);
            return 0;
        }
        var ids = owed.Select(c => c.Id).ToArray();
        var now = clock.GetUtcNow().UtcDateTime;
        var stored = await db.InTransaction(async () =>
        {
            var rows = await db.SearchChunks.FromSql($"SELECT * FROM search_chunk WHERE id = ANY({ids}) AND embedding IS NULL FOR UPDATE").AsTracking().ToListAsync(ct);
            var still = rows.Where(r => vectors.ContainsKey($"{r.Title}\n\n{r.Body}")).ToList();
            foreach (var row in still) (row.Embedding, row.EmbeddingModel, row.EmbeddedAt) = (vectors[$"{row.Title}\n\n{row.Body}"], embedder.Model, now);
            await Door.Through(db, "index", async () => await db.SaveChangesAsync(ct), ct);
            return still.Count;
        }, ct);
        db.ChangeTracker.Clear();
        log.LogInformation("search chunks embedded: {Chunks}", stored);
        return stored;
    }
}

/// <summary>
/// The search app's outbox consumers (search/tasks.py): an applied obligation version is
/// re-chunked and a batch embedded; a full rebuild embeds; a registered or updated change is
/// re-chunked from the watch's own events. Idempotent: a replay finds nothing owing. The batch is
/// embedded on a scope of its own, outside the delivery's transaction, so the delivery holds
/// nothing while the model answers.
/// </summary>
public sealed class IndexHandler(AppDb db, SearchIndex index, IServiceScopeFactory scopes) : IOutboxHandler
{
    public const string VersionApplied = "obligation.version_applied";
    public const string IndexRebuilt = SearchIndex.Rebuilt;
    private static readonly string[] ChangeTopics = ["change.registered", "change.updated", "regulatory_change.facts_updated"];

    public IReadOnlyCollection<string> Topics { get; } = [VersionApplied, IndexRebuilt, .. ChangeTopics];

    public async Task Handle(OutboxEvent evt, CancellationToken ct)
    {
        var subject = await db.AuditEvents.Where(a => a.Id == evt.AuditEventId).Select(a => a.SubjectId).SingleAsync(ct);
        if (ChangeTopics.Contains(evt.Topic))
        {
            if (subject is { } change) await index.ReindexChange(change, ct);
            return;
        }
        if (evt.Topic == VersionApplied && subject is { } obligation) await index.ReindexObligations([obligation], ct);
        using var own = scopes.CreateScope();
        await own.ServiceProvider.GetRequiredService<SearchIndex>().EmbedBatch(ct);
    }
}

/// <summary>The embedding sweep, every SEARCH_EMBED_SWEEP_INTERVAL_S: fills what the index still owes, a batch at a time,
/// and starts no batch once SEARCH_EMBED_SWEEP_MAX_S have passed, so a large backlog never holds the worker's other jobs.
/// The next run goes on where this one stopped. While another embedder (a delivery) holds the lock, the sweep waits
/// and tries again within its time, so a backlog never waits a whole interval behind one delivery's batch.</summary>
public sealed class EmbedSweep(SearchIndex index, SearchSettings settings, TimeProvider clock) : IScheduledJob
{
    public string Name => "search.embed_backlog";
    public TimeSpan Every => TimeSpan.FromSeconds(settings.EmbedSweepSeconds);

    public async Task Run(CancellationToken ct)
    {
        var until = clock.GetUtcNow().AddSeconds(settings.EmbedSweepMaxSeconds);
        while (clock.GetUtcNow() < until)
        {
            var stored = await index.EmbedBatch(ct);
            if (stored == 0) return;
            if (stored is null) await Task.Delay(BusyWait, ct);
        }
    }

    // How long the sweep waits before it asks again for the lock another embedder holds: one batch is short.
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(1);
}

/// <summary>`ComplianceWatch.Api reindex-library` (manage.py reindex_library): rebuilds the search index from the
/// library and says what it wrote. The worker embeds what the rebuild left owing.</summary>
public static class ReindexLibraryCommand
{
    public static async Task<int> Run(IServiceProvider services, TextWriter output, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var counts = await scope.ServiceProvider.GetRequiredService<SearchIndex>().ReindexAll(ct);
        output.WriteLine($"search index rebuilt: {counts.Created} written, {counts.Updated} rewritten, {counts.Unchanged} unchanged, {counts.Deleted} removed");
        return 0;
    }
}
