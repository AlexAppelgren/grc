using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using ComplianceWatch.Data;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ComplianceWatch.Modules.Library;

/// <summary>Positional parameters for a raw query: every value from a caller goes through one, never into the text.</summary>
public sealed class SqlArgs
{
    private readonly List<object> values = [];
    public IReadOnlyList<object> Values => values;

    public string P(object? value)
    {
        values.Add(value ?? DBNull.Value);
        return $"${values.Count}";
    }
}

public static class RawSql
{
    /// <summary>Runs a query on the request's connection and transaction. The text is built from code constants only.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The text is built from constants; every caller value is a positional parameter.")]
    public static async Task<List<T>> Rows<T>(this AppDb db, string sql, IReadOnlyList<object> args, Func<DbDataReader, T> map, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await db.Database.OpenConnectionAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        foreach (var value in args) command.Parameters.Add(new NpgsqlParameter { Value = value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct)) rows.Add(map(reader));
        return rows;
    }

    public static Task<List<T>> Rows<T>(this AppDb db, string sql, Func<DbDataReader, T> map, CancellationToken ct, params object[] args) =>
        db.Rows(sql, args, map, ct);

    public static T? Get<T>(this DbDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? default : reader.GetFieldValue<T>(ordinal);
}

/// <summary>A scope term as the footprint verdict reads it.</summary>
public sealed record Term(Guid Id, string Key, string Dimension, int SortOrder, bool Active);

/// <summary>
/// How far past the shared library's facts one caller reads (ACC-02, ACC-04, ACC-07, D-57).
/// A person, and a machine that is not an agent access entry, reads everything. An agent
/// access entry is confined: shared records only, inside the organisation's regulatory scope
/// and inside its entry's departments and products; it reads the organisation's overlay and
/// tags only while <see cref="BankLayer"/>, and never on a record under a standard.
/// <see cref="OverlayShown"/> is the register's own gate for a person: register.read.
/// </summary>
public sealed record LibraryReader(bool Confined, Guid? EntryId, bool BankLayer, bool OverlayShown, IReadOnlyList<string> Order, DateOnly Today);

/// <summary>
/// What every library read shares: who reads, in which languages, the labels of list rows,
/// the scope of a record and the footprint verdict. One organisation: every caller reads the
/// organisation's own records beside the shared library, except an agent access entry.
/// </summary>
public sealed class LibraryCore(AppDb db, Caller caller, TimeProvider clock, LibrarySettings limits)
{
    public const string Fallback = "en";
    public LibrarySettings Limits => limits;
    public AppDb Db => db;

    private LibraryReader? reader;
    private Footprint? footprint;

    /// <summary>
    /// The library read gate (INV-03, AGT-02): a person holding library.read, or a machine
    /// holding the scope library:read. One gate cannot say both, so it lives here, as in Django.
    /// </summary>
    public async Task<LibraryReader> Reader(CancellationToken ct)
    {
        if (reader is not null) return reader;
        if (caller.Kind == CallerKind.Anonymous) throw Problems.Of("unauthenticated", "Sign in to continue.");
        if (caller.Kind == CallerKind.Machine ? !caller.HasScope(Permissions.Scopes.LibraryRead) : !caller.Has(Permissions.LibraryRead))
        {
            var needed = caller.Kind == CallerKind.Machine ? Permissions.Scopes.LibraryRead : Permissions.LibraryRead;
            throw new ProblemException(403, "permission_denied", "Your role does not allow this.") { RequiredPermission = needed };
        }
        var organisation = await db.Organisations.Select(o => new { o.Timezone, Language = o.DefaultLanguage == null ? null : o.DefaultLanguage.Key }).SingleAsync(ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(organisation.Timezone)).DateTime);
        var order = new List<string>();
        if (caller.IsPerson)
        {
            var locale = await db.AppUsers.Where(u => u.Id == caller.UserId).Select(u => u.Locale == null ? null : u.Locale.Key).FirstOrDefaultAsync(ct);
            if (locale is not null) order.Add(locale);
            if (organisation.Language is not null) order.Add(organisation.Language);
        }
        if (!order.Contains(Fallback)) order.Add(Fallback);
        if (caller.AgentAccessId is { } entry)
        {
            // The register's own gate for an entry: the scope tenant:read, and reach switched on
            // for the organisation and for the live entry (ACC-04, ACC-08, D-72).
            var reach = caller.HasScope(Permissions.Scopes.TenantRead)
                && await db.TenantReaches.AnyAsync(r => r.Enabled, ct)
                && await db.AgentAccesses.AnyAsync(a => a.Id == entry && a.Active && a.TenantReach, ct);
            return reader = new LibraryReader(true, entry, reach, true, order, today);
        }
        return reader = new LibraryReader(false, null, true, !caller.IsPerson || caller.Has(Permissions.RegisterRead), order, today);
    }

