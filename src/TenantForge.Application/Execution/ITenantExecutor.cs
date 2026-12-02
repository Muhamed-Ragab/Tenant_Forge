namespace TenantForge.Application.Execution;

public enum TenantExecutionOutcome
{
    Succeeded,
    AlreadyApplied,
    LockContention,
    ChecksumMismatch,
    TransientFailure,
    DeterministicFailure,
    ConfigFailure,
    ResourceFailure
}

public sealed record TenantExecutionRequest(
    Guid TenantId,
    string SchemaName,
    string ConnectionString,
    Guid RunId,
    Guid TargetId,
    Guid AttemptId,
    long LeaseEpoch,
    long PlanSequence,
    string PlanVersion,
    string PlanChecksum,
    IReadOnlyList<string> Statements,
    TimeSpan LockTimeout,
    TimeSpan StatementTimeout,
    TimeSpan IdleInTransactionTimeout,
    string ToolVersion);

public sealed record TenantExecutionResult(
    TenantExecutionOutcome Outcome,
    string? SqlState = null,
    string? SanitizedError = null,
    string? ObservedLockTimeout = null,
    string? ObservedStatementTimeout = null,
    string? ObservedIdleTimeout = null,
    TimeSpan Duration = default);

/// <summary>
/// Port for executing a migration unit against a tenant PostgreSQL target.
/// </summary>
public interface ITenantExecutor
{
    Task<TenantExecutionResult> ExecuteTransactionalAsync(
        TenantExecutionRequest request,
        CancellationToken cancellationToken = default);
}
