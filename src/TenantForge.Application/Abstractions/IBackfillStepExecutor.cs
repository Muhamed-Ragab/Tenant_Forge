using TenantForge.Application.Execution;

namespace TenantForge.Application.Abstractions;

public sealed record BackfillExecutionRequest(
    Guid TenantId,
    string? SchemaName,
    string ConnectionString,
    string HostKey,
    Guid RunId,
    Guid TargetId,
    string LeaseOwner,
    long LeaseEpoch,
    Guid AttemptId,
    string StepKey,
    string BatchSql,
    string VerificationSql,
    int BatchSize,
    TimeSpan LockTimeout,
    TimeSpan StatementTimeout);

/// <summary>
/// Executes resumable keyset-paginated backfills in short bounded transactions with per-batch
/// fenced checkpoints and a mandatory final verification sweep (Invariants I3, I4).
/// </summary>
public interface IBackfillStepExecutor
{
    Task<TenantExecutionResult> ExecuteAsync(
        BackfillExecutionRequest request,
        CancellationToken cancellationToken = default);
}
