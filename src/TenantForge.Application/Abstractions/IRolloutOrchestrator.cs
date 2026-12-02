namespace TenantForge.Application.Abstractions;

/// <summary>
/// Port for advancing rollout gates, evaluating circuit breakers, and finalizing runs
/// using row-locked <c>migration_runs</c> transactions (Invariants I5, I8).
/// </summary>
public interface IRolloutOrchestrator
{
    Task EvaluateActiveRunsAsync(CancellationToken cancellationToken = default);
    Task<bool> EvaluateRunAsync(Guid runId, CancellationToken cancellationToken = default);
}