    // --- The scope of a record, in SQL (the twins of the C# scopes below) ---

    /// <summary>An instrument's own scope as uuid[]: its regime and, with <paramref name="reach"/>, the terms mirroring the jurisdictions its rules reach (D-28, D-29).</summary>
    public static string InstrumentScopeSql(string i, bool reach = true) =>
        $"ARRAY(SELECT st.id FROM taxonomy_term st WHERE st.id = {i}.regime_id"
        + (reach ? $" OR st.jurisdiction_id = {i}.jurisdiction_id OR st.jurisdiction_id IN (SELECT sj.id FROM jurisdiction sj WHERE sj.parent_id = {i}.jurisdiction_id)" : "")
        + ")";

    /// <summary>An obligation's own terms plus its instrument's scope as uuid[]; without jurisdiction terms when <paramref name="reach"/> is false.</summary>
    public static string ObligationScopeSql(string o, string i, bool reach = true) =>
        $"array_cat(ARRAY(SELECT sot.term_id FROM obligation_term sot "
        + (reach ? "" : "JOIN taxonomy_term sott ON sott.id = sot.term_id AND sott.jurisdiction_id IS NULL ")
        + $"WHERE sot.obligation_id = {o}.id), {InstrumentScopeSql(i, reach)})";

    /// <summary>The footprint rule (FP-01), with the organisation's guard read once per query.</summary>
    public static string InFootprintSql(string scope) =>
        $"taxonomy_scope_admits({scope}, (SELECT terms FROM taxonomy_footprint_guard()), (SELECT dimensions FROM taxonomy_footprint_guard()), (SELECT allowed FROM taxonomy_footprint_guard()))";

    /// <summary>
    /// The lists' one footprint filter (FP-03, FP-04): in is the working inventory, all lifts it,
    /// watched is only what the watched markets add. <paramref name="scope"/> builds the scope with or without reach.
    /// </summary>
    public static string ViewSql(string footprintFilter, Func<bool, string> scope, string i) => footprintFilter switch
    {
        "all" => "true",
        "in" => InFootprintSql(scope(true)),
        _ => $"NOT {InFootprintSql(scope(true))} AND {InFootprintSql(scope(false))} AND EXISTS (SELECT 1 FROM taxonomy_term wt WHERE "
             + $"(wt.jurisdiction_id = {i}.jurisdiction_id OR wt.jurisdiction_id IN (SELECT wj.id FROM jurisdiction wj WHERE wj.parent_id = {i}.jurisdiction_id)) "
             + "AND wt.jurisdiction_id IN (SELECT jurisdiction_id FROM watched_market))",
    };

    /// <summary>What a reader may address among rows aliased <paramref name="row"/> with scope <paramref name="scope"/>: everything, or for an entry the shared rows inside the footprint and its entry.</summary>
    public static string ReachSql(LibraryReader reader, string row, string scope, SqlArgs args) =>
        reader.Confined ? $"NOT {row}.private AND taxonomy_entry_admits({args.P(reader.EntryId)}, {scope})" : "true";

    public static string ReadableObligationsSql(LibraryReader reader, SqlArgs args) =>
        $"SELECT o.id FROM obligation o JOIN instrument i ON i.id = o.instrument_id WHERE {ReachSql(reader, "o", ObligationScopeSql("o", "i"), args)}";

    public static string ReadableInstrumentsSql(LibraryReader reader, SqlArgs args) =>
        $"SELECT i.id FROM instrument i WHERE {ReachSql(reader, "i", InstrumentScopeSql("i"), args)}";

    // --- The scope of a record, as the verdict reads it ---

    /// <summary>Each instrument's scope by dimension: its regime first, then the jurisdictions its rules reach, in the terms' order.</summary>
    public async Task<Dictionary<Guid, Dictionary<string, List<Term>>>> InstrumentScopes(Guid[] ids, CancellationToken ct)
    {
        var rows = await db.Rows("""
            SELECT i.id, t.id, t.key, d.key, t.sort_order, t.active, t.id = i.regime_id
            FROM instrument i
            JOIN taxonomy_term t ON t.id = i.regime_id OR t.jurisdiction_id = i.jurisdiction_id
                OR t.jurisdiction_id IN (SELECT j.id FROM jurisdiction j WHERE j.parent_id = i.jurisdiction_id)
            JOIN term_dimension d ON d.id = t.dimension_id
            WHERE i.id = ANY($1) ORDER BY t.sort_order, t.key
            """, r => (Instrument: r.GetGuid(0), Term: new Term(r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetBoolean(5)), Regime: r.GetBoolean(6)), ct, ids);
        var scopes = new Dictionary<Guid, Dictionary<string, List<Term>>>();
        foreach (var row in rows.Where(r => r.Regime)) scopes[row.Instrument] = new() { [row.Term.Dimension] = [row.Term] };
        foreach (var row in rows.Where(r => !r.Regime))
        {
            var scope = scopes.TryGetValue(row.Instrument, out var s) ? s : scopes[row.Instrument] = [];
            (scope.TryGetValue(row.Term.Dimension, out var list) ? list : scope[row.Term.Dimension] = []).Add(row.Term);
        }
        return scopes;
    }

