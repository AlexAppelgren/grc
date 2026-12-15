using System.Text.RegularExpressions;
using Npgsql;

namespace ComplianceWatch.Platform.Db;

/// <summary>
/// Applies db/migrations/NNNN_name.sql in order, each in its own transaction, as the
/// migrator role, and records it in schema_migration. The schema is plain reviewed SQL so
/// the triggers, check constraints and functions that enforce the invariants are read
/// where they are written (ADR 0071). A file that was applied is never edited: a change is
/// a new file.
///
/// A migration may run as long as it needs: no command timeout. It waits a few seconds at
/// most for a lock the running app holds and then fails, so a schema change never queues
/// every request behind it; the deploy is run again. A file that sets its own lock_timeout
/// has it for itself.
///
/// A file whose first line is <c>-- no-transaction</c> runs outside a transaction, for what
/// PostgreSQL refuses inside one (CREATE INDEX CONCURRENTLY). Its statements run one at a
/// time, each ending with a semicolon at the end of a line, so it holds plain statements and
/// no function body. It is marked applied after the last one: write it so that it can run
/// again from the top after a failure (DROP INDEX CONCURRENTLY IF EXISTS first).
/// </summary>
public static partial class Migrator
{
    public static string MigrationsDirectory =>
        Path.Combine(AppContext.BaseDirectory, "db", "migrations");

    public const string NoTransaction = "-- no-transaction";

    public static async Task<IReadOnlyList<string>> Migrate(string migratorUrl, bool iamAuth, string? directory = null, string serverCa = "",
        int lockTimeoutSeconds = 5, CancellationToken ct = default)
    {
        await using var dataSource = Database.DataSource(migratorUrl, iamAuth, serverCa);
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using (var create = new NpgsqlCommand(
            "CREATE TABLE IF NOT EXISTS schema_migration (name text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now())", conn))
            await create.ExecuteNonQueryAsync(ct);
        // One migrator at a time: two deploys starting together must not interleave files.
        // It waits for the other migrator as long as that one runs.
        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_lock(727001)", conn) { CommandTimeout = 0 })
            await lockCmd.ExecuteNonQueryAsync(ct);

        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using (var read = new NpgsqlCommand("SELECT name FROM schema_migration", conn))
        await using (var reader = await read.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) applied.Add(reader.GetString(0));

        var done = new List<string>();
        foreach (var file in Directory.GetFiles(directory ?? MigrationsDirectory, "*.sql").OrderBy(f => f, StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (applied.Contains(name)) continue;
            var sql = await File.ReadAllTextAsync(file, ct);
            // Before each file, because a file may set its own (the baseline does).
            await using (var patience = new NpgsqlCommand($"SET lock_timeout = '{lockTimeoutSeconds}s'", conn))
                await patience.ExecuteNonQueryAsync(ct);
            var alone = sql.StartsWith(NoTransaction, StringComparison.Ordinal);
            await using var tx = alone ? null : await conn.BeginTransactionAsync(ct);
            // Several statements in one command share a transaction, so a no-transaction file is sent one statement at a time.
            foreach (var statement in alone ? StatementEnd().Split(sql).Where(part => part.Trim().Length > 0) : [sql])
            {
                await using var apply = new NpgsqlCommand(statement, conn, tx) { CommandTimeout = 0 };
                await apply.ExecuteNonQueryAsync(ct);
            }
            await using (var mark = new NpgsqlCommand("INSERT INTO schema_migration (name) VALUES (@n)", conn, tx))
            {
                mark.Parameters.AddWithValue("n", name);
                await mark.ExecuteNonQueryAsync(ct);
            }
            if (tx is not null) await tx.CommitAsync(ct);
            done.Add(name);
        }
        await using (var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(727001)", conn))
            await unlock.ExecuteNonQueryAsync(ct);
        return done;
    }

    [GeneratedRegex(@";[ \t]*\r?$", RegexOptions.Multiline)]
    private static partial Regex StatementEnd();
}
