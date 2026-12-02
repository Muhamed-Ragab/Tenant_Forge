using Npgsql;

namespace TenantForge.Postgres.Drift;

public sealed record ColumnFingerprint(string Name, string DataType, bool NotNull);

public sealed record ConstraintFingerprint(string Name, string Type, bool Validated);

public sealed record IndexFingerprint(string Name, bool IsUnique, bool IsValid);

public sealed record TableFingerprint(
    string TableName,
    IReadOnlyDictionary<string, ColumnFingerprint> Columns,
    IReadOnlyDictionary<string, ConstraintFingerprint> Constraints,
    IReadOnlyDictionary<string, IndexFingerprint> Indexes);

public sealed record SchemaCatalogSnapshot(
    string SchemaName,
    IReadOnlyDictionary<string, TableFingerprint> Tables);

/// <summary>
/// Reads canonical schema fingerprints from PostgreSQL <c>pg_catalog</c> (never <c>information_schema</c>),
/// ignoring unstable OIDs, statistics, and physical column ordering.
/// </summary>
public sealed class CatalogFingerprintReader
{
    public async Task<SchemaCatalogSnapshot> ReadSchemaAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string schemaName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);

        var tables = new Dictionary<string, Dictionary<string, ColumnFingerprint>>(StringComparer.Ordinal);
        var constraints = new Dictionary<string, Dictionary<string, ConstraintFingerprint>>(StringComparer.Ordinal);
        var indexes = new Dictionary<string, Dictionary<string, IndexFingerprint>>(StringComparer.Ordinal);

        const string columnsSql = """
            SELECT
                c.relname,
                a.attname,
                pg_catalog.format_type(a.atttypid, a.atttypmod) AS data_type,
                a.attnotnull
            FROM pg_catalog.pg_class c
            INNER JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
            LEFT JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
            WHERE n.nspname = @schema
              AND c.relkind IN ('r', 'p')
              AND c.relname <> '__tenantforge_history'
            ORDER BY c.relname, a.attname;
            """;

        await using (var cmd = new NpgsqlCommand(columnsSql, connection, transaction))
        {
            cmd.Parameters.AddWithValue("schema", schemaName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var tableName = reader.GetString(0);
                if (!tables.TryGetValue(tableName, out var colMap))
                {
                    colMap = new Dictionary<string, ColumnFingerprint>(StringComparer.Ordinal);
                    tables[tableName] = colMap;
                    constraints[tableName] = new Dictionary<string, ConstraintFingerprint>(StringComparer.Ordinal);
                    indexes[tableName] = new Dictionary<string, IndexFingerprint>(StringComparer.Ordinal);
                }

                if (!reader.IsDBNull(1))
                {
                    var colName = reader.GetString(1);
                    colMap[colName] = new ColumnFingerprint(colName, reader.GetString(2), reader.GetBoolean(3));
                }
            }
        }

        const string constraintsSql = """
            SELECT
                c.relname,
                con.conname,
                con.contype::text,
                con.convalidated
            FROM pg_catalog.pg_constraint con
            INNER JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
            INNER JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = @schema
              AND c.relname <> '__tenantforge_history'
            ORDER BY c.relname, con.conname;
            """;

        await using (var cmd = new NpgsqlCommand(constraintsSql, connection, transaction))
        {
            cmd.Parameters.AddWithValue("schema", schemaName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var tableName = reader.GetString(0);
                if (constraints.TryGetValue(tableName, out var conMap))
                {
                    var name = reader.GetString(1);
                    conMap[name] = new ConstraintFingerprint(name, reader.GetString(2), reader.GetBoolean(3));
                }
            }
        }

        const string indexesSql = """
            SELECT
                tbl.relname,
                idx.relname,
                i.indisunique,
                (i.indisvalid AND i.indisready) AS is_valid
            FROM pg_catalog.pg_index i
            INNER JOIN pg_catalog.pg_class tbl ON tbl.oid = i.indrelid
            INNER JOIN pg_catalog.pg_class idx ON idx.oid = i.indexrelid
            INNER JOIN pg_catalog.pg_namespace n ON n.oid = tbl.relnamespace
            WHERE n.nspname = @schema
              AND tbl.relname <> '__tenantforge_history'
            ORDER BY tbl.relname, idx.relname;
            """;

        await using (var cmd = new NpgsqlCommand(indexesSql, connection, transaction))
        {
            cmd.Parameters.AddWithValue("schema", schemaName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var tableName = reader.GetString(0);
                if (indexes.TryGetValue(tableName, out var idxMap))
                {
                    var name = reader.GetString(1);
                    idxMap[name] = new IndexFingerprint(name, reader.GetBoolean(2), reader.GetBoolean(3));
                }
            }
        }

        var result = new Dictionary<string, TableFingerprint>(StringComparer.Ordinal);
        foreach (var (tableName, colMap) in tables)
        {
            result[tableName] = new TableFingerprint(
                tableName,
                colMap,
                constraints[tableName],
                indexes[tableName]);
        }

        return new SchemaCatalogSnapshot(schemaName, result);
    }
}
