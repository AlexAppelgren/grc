using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using NpgsqlTypes;

namespace ComplianceWatch.Seed;

/// <summary>A jsonb value for <see cref="SeedSql.Insert"/>.</summary>
internal sealed record Jsonb(string Value);

/// <summary>
/// The seed's writes: plain parameterised SQL on the seed's own transaction. Every row has a
/// fixed id, and an insert that meets a row already there changes nothing, so a second run on
/// the same database writes nothing (idempotent) and a run on a fresh one writes the same rows
/// (deterministic).
/// </summary>
internal sealed class SeedSql(NpgsqlConnection connection, NpgsqlTransaction transaction)
{
    /// <summary>
    /// A fixed id for a seeded row, from its kind and natural key: the same key gives the same
    /// id on every run and every machine, so URLs and audit rows stay stable across reseeds.
    /// </summary>
    public static Guid Id(string kind, string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"compliance-watch-e2e:{kind}:{key}"));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80); // version 8: custom, name-based
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80); // RFC 9562 variant
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    /// <summary>
    /// Inserts one row whose columns are the properties of <paramref name="row"/>, named as the
    /// columns are. Returns false when a row with the same key is already there.
    /// </summary>
    public async Task<bool> Insert(string table, object row)
    {
        var properties = row.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
        await using var command = new NpgsqlCommand { Connection = connection, Transaction = transaction };
        var names = new List<string>();
        foreach (var property in properties)
        {
            names.Add(property.Name);
            command.Parameters.Add(Parameter($"p{names.Count}", property.GetValue(row)));
        }
        command.CommandText = $"INSERT INTO {table} ({string.Join(", ", names)}) VALUES ({string.Join(", ", names.Select((_, i) => $"@p{i + 1}"))}) ON CONFLICT DO NOTHING";
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<int> Execute(string sql, params object?[] values)
    {
        await using var command = Command(sql, values);
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<T> Scalar<T>(string sql, params object?[] values)
    {
        await using var command = Command(sql, values);
        var value = await command.ExecuteScalarAsync();
        return value is T typed ? typed : throw new InvalidOperationException($"seed-e2e: no row for {sql} with {string.Join(", ", values)}");
    }

    /// <summary>Key to id for a whole vocabulary or reference table: `SELECT key, id FROM ...`.</summary>
    public async Task<Dictionary<string, Guid>> Map(string sql)
    {
        await using var command = Command(sql, []);
        await using var reader = await command.ExecuteReaderAsync();
        var map = new Dictionary<string, Guid>(StringComparer.Ordinal);
        while (await reader.ReadAsync()) map[reader.GetString(0)] = reader.GetGuid(1);
        return map;
    }

    private NpgsqlCommand Command(string sql, object?[] values)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        for (var i = 0; i < values.Length; i++) command.Parameters.Add(Parameter($"p{i + 1}", values[i]));
        return command;
    }

    private static NpgsqlParameter Parameter(string name, object? value) => value switch
    {
        null => new NpgsqlParameter(name, DBNull.Value),
        Jsonb json => new NpgsqlParameter(name, NpgsqlDbType.Jsonb) { Value = json.Value },
        _ => new NpgsqlParameter(name, value),
    };
}
