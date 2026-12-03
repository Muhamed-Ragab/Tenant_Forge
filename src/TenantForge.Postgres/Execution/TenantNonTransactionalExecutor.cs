using System.Diagnostics;
using System.Globalization;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Execution;
using TenantForge.Application.Security;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Enums;
using TenantForge.Postgres.Catalog;
using TenantForge.Postgres.Errors;
using TenantForge.Postgres.History;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Postgres.Execution;

/// <summary>
/// Executes non-transactional steps one at a time on a dedicated non-pooled connection with session-level
/// timeouts, session advisory locking, invalid concurrent index recovery, and per-step history
/// (Invariants I1, I2, I4).
/// </summary>
public sealed class TenantNonTransactionalExecutor(
    ITenantConnectionFactory connectionFactory,
    ISqlStateClassifier? sqlStateClassifier = null,
    ISecretRedactor? secretRedactor = null) : INonTransactionalTenantExecutor
{
    private readonly TenantHistoryRepository _historyRepository = new();
    private readonly IndexStateInspector _indexInspector = new();
    private readonly ISqlStateClassifier _sqlStateClassifier = sqlStateClassifier ?? new PostgresSqlStateClassifier();
    private readonly ISecretRedactor? _secretRedactor = secretRedactor;

    public async Task<TenantExecutionResult> ExecuteAsync(
        NonTransactionalExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConnectionString);

        if (request.IsPgBouncerTransactionPooling)
        {
            return new TenantExecutionResult(
                TenantExecutionOutcome.ConfigFailure,
                SqlState: "TFBNC",
                SanitizedError: "PgBouncer transaction-pooling mode is incompatible with session advisory locks and non-transactional execution.");
        }

        var stopwatch = Stopwatch.StartNew();
        await using var dbConn = await connectionFactory
            .OpenDedicatedNonPooledConnectionAsync(request.ConnectionString, cancellationToken)
            .ConfigureAwait(false);

        if (dbConn is not NpgsqlConnection connection)
        {
            throw new InvalidOperationException("Expected an NpgsqlConnection for PostgreSQL execution.");
        }

        var lockKey = AdvisoryLockKey.FromTenantId(request.TenantId);
        var lockAcquired = false;
        string? observedLockTimeout = null;
        string? observedStatementTimeout = null;

        try
        {
            (observedLockTimeout, observedStatementTimeout) = await ConfigureSessionAsync(
                connection,
                request,
                cancellationToken).ConfigureAwait(false);

            lockAcquired = await TryAcquireSessionAdvisoryLockAsync(connection, lockKey, cancellationToken)
                .ConfigureAwait(false);

            if (!lockAcquired)
            {
                return new TenantExecutionResult(
                    TenantExecutionOutcome.LockContention,
                    ObservedLockTimeout: observedLockTimeout,
                    ObservedStatementTimeout: observedStatementTimeout,
                    Duration: stopwatch.Elapsed);
            }

            await _historyRepository.EnsureTableAsync(connection, transaction: null, cancellationToken)
                .ConfigureAwait(false);

            foreach (var step in request.Steps)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var existingChecksum = await _historyRepository.GetAppliedChecksumAsync(
                    connection,
                    transaction: null,
                    request.PlanSequence,
                    step.Key,
                    cancellationToken).ConfigureAwait(false);

                if (existingChecksum is not null)
                {
                    if (!string.Equals(existingChecksum, request.PlanChecksum, StringComparison.OrdinalIgnoreCase))
                    {
                        return new TenantExecutionResult(
                            TenantExecutionOutcome.ChecksumMismatch,
                            SanitizedError: $"Step '{step.Key}' already applied with a different checksum.",
                            ObservedLockTimeout: observedLockTimeout,
                            ObservedStatementTimeout: observedStatementTimeout,
                            Duration: stopwatch.Elapsed);
                    }

                    continue;
                }

                if (step is AddIndexConcurrentlyStep idxStep)
                {
                    var state = await _indexInspector.GetIndexStateAsync(
                        connection,
                        request.SchemaName,
                        idxStep.IndexName,
                        cancellationToken).ConfigureAwait(false);

                    if (state == IndexHealthState.Valid)
                    {
                        var renderedValid = PlanStepSqlRenderer.Render(step, request.SchemaName);
                        await _historyRepository.InsertAsync(
                            connection,
                            transaction: null,
                            new TenantHistoryEntry(
                                request.PlanSequence,
                                step.Key,
                                request.PlanVersion,
                                request.PlanChecksum,
                                renderedValid.RenderedSqlHash,
                                request.RunId,
                                request.AttemptId,
                                request.LeaseEpoch,
                                request.ToolVersion),
                            cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    if (state == IndexHealthState.InvalidOrNotReady)
                    {
                        var quotedIndex = PostgresIdentifierQuoter.ValidateAndQuote(idxStep.IndexName);
                        var dropTarget = string.IsNullOrWhiteSpace(request.SchemaName)
                            ? quotedIndex
                            : $"{PostgresIdentifierQuoter.ValidateAndQuote(request.SchemaName)}.{quotedIndex}";

                        await using var dropCmd = new NpgsqlCommand($"DROP INDEX CONCURRENTLY IF EXISTS {dropTarget};", connection);
                        await dropCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }
                }

                var rendered = PlanStepSqlRenderer.Render(step, request.SchemaName);
                await using (var stepCmd = new NpgsqlCommand(rendered.Sql, connection))
                {
                    await stepCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                await _historyRepository.InsertAsync(
                    connection,
                    transaction: null,
                    new TenantHistoryEntry(
                        request.PlanSequence,
                        step.Key,
                        request.PlanVersion,
                        request.PlanChecksum,
                        rendered.RenderedSqlHash,
                        request.RunId,
                        request.AttemptId,
                        request.LeaseEpoch,
                        request.ToolVersion),
                    cancellationToken).ConfigureAwait(false);
            }

            return new TenantExecutionResult(
                TenantExecutionOutcome.Succeeded,
                ObservedLockTimeout: observedLockTimeout,
                ObservedStatementTimeout: observedStatementTimeout,
                Duration: stopwatch.Elapsed);
        }
        catch (PostgresException ex)
        {
            var outcome = ClassifyPostgresException(ex.SqlState);
            var sanitized = _secretRedactor is not null
                ? _secretRedactor.SanitizePostgresError(ex.SqlState, ex.MessageText)
                : $"PostgreSQL error {ex.SqlState}";

            return new TenantExecutionResult(
                outcome,
                SqlState: ex.SqlState,
                SanitizedError: sanitized,
                ObservedLockTimeout: observedLockTimeout,
                ObservedStatementTimeout: observedStatementTimeout,
                Duration: stopwatch.Elapsed);
        }
        catch (NpgsqlException)
        {
            return new TenantExecutionResult(
                TenantExecutionOutcome.TransientFailure,
                SqlState: "08000",
                SanitizedError: "Transient PostgreSQL connection or transport error.",
                ObservedLockTimeout: observedLockTimeout,
                ObservedStatementTimeout: observedStatementTimeout,
                Duration: stopwatch.Elapsed);
        }
        finally
        {
            if (lockAcquired)
            {
                try
                {
                    await using var unlockCmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@key);", connection);
                    unlockCmd.Parameters.AddWithValue("key", lockKey);
                    await unlockCmd.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Session close releases session advisory locks automatically if connection broke.
                }
            }
        }
    }

    private static async Task<(string LockTimeout, string StatementTimeout)> ConfigureSessionAsync(
        NpgsqlConnection connection,
        NonTransactionalExecutionRequest request,
        CancellationToken cancellationToken)
    {
        var lockMs = Math.Max(1, (int)Math.Ceiling(request.LockTimeout.TotalMilliseconds));
        var stmtMs = Math.Max(1, (int)Math.Ceiling(request.StatementTimeout.TotalMilliseconds));
        var appName = PostgresOrphanSessionTerminator.FormatApplicationName(request.AttemptId);

        var searchPathClause = string.IsNullOrWhiteSpace(request.SchemaName)
            ? string.Empty
            : $"SET search_path TO {PostgresIdentifierQuoter.ValidateAndQuote(request.SchemaName)}, pg_catalog;\n";

        var sql = string.Create(
            CultureInfo.InvariantCulture,
            $"""
             SET lock_timeout = '{lockMs}ms';
             SET statement_timeout = '{stmtMs}ms';
             {searchPathClause}SELECT
                 current_setting('lock_timeout'),
                 current_setting('statement_timeout'),
                 set_config('application_name', @app_name, false);
             """);

        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("app_name", appName);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return (reader.GetString(0), reader.GetString(1));
        }

        return (string.Empty, string.Empty);
    }

    private static async Task<bool> TryAcquireSessionAdvisoryLockAsync(
        NpgsqlConnection connection,
        long lockKey,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key);", connection);
        cmd.Parameters.AddWithValue("key", lockKey);
        return await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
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
