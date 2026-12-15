using System.Data.Common;
using System.Globalization;
using ComplianceWatch.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace ComplianceWatch.Modules.Taxonomy;

/// <summary>
/// Raw SQL on the request's own connection and transaction, for the generic vocabulary lists
/// (one code path over many tables, VOC-01). Values always travel as positional parameters
/// ($1, $2, ...); a table or column name comes only from <see cref="Registry"/>, never from input.
/// </summary>
internal static class Sql
{
    public static async Task<List<T>> Rows<T>(this AppDb db, string sql, object?[] args, Func<DbDataReader, T> map, CancellationToken ct)
    {
        await using var command = await Command(db, sql, args, ct);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct)) rows.Add(map(reader));
        return rows;
    }

    public static async Task<T?> Scalar<T>(this AppDb db, string sql, object?[] args, CancellationToken ct)
    {
        await using var command = await Command(db, sql, args, ct);
        var value = await command.ExecuteScalarAsync(ct);
        return value is null or DBNull ? default : (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), CultureInfo.InvariantCulture);
    }

    public static async Task<int> Execute(this AppDb db, string sql, object?[] args, CancellationToken ct)
    {
        await using var command = await Command(db, sql, args, ct);
        return await command.ExecuteNonQueryAsync(ct);
    }

    public static string? NullableString(this DbDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
    public static Guid? NullableGuid(this DbDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetGuid(i);
    public static int? NullableInt(this DbDataReader reader, int i) => reader.IsDBNull(i) ? null : reader.GetInt32(i);

#pragma warning disable CA2100 // the text is built from constants and registry names only; every value is a parameter
    private static async Task<NpgsqlCommand> Command(AppDb db, string sql, object?[] args, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        var command = new NpgsqlCommand(sql, (NpgsqlConnection)db.Database.GetDbConnection(),
            (NpgsqlTransaction?)db.Database.CurrentTransaction?.GetDbTransaction());
        foreach (var arg in args) command.Parameters.Add(new NpgsqlParameter { Value = arg ?? DBNull.Value });
        return command;
    }
#pragma warning restore CA2100
}
