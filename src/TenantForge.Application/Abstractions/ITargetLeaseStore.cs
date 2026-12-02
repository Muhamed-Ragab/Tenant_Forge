using TenantForge.Domain.Enums;

namespace TenantForge.Application.Abstractions;

public sealed record ClaimedTargetWork(
    Guid TargetId,
    Guid RunId,
    Guid TenantId,
    string HostKey,
    string LeaseOwner,
    long LeaseEpoch,
    Guid AttemptId,
    DateTimeOffset LeaseExpiresAt,
    int AttemptCount,
    string ConnectionRef,
    string? SchemaName,
    IsolationMode IsolationMode,
    Guid PlanId,
    string PlanVersion,
    long PlanSequence,
    string PlanChecksum,
    string ManifestJson,
    int LockTimeoutMs,
    int StatementTimeoutMs,
    int IdleInTransactionTimeoutMs);

public sealed record LeaseRenewalItem(Guid TargetId, long LeaseEpoch);

public sealed record LeaseRenewalResult(Guid TargetId, bool Renewed, DateTimeOffset? NewLeaseExpiresAt);

public sealed record ExpiredLeaseWork(
    Guid TargetId,
    Guid RunId,
    Guid TenantId,
    string HostKey,
    string? LeaseOwner,
    long LeaseEpoch,
    Guid AttemptId,
    int AttemptCount,
    string ConnectionRef,
    string? SchemaName,
    long PlanSequence);

/// <summary>
/// Consolidated hot-path persistence port for atomic target claiming, batched lease heartbeats,
/// fenced state transitions, and expired-lease reclamation (Invariants I2, I3, I6).
/// </summary>
public interface ITargetLeaseStore
{
    Task<ClaimedTargetWork?> TryClaimNextAsync(
        string workerId,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LeaseRenewalResult>> RenewLeasesAsync(
        string workerId,
        IReadOnlyList<LeaseRenewalItem> leases,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default);

    Task<bool> TryMarkMigratingAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        CancellationToken cancellationToken = default);

    Task<bool> TryMarkVerifyingAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        CancellationToken cancellationToken = default);

    Task<bool> TryMarkSucceededAsync(
        Guid targetId,
        Guid tenantId,
        long planSequence,
        string leaseOwner,
        long leaseEpoch,
        CancellationToken cancellationToken = default);

    Task<bool> TryScheduleRetryAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        DateTimeOffset nextEligibleAt,
        ErrorClass errorClass,
        string? sqlState,
        string? errorSignature,
        string sanitizedError,
        bool isLockContention,
        CancellationToken cancellationToken = default);

    Task<bool> TryMarkBlockedByDriftAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        string sanitizedError,
        CancellationToken cancellationToken = default);

    Task<bool> TryMarkFailedAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        ErrorClass errorClass,
        string? sqlState,
        string? errorSignature,
        string sanitizedError,
        CancellationToken cancellationToken = default);

    Task PauseHostForResourceErrorAsync(
        string hostKey,
        string reason,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExpiredLeaseWork>> FindExpiredLeasesAsync(
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<bool> TryReconcileSucceededAsync(
        Guid targetId,
        Guid tenantId,
        long planSequence,
        long expectedLeaseEpoch,
        CancellationToken cancellationToken = default);

    Task<bool> TryRequeueExpiredAsync(
        Guid targetId,
        long expectedLeaseEpoch,
        DateTimeOffset nextEligibleAt,
        int quarantineThreshold,
        CancellationToken cancellationToken = default);
}
