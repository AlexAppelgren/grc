using System.Text.Json;
using ComplianceWatch.Data;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Db;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ComplianceWatch.Seed;

/// <summary>
/// One person of the E2E roster (Seed/e2e-logins.json), under the name the journeys sign them in
/// by. A person who is not seeded exists only at the identity provider.
/// </summary>
internal sealed record E2ELogin(
    Guid Id, Guid Oid, string Email, string Name, string Title,
    IReadOnlyList<string> Roles, IReadOnlyList<string> PlatformRoles, string Locale,
    bool Deactivated = false, bool Seeded = true);

/// <summary>The roster, each person by their key: the one list the seed and the journeys both read.</summary>
internal sealed record E2ERoster(IReadOnlyDictionary<string, E2ELogin> Logins);

/// <summary>
/// The E2E seed of the SEB edition (CLAUDE.md section 11, docs/seb/SPEC.md section 12 step 4),
/// ported from backend/apps/shared/e2e_seed.py and reduced to one organisation: the people of
/// the roster under the Entra object ids the test identity provider signs them in with, their
/// roles, the organisation's units, products, teams and regulatory scope, the prototype's
/// library through the seed door the way 0002 writes reference rows, the changes and cases the
/// home screens read, the register, and feedback.
///
/// Idempotent and deterministic: fixed ids, inserts that change nothing when the row is there,
/// one audit row per seeded record, written by <see cref="Auditor"/> in the same transaction.
/// Clocks anchor to the organisation's local date at a fixed wall time, and a run that would
/// cross local midnight is refused before anything is written, because every date-anchored
/// journey would then assert a day after the seed.
///
/// Refused unless E2E_MODE is on outside production. Runs as the migrator (the schema owner),
/// as the Django seed and the migrations do.
/// </summary>
public static partial class E2ESeed
{
    private static readonly TimeOnly WallTime = new(9, 0);
    private static readonly Actor SeedActor = Actor.System("seed-e2e");
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static async Task<IReadOnlyDictionary<string, int>> Run(Settings settings, TimeProvider clock, IConfiguration config)
    {
        if (!settings.E2EMode || settings.IsProduction)
            throw new InvalidOperationException("seed-e2e refuses to run without E2E_MODE or in production: test data never lands where SEB's own could live");

        await using var dataSource = Platform.Db.Database.DataSource(settings.MigratorDatabaseUrl, settings.DbIamAuth);
        var options = new DbContextOptionsBuilder<AppDb>().UseNpgsql(dataSource, o => o.UseVector()).Options;
        await using var db = new AppDb(options);
        await using var tx = await db.Database.BeginTransactionAsync();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var sql = new SeedSql(connection, (NpgsqlTransaction)tx.GetDbTransaction());

        var timezone = await sql.Scalar<string>("SELECT timezone FROM organisation");
        var runMinutes = int.TryParse(config["run-minutes"] ?? config["E2E_RUN_MINUTES"], out var minutes) ? minutes : 30;
        var seed = new Context(sql, new Auditor(db, Caller.Anonymous, new HttpContextAccessor(), clock), clock, TimeZoneInfo.FindSystemTimeZoneById(timezone), Roster());
        seed.RefuseAcrossMidnight(runMinutes);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        counts["people"] = await SeedPeople(seed);
        counts["footprint_terms"] = await SeedFootprint(seed);
        counts["organisation_rows"] = await SeedOrganisation(seed);
        foreach (var (name, count) in await SeedLibrary(seed)) counts[name] = count;
        counts["changes"] = await SeedChanges(seed);
        counts["cases"] = await SeedCases(seed);
        counts["watch_changes"] = await SeedWatch(seed);
        counts["register_entries"] = await SeedRegister(seed);
        counts["feedback"] = await SeedFeedback(seed);
        counts["library_journey_records"] = await SeedLibraryJourneys(seed);
        counts["large_regulation_obligations"] = await SeedLargeRegulation(seed);
        counts["waiting_proposals"] = await SeedProposals(seed);
        counts["taxonomy_journey_records"] = await SeedTaxonomy(seed);
        counts["admin_rows"] = await SeedAdmin(seed);
        counts["case_journeys"] = await SeedCaseJourneys(seed, settings);
        counts["register_standard"] = await SeedRegisterStandard(seed);
        counts["collab_rows"] = await SeedCollab(seed);
        counts["agent_rows"] = await SeedAgents(seed);
        await tx.CommitAsync();
        return counts;
    }

