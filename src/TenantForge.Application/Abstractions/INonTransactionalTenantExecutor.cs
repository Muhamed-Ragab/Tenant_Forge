using TenantForge.Application.Execution;
using TenantForge.Contracts.Plans;

namespace TenantForge.Application.Abstractions;

public sealed record NonTransactionalExecutionRequest(
    Guid TenantId,
    string? SchemaName,
    string ConnectionString,
    Guid RunId,
    Guid TargetId,
    Guid AttemptId,
    long LeaseEpoch,
    long PlanSequence,
    string PlanVersion,
    string PlanChecksum,
    IReadOnlyList<PlanStepDto> Steps,
    TimeSpan LockTimeout,
    TimeSpan StatementTimeout,
    string ToolVersion,
    bool IsPgBouncerTransactionPooling = false);

/// <summary>
/// Executes non-transactional steps (e.g., <c>CREATE INDEX CONCURRENTLY</c>) on a dedicated non-pooled
/// connection with session-level advisory locking, per-step history, and invalid-index recovery
/// (Invariants I1, I2, I4).
/// </summary>
public interface INonTransactionalTenantExecutor
{
    Task<TenantExecutionResult> ExecuteAsync(
        NonTransactionalExecutionRequest request,
        CancellationToken cancellationToken = default);
}