    /// <summary>Each obligation's own terms plus its instrument's scope, grouped by dimension, each term once.</summary>
    public async Task<Dictionary<Guid, Dictionary<string, List<Term>>>> ObligationScopes(Guid[] ids, CancellationToken ct)
    {
        var own = await db.Rows("""
            SELECT ot.obligation_id, t.id, t.key, d.key, t.sort_order, t.active
            FROM obligation_term ot JOIN taxonomy_term t ON t.id = ot.term_id JOIN term_dimension d ON d.id = t.dimension_id
            WHERE ot.obligation_id = ANY($1) ORDER BY t.sort_order, t.key
            """, r => (Obligation: r.GetGuid(0), Term: new Term(r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetBoolean(5))), ct, ids);
        var byInstrument = await db.Obligations.Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, o.InstrumentId }).ToListAsync(ct);
        var inherited = await InstrumentScopes(byInstrument.Select(o => o.InstrumentId).Distinct().ToArray(), ct);
        var scopes = new Dictionary<Guid, Dictionary<string, List<Term>>>();
        foreach (var (obligation, term) in own)
        {
            var scope = scopes.TryGetValue(obligation, out var s) ? s : scopes[obligation] = [];
            (scope.TryGetValue(term.Dimension, out var list) ? list : scope[term.Dimension] = []).Add(term);
        }
        foreach (var row in byInstrument)
        {
            if (!inherited.TryGetValue(row.InstrumentId, out var instrumentScope)) continue;
            var scope = scopes.TryGetValue(row.Id, out var s) ? s : scopes[row.Id] = [];
            foreach (var (dimension, terms) in instrumentScope)
            {
                var carried = scope.TryGetValue(dimension, out var list) ? list : scope[dimension] = [];
                carried.AddRange(terms.Where(t => carried.All(c => c.Id != t.Id)));
            }
        }
        return scopes;
    }

    // --- The footprint verdict (FP-01, FP-03) ---

    private sealed record Footprint(
        Dictionary<string, HashSet<string>> Terms, HashSet<string> Restricting, HashSet<string> OptIn, List<(string Key, VocabRef Ref, int TermCount)> Dimensions);

    private async Task<Footprint> LoadFootprint(IReadOnlyList<string> order, CancellationToken ct)
    {
        if (footprint is not null) return footprint;
        var terms = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (dimension, key) in await db.Rows(
                     "SELECT d.key, t.key FROM footprint_term f JOIN taxonomy_term t ON t.id = f.term_id JOIN term_dimension d ON d.id = t.dimension_id",
                     r => (r.GetString(0), r.GetString(1)), ct))
            (terms.TryGetValue(dimension, out var set) ? set : terms[dimension] = new HashSet<string>(StringComparer.Ordinal)).Add(key);
        var dimensions = await db.Rows("""
            SELECT d.id, d.key, d.kind, d.restricts_footprint, (SELECT count(*) FROM taxonomy_term t WHERE t.dimension_id = d.id AND t.active)::int
            FROM term_dimension d WHERE d.active ORDER BY d.sort_order, d.key
            """, r => (Id: r.GetGuid(0), Key: r.GetString(1), Kind: r.Get<string>(2), Restricts: r.GetBoolean(3), Count: r.GetInt32(4)), ct);
        var labels = await Labels("term_dimension_label", "vocabulary_id", dimensions.Select(d => d.Id).ToArray(), ct);
        var optIn = dimensions.Where(d => d.Kind == "opt_in").Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        return footprint = new Footprint(
            terms,
            dimensions.Where(d => d.Restricts || d.Kind == "opt_in").Select(d => d.Key).ToHashSet(StringComparer.Ordinal),
            optIn,
            dimensions.Select(d => (d.Key, new VocabRef(d.Key, d.Kind, LibraryText.LabelOf(labels.GetValueOrDefault(d.Id)?.Texts ?? Empty, order, null, d.Key)), d.Count)).ToList());
    }

    /// <summary>
    /// What one record carries and why the footprint would hide it, in one place so a row and
    /// the record's own card never disagree (FP-01, FP-03). Every active dimension is listed.
    /// </summary>
    public async Task<(List<ScopeDimension> Carried, List<OutsideReason> Outside)> Verdict(
        Dictionary<string, List<Term>> scope, Dictionary<Guid, VocabRef> termRefs, IReadOnlyList<string> order, CancellationToken ct)
    {
        var fp = await LoadFootprint(order, ct);
        var carried = fp.Dimensions.Select(d =>
        {
            var terms = scope.GetValueOrDefault(d.Key, []);
            return new ScopeDimension(d.Ref, terms.Select(t => termRefs[t.Id]).ToList(), d.TermCount > 0 && terms.Count(t => t.Active) == d.TermCount);
        }).ToList();
        var outside = new List<OutsideReason>();
        foreach (var (dimension, terms) in scope)
        {
            if (terms.Count == 0 || !fp.Restricting.Contains(dimension)) continue;
            var inside = fp.Terms.TryGetValue(dimension, out var have) && have.Count > 0
                ? terms.Any(t => have.Contains(t.Key))
                : !fp.OptIn.Contains(dimension);
            var named = fp.Dimensions.FirstOrDefault(d => d.Key == dimension);
            if (!inside && named.Ref is not null) outside.Add(new OutsideReason(named.Ref, terms.Select(t => termRefs[t.Id]).ToList()));
        }
        return (carried, outside);
    }

    // --- Labels (VOC-01): every label row of a list, read once, resolved in the reader's languages ---

    private static readonly Dictionary<string, string> Empty = new(StringComparer.Ordinal);

    public sealed record LabelSet(Dictionary<string, string> Texts, string? Original);

    public async Task<Dictionary<Guid, LabelSet>> Labels(string labelTable, string foreignKey, Guid[] ids, CancellationToken ct)
    {
        var found = new Dictionary<Guid, LabelSet>();
        if (ids.Length == 0) return found;
        foreach (var (id, language, text, original) in await db.Rows(
                     $"SELECT {foreignKey}, language, text, is_original FROM {labelTable} WHERE {foreignKey} = ANY($1) ORDER BY language",
                     r => (r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetBoolean(3)), ct, ids))
        {
            var set = found.TryGetValue(id, out var s) ? s : found[id] = new LabelSet(new Dictionary<string, string>(StringComparer.Ordinal), null);
            set.Texts[language] = text;
            if (original) found[id] = set with { Original = language };
        }
        return found;
    }

    /// <summary>`{key, kind, label}` for each row of a list, from two queries however many records carry them.</summary>
    public async Task<Dictionary<Guid, VocabRef>> Refs(string table, IEnumerable<Guid> ids, IReadOnlyList<string> order, CancellationToken ct)
    {
        var distinct = ids.Distinct().ToArray();
        var terms = table == "taxonomy_term";
        var rows = await db.Rows($"SELECT id, key, {(terms ? "NULL::text" : "kind")} FROM {table} WHERE id = ANY($1)",
            r => (Id: r.GetGuid(0), Key: r.GetString(1), Kind: r.Get<string>(2)), ct, distinct);
        var labels = await Labels(table + "_label", terms ? "term_id" : "vocabulary_id", distinct, ct);
        return rows.ToDictionary(r => r.Id, r =>
        {
            var set = labels.GetValueOrDefault(r.Id);
            return new VocabRef(r.Key, r.Kind, LibraryText.LabelOf(set?.Texts ?? Empty, order, set?.Original, r.Key));
        });
    }

    /// <summary>The translation rows of a title, summary or text table, by the record they belong to, in language order.</summary>
    public async Task<Dictionary<Guid, List<TextRow>>> Texts(string table, string foreignKey, Guid[] ids, CancellationToken ct)
    {
        var found = new Dictionary<Guid, List<TextRow>>();
        if (ids.Length == 0) return found;
        foreach (var (id, row) in await db.Rows(
                     $"SELECT {foreignKey}, language_id, text, is_original, is_machine FROM {table} WHERE {foreignKey} = ANY($1) ORDER BY language_id",
                     r => (r.GetGuid(0), new TextRow(r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetBoolean(4))), ct, ids))
            (found.TryGetValue(id, out var list) ? list : found[id] = []).Add(row);
        return found;
    }

    public string ShortName(string shortName, string officialRef) => LibraryText.ShownShortName(shortName, officialRef, limits.ShortNameMaxWords);

    public static PartialDate? Date(DateOnly? value, string precision) => value is { } d ? new PartialDate(d, precision) : null;

    /// <summary>A record id from the path: a UUID, else 422 naming the field.</summary>
    public static Guid ParseId(string value, string field) =>
        Guid.TryParse(value, out var id) ? id : throw Problems.Invalid(field, "invalid", "Send the record's id as a UUID.");

    public const string NotFound = "There is nothing at this address in your organisation.";
}
