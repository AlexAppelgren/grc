using Npgsql;

namespace ComplianceWatch.Platform.Db;

/// <summary>
/// The app refuses to boot on a database role that is a superuser, can bypass row-level
/// security or owns a table (playbook 11.1, CLAUDE.md section 5). Such a role could switch
/// off the library-door and append-only triggers or alter them, so the guards would mean
/// nothing. Not configurable: a guard a variable can switch off is not a guard.
/// </summary>
public static class DbRoleGuard
{
    public static async Task Check(NpgsqlDataSource dataSource, CancellationToken ct = default)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT r.rolname, r.rolsuper, r.rolbypassrls,
                   (SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'public' AND c.relkind = 'r' AND pg_has_role(current_user, c.relowner, 'USAGE'))
            FROM pg_roles r WHERE r.rolname = current_user
            """, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        var role = reader.GetString(0);
        if (reader.GetBoolean(1) || reader.GetBoolean(2))
            throw new InvalidOperationException($"Refusing to boot: database role '{role}' is a superuser or can bypass row-level security");
        if (reader.GetInt64(3) > 0)
            throw new InvalidOperationException($"Refusing to boot: database role '{role}' owns tables. Point DATABASE_URL at cw_app; MIGRATOR_DATABASE_URL is for migrations only");
    }
}