    /// <summary>The roster the journeys read too (frontend/tests/e2e/support/sign-in.ts).</summary>
    internal static E2ERoster Roster()
    {
        using var stream = typeof(E2ESeed).Assembly.GetManifestResourceStream("ComplianceWatch.Seed.e2e-logins.json")
            ?? throw new InvalidOperationException("seed-e2e: the roster is not embedded");
        return JsonSerializer.Deserialize<E2ERoster>(stream, Json) ?? throw new InvalidOperationException("seed-e2e: empty roster");
    }

    internal static JsonDocument PrototypeData()
    {
        using var stream = typeof(E2ESeed).Assembly.GetManifestResourceStream("ComplianceWatch.Seed.prototype_data.json")
            ?? throw new InvalidOperationException("seed-e2e: the prototype data is not embedded");
        return JsonDocument.Parse(stream);
    }

    /// <summary>What every part of the seed shares: the writer, the auditor, the clock anchor and the people.</summary>
    internal sealed class Context(SeedSql sql, Auditor auditor, TimeProvider clock, TimeZoneInfo zone, E2ERoster roster)
    {
        public SeedSql Sql { get; } = sql;
        public E2ERoster Roster { get; } = roster;
        public DateTime Now { get; } = clock.GetUtcNow().UtcDateTime;
        /// <summary>The organisation's local date today.</summary>
        public DateOnly Today { get; } = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, zone));

        public Guid Person(string key) => Roster.Logins.TryGetValue(key, out var login) && login.Seeded
            ? login.Id
            : throw new InvalidOperationException($"seed-e2e: no seeded person \"{key}\" in Seed/e2e-logins.json");

        /// <summary>A plain date `days` from the local today.</summary>
        public DateOnly Day(int days) => Today.AddDays(days);

        /// <summary>`days` from the local today at the seed's wall time, as UTC.</summary>
        public DateTime At(int days) => TimeZoneInfo.ConvertTimeToUtc(Today.AddDays(days).ToDateTime(WallTime), zone);

        /// <summary>A local date of the prototype at midnight, as UTC: when the prototype says a record was verified.</summary>
        public DateTime Midnight(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone);

        /// <summary>Tuesday of the local week at the wall time: inside the running week's briefing (HOM-S1).</summary>
        public DateTime ThisWeek()
        {
            var monday = Today.AddDays(-(((int)Today.DayOfWeek + 6) % 7));
            return TimeZoneInfo.ConvertTimeToUtc(monday.AddDays(1).ToDateTime(WallTime), zone);
        }

        public void RefuseAcrossMidnight(int runMinutes)
        {
            var end = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now.AddMinutes(runMinutes), zone));
            if (end != Today)
                throw new InvalidOperationException($"seed-e2e refuses to start: a run of up to {runMinutes} minutes would cross local midnight in {zone.Id}, and every journey anchored to the local day would assert a day after the seed. Start after midnight, or pass --run-minutes for a shorter run.");
        }

        /// <summary>Inserts the row and, when it is new, its one audit row: ids, keys and dates, never typed text.</summary>
        public async Task<bool> Seeded(string table, Guid id, string title, object row, object? after = null)
        {
            if (!await Sql.Insert(table, row)) return false;
            await auditor.Record(new AuditEntry($"{table}.seeded", table, id, title, "Seeded for E2E journeys.", After: after, Actor: SeedActor));
            return true;
        }
    }
}
