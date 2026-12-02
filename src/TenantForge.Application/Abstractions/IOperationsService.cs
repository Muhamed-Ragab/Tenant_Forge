namespace TenantForge.Application.Abstractions;

public sealed record OperationResult(bool Succeeded, int StatusCode, string? ErrorMessage = null, long? NewRowVersion = null);

/// <summary>
/// Consolidated operator workflow port for runs, targets, plans, and hosts with ETag optimistic
/// concurrency and transactional <c>audit_events</c> persistence (Invariants I6, I8).
/// </summary>
public interface IOperationsService
{
    Task<OperationResult> ApprovePlanAsync(Guid planId, string approver, string actorRole, string correlationId, CancellationToken ct = default);
    Task<OperationResult> ApproveCanaryAsync(Guid runId, string approver, string actorRole, long? expectedRowVersion, string correlationId, CancellationToken ct = default);
    Task<OperationResult> PauseRunAsync(Guid runId, string reason, string actor, string actorRole, long? expectedRowVersion, string correlationId, CancellationToken ct = default);
    Task<OperationResult> ResumeRunAsync(Guid runId, string actor, string actorRole, long? expectedRowVersion, string correlationId, CancellationToken ct = default);
    Task<OperationResult> AbortRunAsync(Guid runId, string reason, string actor, string actorRole, long? expectedRowVersion, string correlationId, CancellationToken ct = default);
    Task<OperationResult> AcceptRunExceptionsAsync(Guid runId, string reason, string actor, string actorRole, long? expectedRowVersion, string correlationId, CancellationToken ct = default);
    Task<OperationResult> RetryTargetAsync(Guid targetId, string actor, string actorRole, string correlationId, CancellationToken ct = default);
    Task<OperationResult> QuarantineTargetAsync(Guid targetId, string reason, string actor, string actorRole, string correlationId, CancellationToken ct = default);
}
