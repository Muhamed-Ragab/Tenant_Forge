using Npgsql;
using TenantForge.Application.Abstractions;

namespace TenantForge.Postgres.Drift;

/// <summary>
/// Advisory-only lock-blocker inspector querying <c>pg_locks</c> and <c>pg_stat_activity</c>.
/// </summary>
public sealed class PostgresLockInspector : ILockInspector
{
    public async Task<IReadOnlyList<LockBlockerInfo>> InspectBlockingLocksAsync(
        string connectionString,
        string? schemaName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var targetSchema = string.IsNullOrWhiteSpace(schemaName) ? "public" : schemaName;

        const string sql = """
            SELECT
                l.pid,
                l.mode,
                c.relname,
                COALESCE(NOW() - a.query_start, INTERVAL '0 seconds') AS wait_duration
            FROM pg_catalog.pg_locks l
            INNER JOIN pg_catalog.pg_stat_activity a ON a.pid = l.pid
            LEFT JOIN pg_catalog.pg_class c ON c.oid = l.relation
            LEFT JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
            WHERE l.granted = TRUE
              AND l.pid <> pg_backend_pid()
              AND (n.nspname = @schema OR l.relation IS NULL)
              AND a.state <> 'idle'
            ORDER BY wait_duration DESC
            LIMIT 25;
            """;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("schema", targetSchema);

        var blockers = new List<LockBlockerInfo>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            blockers.Add(new LockBlockerInfo(
                BlockingPid: reader.GetInt32(0),
                LockMode: reader.IsDBNull(1) ? null : reader.GetString(1),
                RelationName: reader.IsDBNull(2) ? null : reader.GetString(2),
                WaitDuration: reader.GetTimeSpan(3)));
        }

        return blockers;
    }
}
