using System.Text.Json;
using Microsoft.Extensions.Logging;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Execution;
using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Policies;
using TenantForge.Postgres.Identifiers;
using TenantForge.Worker.Leases;

namespace TenantForge.Worker.Execution;

/// <summary>
/// Orchestrates claim-time checksum verification, lease-fenced execution, and outcome persistence
/// for a single claimed target (Invariants I1, I3, I4, I5, I6, I7).
/// </summary>
public sealed class TargetExecutionRunner(
    ITargetLeaseStore leaseStore,
    TargetLeaseHeartbeat heartbeat,
    ISecretProvider secretProvider,
    ITenantExecutor tenantExecutor,
    TimeProvider timeProvider,
    ILogger<TargetExecutionRunner> logger)
{
    private const string ToolVersion = "0.1.0";
    private readonly RetryBackoffPolicy _backoffPolicy = new();

    public async Task RunAsync(ClaimedTargetWork work, CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        var manifest = DeserializeAndVerifyPlan(work);
        if (manifest is null)
        {
            await leaseStore.TryMarkFailedAsync(
                work.TargetId,
                work.LeaseOwner,
                work.LeaseEpoch,
                ErrorClass.Deterministic,
                "TF000",
                "PlanChecksumMismatch",
                "Plan manifest checksum verification failed at claim time.",
                stoppingToken).ConfigureAwait(false);
            return;
        }

        if (string.IsNullOrWhiteSpace(work.SchemaName))
        {
            await leaseStore.TryMarkFailedAsync(
                work.TargetId,
                work.LeaseOwner,
                work.LeaseEpoch,
                ErrorClass.Config,
                "3F000",
                "MissingSchemaName",
                "Tenant schema_name is required for SchemaPerTenant execution.",
                stoppingToken).ConfigureAwait(false);
            return;
        }

        using var leaseReg = heartbeat.Register(work.TargetId, work.LeaseEpoch, work.LeaseExpiresAt);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, leaseReg.Token);
        var ct = linkedCts.Token;

        try
        {
            if (!await leaseStore.TryMarkMigratingAsync(work.TargetId, work.LeaseOwner, work.LeaseEpoch, ct)
                .ConfigureAwait(false))
            {
                logger.LogWarning("Fenced transition to Migrating failed for target {TargetId} (epoch {Epoch}).", work.TargetId, work.LeaseEpoch);
                return;
            }

            var connectionString = await secretProvider.ResolveConnectionStringAsync(work.ConnectionRef, ct)
                .ConfigureAwait(false);

            var statements = RenderTransactionalStatements(manifest, work.SchemaName);
            var request = new TenantExecutionRequest(
                TenantId: work.TenantId,
                SchemaName: work.SchemaName,
                ConnectionString: connectionString,
                RunId: work.RunId,
                TargetId: work.TargetId,
                AttemptId: work.AttemptId,
                LeaseEpoch: work.LeaseEpoch,
                PlanSequence: work.PlanSequence,
                PlanVersion: work.PlanVersion,
                PlanChecksum: work.PlanChecksum,
                Statements: statements,
                LockTimeout: TimeSpan.FromMilliseconds(work.LockTimeoutMs),
                StatementTimeout: TimeSpan.FromMilliseconds(work.StatementTimeoutMs),
                IdleInTransactionTimeout: TimeSpan.FromMilliseconds(work.IdleInTransactionTimeoutMs),
                ToolVersion: ToolVersion);

            var result = await tenantExecutor.ExecuteTransactionalAsync(request, ct).ConfigureAwait(false);

            if (leaseReg.Token.IsCancellationRequested)
            {
                logger.LogWarning("Discarding local execution outcome for target {TargetId} due to lease loss.", work.TargetId);
                return;
            }

            await PersistOutcomeAsync(work, result, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (leaseReg.Token.IsCancellationRequested)
        {
            logger.LogWarning("Execution cancelled by self-fencing for target {TargetId} (epoch {Epoch}).", work.TargetId, work.LeaseEpoch);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("Execution cancelled by worker shutdown for target {TargetId}.", work.TargetId);
        }
    }

    private PlanManifestDto? DeserializeAndVerifyPlan(ClaimedTargetWork work)
    {
        try
        {
            var manifest = JsonSerializer.Deserialize<PlanManifestDto>(
                work.ManifestJson,
                CanonicalManifestSerializer.JsonOptions);

            if (manifest is null)
            {
                return null;
            }

            var computed = PlanChecksumCalculator.Compute(manifest).Value;
            if (!string.Equals(computed, work.PlanChecksum, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogError(
                    "Plan checksum mismatch for plan {PlanId} (expected {Expected}, computed {Computed}).",
                    work.PlanId,
                    work.PlanChecksum,
                    computed);
                return null;
            }

            return manifest;
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Failed to deserialize manifest for plan {PlanId}.", work.PlanId);
            return null;
        }
    }

    private async Task PersistOutcomeAsync(
        ClaimedTargetWork work,
        TenantExecutionResult result,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();

        switch (result.Outcome)
        {
            case TenantExecutionOutcome.Succeeded:
            case TenantExecutionOutcome.AlreadyApplied:
                if (await leaseStore.TryMarkVerifyingAsync(work.TargetId, work.LeaseOwner, work.LeaseEpoch, ct)
                    .ConfigureAwait(false))
                {
                    await leaseStore.TryMarkSucceededAsync(
                        work.TargetId,
                        work.TenantId,
                        work.PlanSequence,
                        work.LeaseOwner,
                        work.LeaseEpoch,
                        ct).ConfigureAwait(false);
                }

                break;

            case TenantExecutionOutcome.LockContention:
            case TenantExecutionOutcome.TransientFailure:
                {
                    var nextEligibleAt = _backoffPolicy.ComputeNextEligibleAt(Math.Max(1, work.AttemptCount), now);
                    var isLock = result.Outcome == TenantExecutionOutcome.LockContention;
                    await leaseStore.TryScheduleRetryAsync(
                        work.TargetId,
                        work.LeaseOwner,
                        work.LeaseEpoch,
                        nextEligibleAt,
                        ErrorClass.Transient,
                        result.SqlState,
                        result.SqlState ?? result.Outcome.ToString(),
                        result.SanitizedError ?? "Transient contention or availability error.",
                        isLock,
                        ct).ConfigureAwait(false);
                    break;
                }

            case TenantExecutionOutcome.ResourceFailure:
                {
                    await leaseStore.PauseHostForResourceErrorAsync(
                        work.HostKey,
                        $"Resource error {result.SqlState} on target {work.TargetId}.",
                        ct).ConfigureAwait(false);

                    var nextEligibleAt = _backoffPolicy.ComputeNextEligibleAt(Math.Max(1, work.AttemptCount), now);
                    await leaseStore.TryScheduleRetryAsync(
                        work.TargetId,
                        work.LeaseOwner,
                        work.LeaseEpoch,
                        nextEligibleAt,
                        ErrorClass.Resource,
                        result.SqlState,
                        result.SqlState ?? "ResourceFailure",
                        result.SanitizedError ?? "Host resource exhaustion.",
                        isLockContention: false,
                        ct).ConfigureAwait(false);
                    break;
                }

            case TenantExecutionOutcome.ConfigFailure:
                await leaseStore.TryMarkFailedAsync(
                    work.TargetId,
                    work.LeaseOwner,
                    work.LeaseEpoch,
                    ErrorClass.Config,
                    result.SqlState,
                    result.SqlState ?? "ConfigFailure",
                    result.SanitizedError ?? "Configuration or permission failure.",
                    ct).ConfigureAwait(false);
                break;

            default:
                await leaseStore.TryMarkFailedAsync(
                    work.TargetId,
                    work.LeaseOwner,
                    work.LeaseEpoch,
                    ErrorClass.Deterministic,
                    result.SqlState,
                    result.SqlState ?? result.Outcome.ToString(),
                    result.SanitizedError ?? "Deterministic migration failure.",
                    ct).ConfigureAwait(false);
                break;
        }
    }

    private static IReadOnlyList<string> RenderTransactionalStatements(PlanManifestDto manifest, string schemaName)
    {
        var quotedSchema = PostgresIdentifierQuoter.ValidateAndQuote(schemaName);
        var statements = new List<string>(manifest.Steps.Count);

        foreach (var step in manifest.Steps)
        {
            var sql = step switch
            {
                RawSqlStep raw => raw.Sql,
                AddColumnStep addCol => BuildAddColumnSql(addCol),
                AddConstraintNotValidStep addConstraint =>
                    $"ALTER TABLE {addConstraint.Table} ADD CONSTRAINT {PostgresIdentifierQuoter.ValidateAndQuote(addConstraint.ConstraintName)} {addConstraint.ConstraintDefinition} NOT VALID;",
                ValidateConstraintStep valConstraint =>
                    $"ALTER TABLE {valConstraint.Table} VALIDATE CONSTRAINT {PostgresIdentifierQuoter.ValidateAndQuote(valConstraint.ConstraintName)};",
                SetNotNullStep setNotNull =>
                    $"ALTER TABLE {setNotNull.Table} ALTER COLUMN {PostgresIdentifierQuoter.ValidateAndQuote(setNotNull.Column)} SET NOT NULL;",
                DropColumnStep dropCol =>
                    $"ALTER TABLE {dropCol.Table} DROP COLUMN IF EXISTS {PostgresIdentifierQuoter.ValidateAndQuote(dropCol.Column)};",
                DropTableStep dropTable =>
                    $"DROP TABLE IF EXISTS {dropTable.Table};",
                _ => throw new NotSupportedException($"Step type '{step.GetType().Name}' requires Phase 3 non-transactional or backfill executor.")
            };

            statements.Add(sql.Replace("{{schema}}", quotedSchema, StringComparison.Ordinal));
        }

        return statements;
    }

    private static string BuildAddColumnSql(AddColumnStep step)
    {
        var col = PostgresIdentifierQuoter.ValidateAndQuote(step.Column);
        var nullability = step.Nullable ? string.Empty : " NOT NULL";
        var defaultClause = string.IsNullOrWhiteSpace(step.DefaultExpression)
            ? string.Empty
            : $" DEFAULT {step.DefaultExpression}";
        return $"ALTER TABLE {step.Table} ADD COLUMN IF NOT EXISTS {col} {step.SqlType}{defaultClause}{nullability};";
    }
}
