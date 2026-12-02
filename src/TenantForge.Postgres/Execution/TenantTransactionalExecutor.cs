using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Execution;
using TenantForge.Application.Security;
using TenantForge.Domain.Enums;
using TenantForge.Postgres.Errors;
using TenantForge.Postgres.History;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Postgres.Execution;

/// <summary>
/// Executes a transactional migration plan following the 9-step safe execution protocol
/// (Invariants I1, I2, I4).
/// </summary>
public sealed class TenantTransactionalExecutor(
    ISqlStateClassifier? sqlStateClassifier = null,
    ISecretRedactor? secretRedactor = null) : ITenantExecutor
{
    private const string TransactionalStepKey = "*";
    private readonly TenantHistoryRepository _historyRepository = new();
    private readonly ISqlStateClassifier _sqlStateClassifier = sqlStateClassifier ?? new PostgresSqlStateClassifier();
    private readonly ISecretRedactor? _secretRedactor = secretRedactor;

    public async Task<TenantExecutionResult> ExecuteTransactionalAsync(
        TenantExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConnectionString);

        var quotedSchema = PostgresIdentifierQuoter.ValidateAndQuote(request.SchemaName);
        var lockKey = AdvisoryLockKey.FromTenantId(request.TenantId);
        var stopwatch = Stopwatch.StartNew();

        await using var connection = new NpgsqlConnection(request.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        string? observedLockTimeout = null;
        string? observedStatementTimeout = null;
        string? observedIdleTimeout = null;

        try
        {
            (observedLockTimeout, observedStatementTimeout, observedIdleTimeout) =
                await ConfigureSessionAsync(connection, transaction, request, quotedSchema, cancellationToken)
                    .ConfigureAwait(false);

            var lockAcquired = await TryAcquireAdvisoryLockAsync(
                connection,
                transaction,
                lockKey,
                cancellationToken).ConfigureAwait(false);

            if (!lockAcquired)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return new TenantExecutionResult(
                    TenantExecutionOutcome.LockContention,
                    ObservedLockTimeout: observedLockTimeout,
                    ObservedStatementTimeout: observedStatementTimeout,
                    ObservedIdleTimeout: observedIdleTimeout,
                    Duration: stopwatch.Elapsed);
            }

            await _historyRepository.EnsureTableAsync(connection, transaction, cancellationToken)
                .ConfigureAwait(false);

            var existingChecksum = await _historyRepository.GetAppliedChecksumAsync(
                connection,
                transaction,
                request.PlanSequence,
                TransactionalStepKey,
                cancellationToken).ConfigureAwait(false);

            if (existingChecksum is not null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);

                var outcome = string.Equals(existingChecksum, request.PlanChecksum, StringComparison.OrdinalIgnoreCase)
                    ? TenantExecutionOutcome.AlreadyApplied
                    : TenantExecutionOutcome.ChecksumMismatch;

                return new TenantExecutionResult(
                    outcome,
                    ObservedLockTimeout: observedLockTimeout,
                    ObservedStatementTimeout: observedStatementTimeout,
                    ObservedIdleTimeout: observedIdleTimeout,
                    Duration: stopwatch.Elapsed);
            }

            foreach (var sql in request.Statements)
            {
                await using var stmtCmd = new NpgsqlCommand(sql, connection, transaction);
                await stmtCmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var renderedSqlHash = ComputeStatementsHash(request.Statements);
            await _historyRepository.InsertAsync(
                connection,
                transaction,
                new TenantHistoryEntry(
                    request.PlanSequence,
                    TransactionalStepKey,
                    request.PlanVersion,
                    request.PlanChecksum,
                    renderedSqlHash,
                    request.RunId,
                    request.AttemptId,
                    request.LeaseEpoch,
                    request.ToolVersion),
                cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new TenantExecutionResult(
                TenantExecutionOutcome.Succeeded,
                ObservedLockTimeout: observedLockTimeout,
                ObservedStatementTimeout: observedStatementTimeout,
                ObservedIdleTimeout: observedIdleTimeout,
                Duration: stopwatch.Elapsed);
        }
        catch (PostgresException ex)
        {
            await SafeRollbackAsync(transaction).ConfigureAwait(false);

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
                ObservedIdleTimeout: observedIdleTimeout,
                Duration: stopwatch.Elapsed);
        }
        catch (NpgsqlException)
        {
            await SafeRollbackAsync(transaction).ConfigureAwait(false);

            return new TenantExecutionResult(
                TenantExecutionOutcome.TransientFailure,
                SqlState: "08000",
                SanitizedError: "Transient PostgreSQL connection or transport error.",
                ObservedLockTimeout: observedLockTimeout,
                ObservedStatementTimeout: observedStatementTimeout,
                ObservedIdleTimeout: observedIdleTimeout,
                Duration: stopwatch.Elapsed);
        }
    }

    private static async Task<(string LockTimeout, string StatementTimeout, string IdleTimeout)> ConfigureSessionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        TenantExecutionRequest request,
        string quotedSchema,
        CancellationToken cancellationToken)
    {
        var lockMs = Math.Max(1, (int)Math.Ceiling(request.LockTimeout.TotalMilliseconds));
        var stmtMs = Math.Max(1, (int)Math.Ceiling(request.StatementTimeout.TotalMilliseconds));
        var idleMs = Math.Max(1, (int)Math.Ceiling(request.IdleInTransactionTimeout.TotalMilliseconds));

        var appName = PostgresOrphanSessionTerminator.FormatApplicationName(request.AttemptId);

        // Numeric timeout literals are validated positive integers; search_path uses PostgresIdentifierQuoter.
        var setupSql = string.Create(
            CultureInfo.InvariantCulture,
            $"""
             SET LOCAL lock_timeout = '{lockMs}ms';
             SET LOCAL statement_timeout = '{stmtMs}ms';
             SET LOCAL idle_in_transaction_session_timeout = '{idleMs}ms';
             SELECT set_config('application_name', @app_name, true);
             SET LOCAL search_path TO {quotedSchema}, pg_catalog;
             SELECT
                 current_setting('lock_timeout'),
                 current_setting('statement_timeout'),
                 current_setting('idle_in_transaction_session_timeout');
             """);

        await using var cmd = new NpgsqlCommand(setupSql, connection, transaction);
        cmd.Parameters.AddWithValue("app_name", appName);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return (reader.GetString(0), reader.GetString(1), reader.GetString(2));
        }

        return (string.Empty, string.Empty, string.Empty);
    }

    private static async Task<bool> TryAcquireAdvisoryLockAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long lockKey,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(@key);", connection, transaction);
        cmd.Parameters.AddWithValue("key", lockKey);

        var acquired = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return acquired is true;
    }

    private static string ComputeStatementsHash(IReadOnlyList<string> statements)
    {
        var joined = string.Join("\n--stmt--\n", statements);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(joined));
        return Convert.ToHexStringLower(hash);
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

    private static async Task SafeRollbackAsync(NpgsqlTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Connection may already be broken or rolled back by PostgreSQL.
        }
    }
}
