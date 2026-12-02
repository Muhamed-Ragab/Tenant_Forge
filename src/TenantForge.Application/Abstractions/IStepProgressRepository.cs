using TenantForge.Domain.Enums;

namespace TenantForge.Application.Abstractions;

public sealed record StepProgressSnapshot(
    Guid TargetId,
    string StepKey,
    StepProgressStatus Status,
    string? CursorJson,
    long RowsProcessed,
    Guid? AttemptId);

/// <summary>
/// Lease-fenced persistence for resumable step/backfill progress checkpoints (Invariant I3).
/// </summary>
public interface IStepProgressRepository
{
    Task<StepProgressSnapshot?> GetAsync(
        Guid targetId,
        string stepKey,
        CancellationToken cancellationToken = default);

    Task<bool> TryUpsertFencedAsync(
        Guid targetId,
        string stepKey,
        string leaseOwner,
        long leaseEpoch,
        Guid attemptId,
        StepProgressStatus status,
        long rowsProcessed,
        string? cursorJson,
        CancellationToken cancellationToken = default);
}
