using Npgsql;

namespace TenantForge.Postgres.Catalog;

public enum IndexHealthState
{
    Missing = 0,
    Valid = 1,
    InvalidOrNotReady = 2
}

/// <summary>
/// Inspects <c>pg_index</c> / <c>pg_class</c> for leftover <c>INVALID</c> or not-ready concurrent indexes
/// before retrying <c>CREATE INDEX CONCURRENTLY</c>.
/// </summary>
public sealed class IndexStateInspector
{
    public async Task<IndexHealthState> GetIndexStateAsync(
        NpgsqlConnection connection,
        string? schemaName,
        string indexName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);

        const string sql = """
            SELECT i.indisvalid, i.indisready
            FROM pg_class c
            INNER JOIN pg_namespace n ON n.oid = c.relnamespace
            INNER JOIN pg_index i ON i.indexrelid = c.oid
            WHERE c.relkind = 'i'
              AND c.relname = @index_name
              AND (@schema_name IS NULL OR n.nspname = @schema_name)
            LIMIT 1;
            """;

        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("index_name", indexName);
        cmd.Parameters.AddWithValue("schema_name", (object?)schemaName ?? DBNull.Value);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return IndexHealthState.Missing;
        }

        var isValid = reader.GetBoolean(0);
        var isReady = reader.GetBoolean(1);

        return isValid && isReady
            ? IndexHealthState.Valid
            : IndexHealthState.InvalidOrNotReady;
    }
}
