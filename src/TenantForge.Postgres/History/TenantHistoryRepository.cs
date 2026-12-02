using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Postgres.History;

public sealed record TenantHistoryEntry(
    long PlanSequence,
    string StepKey,
    string PlanVersion,
    string PlanChecksum,
    string? RenderedSqlHash,
    Guid RunId,
    Guid AttemptId,
    long LeaseEpoch,
    string ToolVersion);

/// <summary>
/// Manages the tenant-side __tenantforge_history table inside the active schema/transaction (Invariant I1).
/// </summary>
public sealed class TenantHistoryRepository : ITenantHistoryReader
{
    private const string EnsureTableSql = """
        CREATE TABLE IF NOT EXISTS __tenantforge_history (
            plan_sequence bigint NOT NULL,
            step_key text NOT NULL,
            plan_version text NOT NULL,
            plan_checksum char(64) NOT NULL,
            rendered_sql_hash char(64) NULL,
            applied_at timestamptz NOT NULL DEFAULT now(),
            run_id uuid NOT NULL,
            attempt_id uuid NOT NULL,
            lease_epoch bigint NOT NULL,
            tool_version text NOT NULL,
            PRIMARY KEY (plan_sequence, step_key)
        );
        """;

    private const string SelectChecksumSql = """
        SELECT plan_checksum
        FROM __tenantforge_history
        WHERE plan_sequence = @plan_sequence AND step_key = @step_key
        LIMIT 1;
        """;

    private const string InsertHistorySql = """
        INSERT INTO __tenantforge_history (
            plan_sequence,
            step_key,
            plan_version,
            plan_checksum,
            rendered_sql_hash,
            run_id,
            attempt_id,
            lease_epoch,
            tool_version
        )
        VALUES (
            @plan_sequence,
            @step_key,
            @plan_version,
            @plan_checksum,
            @rendered_sql_hash,
            @run_id,
            @attempt_id,
            @lease_epoch,
            @tool_version
        );
        """;

    public async Task EnsureTableAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand(EnsureTableSql, connection, transaction);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> GetAppliedChecksumAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        long planSequence,
        string stepKey,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand(SelectChecksumSql, connection, transaction);
        cmd.Parameters.AddWithValue("plan_sequence", planSequence);
        cmd.Parameters.AddWithValue("step_key", stepKey);

        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is string checksum ? checksum.Trim() : null;
    }

    public async Task InsertAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        TenantHistoryEntry entry,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand(InsertHistorySql, connection, transaction);
        cmd.Parameters.AddWithValue("plan_sequence", entry.PlanSequence);
        cmd.Parameters.AddWithValue("step_key", entry.StepKey);
        cmd.Parameters.AddWithValue("plan_version", entry.PlanVersion);
        cmd.Parameters.AddWithValue("plan_checksum", entry.PlanChecksum);
        cmd.Parameters.AddWithValue("rendered_sql_hash", (object?)entry.RenderedSqlHash ?? DBNull.Value);
        cmd.Parameters.AddWithValue("run_id", entry.RunId);
        cmd.Parameters.AddWithValue("attempt_id", entry.AttemptId);
        cmd.Parameters.AddWithValue("lease_epoch", entry.LeaseEpoch);
        cmd.Parameters.AddWithValue("tool_version", entry.ToolVersion);

        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<TenantHistoryRecord?> FindAppliedAsync(
        string connectionString,
        string? schemaName,
        long planSequence,
        Guid attemptId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var tableRef = string.IsNullOrWhiteSpace(schemaName)
            ? "__tenantforge_history"
            : $"{PostgresIdentifierQuoter.ValidateAndQuote(schemaName)}.__tenantforge_history";

        var sql = $"""
            SELECT plan_sequence, step_key, plan_version, plan_checksum, run_id, attempt_id, lease_epoch
            FROM {tableRef}
            WHERE plan_sequence = @plan_sequence
              AND attempt_id = @attempt_id
            LIMIT 1;
            """;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("plan_sequence", planSequence);
        cmd.Parameters.AddWithValue("attempt_id", attemptId);

        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            return new TenantHistoryRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3).Trim(),
                reader.GetGuid(4),
                reader.GetGuid(5),
                reader.GetInt64(6));
        }
        catch (PostgresException ex) when (ex.SqlState == "42P01")
        {
            return null;
        }
    }
}
