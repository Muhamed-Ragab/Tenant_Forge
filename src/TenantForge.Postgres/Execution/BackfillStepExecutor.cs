using System.Diagnostics;
using System.Globalization;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Execution;
using TenantForge.Application.Security;
using TenantForge.Domain.Enums;
using TenantForge.Postgres.Errors;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Postgres.Execution;

/// <summary>
/// Executes keyset-paginated backfill batches in short bounded transactions, persisting fenced
/// <c>target_step_progress</c> checkpoints after every batch and running a final verification sweep
/// (Invariants I3, I4).
/// </summary>
public sealed class BackfillStepExecutor(
    ITenantConnectionFactory connectionFactory,
    IStepProgressRepository progressRepository,
    ISqlStateClassifier? sqlStateClassifier = null,
    ISecretRedactor? secretRedactor = null) : IBackfillStepExecutor
{
    private readonly ISqlStateClassifier _sqlStateClassifier = sqlStateClassifier ?? new PostgresSqlStateClassifier();
    private readonly ISecretRedactor? _secretRedactor = secretRedactor;

    public async Task<TenantExecutionResult> ExecuteAsync(
        BackfillExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.BatchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "BatchSize must be positive.");
        }

        var stopwatch = Stopwatch.StartNew();
        var existing = await progressRepository.GetAsync(request.TargetId, request.StepKey, cancellationToken)
            .ConfigureAwait(false);

        if (existing?.Status == StepProgressStatus.Completed)
        {
            return new TenantExecutionResult(TenantExecutionOutcome.AlreadyApplied, Duration: stopwatch.Elapsed);
        }

        var cursorJson = existing?.CursorJson;
        var totalRows = existing?.RowsProcessed ?? 0L;

        var quotedSchema = string.IsNullOrWhiteSpace(request.SchemaName)
            ? null
            : PostgresIdentifierQuoter.ValidateAndQuote(request.SchemaName);

        var batchSql = quotedSchema is null
            ? request.BatchSql
            : request.BatchSql.Replace("{{schema}}", quotedSchema, StringComparison.Ordinal);

        var verifySql = quotedSchema is null
            ? request.VerificationSql
            : request.VerificationSql.Replace("{{schema}}", quotedSchema, StringComparison.Ordinal);

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var (batchRows, nextCursor) = await ExecuteSingleBatchAsync(
                    request,
                    quotedSchema,
                    batchSql,
                    cursorJson,
                    cancellationToken).ConfigureAwait(false);

                totalRows += batchRows;
                if (nextCursor is not null)
                {
                    cursorJson = nextCursor;
                }

                var checkpointSaved = await progressRepository.TryUpsertFencedAsync(
                    request.TargetId,
                    request.StepKey,
                    request.LeaseOwner,
                    request.LeaseEpoch,
                    request.AttemptId,
                    StepProgressStatus.Running,
                    totalRows,
                    cursorJson,
                    cancellationToken).ConfigureAwait(false);

                if (!checkpointSaved)
                {
                    return new TenantExecutionResult(
                        TenantExecutionOutcome.TransientFailure,
                        SanitizedError: "Lease lost while recording backfill checkpoint.",
                        Duration: stopwatch.Elapsed);
                }

                if (batchRows == 0 || nextCursor is null)
                {
                    break;
                }
            }

            // Mandatory final verification sweep catching rows inserted/modified behind cursor.
            var remaining = await RunFinalVerificationSweepAsync(
                request,
                quotedSchema,
                verifySql,
                cancellationToken).ConfigureAwait(false);

            if (remaining > 0)
            {
                // Execute one catch-up pass from null/reset cursor if rows appeared behind cursor.
                var (catchupRows, _) = await ExecuteSingleBatchAsync(
                    request,
                    quotedSchema,
                    batchSql,
                    cursorJson: null,
                    cancellationToken).ConfigureAwait(false);
                totalRows += catchupRows;

                remaining = await RunFinalVerificationSweepAsync(
                    request,
                    quotedSchema,
                    verifySql,
                    cancellationToken).ConfigureAwait(false);

                if (remaining > 0)
                {
                    return new TenantExecutionResult(
                        TenantExecutionOutcome.TransientFailure,
                        SanitizedError: $"Backfill verification sweep found {remaining} remaining unprocessed row(s).",
                        Duration: stopwatch.Elapsed);
                }
            }

            await progressRepository.TryUpsertFencedAsync(
                request.TargetId,
                request.StepKey,
                request.LeaseOwner,
                request.LeaseEpoch,
                request.AttemptId,
                StepProgressStatus.Completed,
                totalRows,
                cursorJson,
                cancellationToken).ConfigureAwait(false);

            return new TenantExecutionResult(TenantExecutionOutcome.Succeeded, Duration: stopwatch.Elapsed);
        }
        catch (PostgresException ex)
        {
            var outcome = ClassifyPostgresException(ex.SqlState);
            var sanitized = _secretRedactor is not null
                ? _secretRedactor.SanitizePostgresError(ex.SqlState, ex.MessageText)
                : $"PostgreSQL error {ex.SqlState}";

            return new TenantExecutionResult(outcome, ex.SqlState, sanitized, Duration: stopwatch.Elapsed);
        }
        catch (NpgsqlException)
        {
            return new TenantExecutionResult(
                TenantExecutionOutcome.TransientFailure,
                "08000",
                "Transient PostgreSQL connection error during backfill.",
                Duration: stopwatch.Elapsed);
        }
    }

    private async Task<(long RowsAffected, string? NextCursorJson)> ExecuteSingleBatchAsync(
        BackfillExecutionRequest request,
        string? quotedSchema,
        string batchSql,
        string? cursorJson,
        CancellationToken cancellationToken)
    {
        await using var dbConn = await connectionFactory
            .OpenPooledSchemaConnectionAsync(request.HostKey, request.ConnectionString, cancellationToken)
            .ConfigureAwait(false);

        if (dbConn is not NpgsqlConnection connection)
        {
            throw new InvalidOperationException("Expected NpgsqlConnection.");
        }

        await using var tx = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ApplyLocalTimeoutsAsync(connection, tx, request, quotedSchema, cancellationToken).ConfigureAwait(false);

        await using var cmd = new NpgsqlCommand(batchSql, connection, tx);
        cmd.Parameters.AddWithValue("cursor", NpgsqlTypes.NpgsqlDbType.Text, (object?)cursorJson ?? DBNull.Value);
        cmd.Parameters.AddWithValue("batch_size", request.BatchSize);

        long rows = 0;
        string? nextCursor = null;

        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows = reader.GetInt64(0);
                nextCursor = reader.FieldCount > 1 && !reader.IsDBNull(1)
                    ? reader.GetString(1)
                    : null;
            }
        }

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return (rows, nextCursor);
    }

    private async Task<long> RunFinalVerificationSweepAsync(
        BackfillExecutionRequest request,
        string? quotedSchema,
        string verifySql,
        CancellationToken cancellationToken)
    {
        await using var dbConn = await connectionFactory
            .OpenPooledSchemaConnectionAsync(request.HostKey, request.ConnectionString, cancellationToken)
            .ConfigureAwait(false);

        if (dbConn is not NpgsqlConnection connection)
        {
            throw new InvalidOperationException("Expected NpgsqlConnection.");
        }

        await using var tx = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ApplyLocalTimeoutsAsync(connection, tx, request, quotedSchema, cancellationToken).ConfigureAwait(false);

        await using var cmd = new NpgsqlCommand(verifySql, connection, tx);
        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return result is long count ? count : Convert.ToInt64(result ?? 0L, CultureInfo.InvariantCulture);
    }

    private static async Task ApplyLocalTimeoutsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction tx,
        BackfillExecutionRequest request,
        string? quotedSchema,
        CancellationToken cancellationToken)
    {
        var lockMs = Math.Max(1, (int)Math.Ceiling(request.LockTimeout.TotalMilliseconds));
        var stmtMs = Math.Max(1, (int)Math.Ceiling(request.StatementTimeout.TotalMilliseconds));
        var searchPathClause = quotedSchema is null
            ? string.Empty
            : $"SET LOCAL search_path TO {quotedSchema}, pg_catalog;\n";

        var sql = string.Create(
            CultureInfo.InvariantCulture,
            $"""
             SET LOCAL lock_timeout = '{lockMs}ms';
             SET LOCAL statement_timeout = '{stmtMs}ms';
             {searchPathClause}
             """);

        await using var cmd = new NpgsqlCommand(sql, connection, tx);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private TenantExecutionOutcome ClassifyPostgresException(string sqlState)
    {
        if (string.Equals(sqlState, "55P03", StringComparison.Ordinal))
        {
            return TenantExecutionOutcome.LockContention;
        }

        return _sqlStateClassifier.Classify(sqlState) switch
        {
            ErrorClass.Transient => TenantExecutionOutcome.TransientFailure,
            ErrorClass.Config => TenantExecutionOutcome.ConfigFailure,
            ErrorClass.Resource => TenantExecutionOutcome.ResourceFailure,
            _ => TenantExecutionOutcome.DeterministicFailure
        };
    }
}
