using ComplianceWatch.Platform.Db;
using Npgsql;

namespace ComplianceWatch.Tests;

/// <summary>Quality finding 14: how a migration file is applied, on a database of its own.</summary>
public sealed class MigratorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_migration_runs_as_long_as_it_needs_gives_up_on_a_held_lock_and_runs_outside_a_transaction_when_marked()
    {
        var name = $"cw_test_{Guid.NewGuid():N}";
        await TestApp.CreateDatabase(name);
        var files = Directory.CreateTempSubdirectory("cw-migrations-").FullName;
        try
        {
            // Every other command on this connection is given up after one second.
            var url = Database.ToConnectionString($"postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/{name}") + ";Command Timeout=1";
            Task<IReadOnlyList<string>> Migrate() => Migrator.Migrate(url, iamAuth: false, directory: files, lockTimeoutSeconds: 1, ct: Ct);

            await File.WriteAllTextAsync(Path.Combine(files, "9001_slow.sql"), "CREATE TABLE mig_probe (id int);\nSELECT pg_sleep(2);\n", Ct);
            Assert.Equal(["9001_slow"], await Migrate());

            // PostgreSQL refuses this inside a transaction, so the file fails and is not marked.
            var refused = Path.Combine(files, "9002_in_transaction.sql");
            await File.WriteAllTextAsync(refused, "CREATE INDEX CONCURRENTLY mig_probe_refused ON mig_probe (id);\n", Ct);
            Assert.Equal("25001", (await Assert.ThrowsAsync<PostgresException>(Migrate)).SqlState);
            File.Delete(refused);

            await File.WriteAllTextAsync(Path.Combine(files, "9003_index.sql"),
                $"{Migrator.NoTransaction}\nDROP INDEX CONCURRENTLY IF EXISTS mig_probe_id;\nCREATE INDEX CONCURRENTLY mig_probe_id\n    ON mig_probe (id); \n", Ct);
            Assert.Equal(["9003_index"], await Migrate());

            await using var holder = new NpgsqlConnection(url);
            await holder.OpenAsync(Ct);
            Assert.True(await Scalar<bool>(holder, "SELECT indisvalid FROM pg_index WHERE indexrelid = 'mig_probe_id'::regclass"));
            Assert.Equal(0L, await Scalar<long>(holder, "SELECT count(*) FROM schema_migration WHERE name = '9002_in_transaction'"));

            // The running app holds a lock: the migration gives up instead of queueing every request behind it.
            await File.WriteAllTextAsync(Path.Combine(files, "9004_alter.sql"), "ALTER TABLE mig_probe ADD COLUMN note text;\n", Ct);
            await using (var held = await holder.BeginTransactionAsync(Ct))
            {
                await Scalar<object?>(holder, "LOCK TABLE mig_probe IN ACCESS EXCLUSIVE MODE");
                Assert.Equal("55P03", (await Assert.ThrowsAsync<PostgresException>(Migrate)).SqlState);
            }
            Assert.Equal(["9004_alter"], await Migrate());
            Assert.Empty(await Migrate());
        }
        finally
        {
            Directory.Delete(files, recursive: true);
            await TestApp.DropDatabase(name);
        }
    }

    private static async Task<T> Scalar<T>(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (T)(await cmd.ExecuteScalarAsync(Ct))!;
    }
}
