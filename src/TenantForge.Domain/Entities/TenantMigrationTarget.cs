using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

/// <summary>
/// Per-tenant execution state machine enforcing forward-only transitions (I8)
/// and monotonic lease fencing (I3).
/// </summary>
public sealed class TenantMigrationTarget
{
    private TenantMigrationTarget() { }

    public TenantMigrationTarget(
        TargetId id,
        RunId migrationRunId,
        TenantId tenantId,
        HostKey hostKey,
        int ring,
        int batchNumber,
        DateTimeOffset nextEligibleAt,
        DateTimeOffset updatedAt)
    {
        if (ring < 0)
        {
            throw new DomainInvariantException("Ring cannot be negative.");
        }

        if (batchNumber < 0)
        {
            throw new DomainInvariantException("BatchNumber cannot be negative.");
        }

        Id = id;
        MigrationRunId = migrationRunId;
        TenantId = tenantId;
        HostKey = hostKey ?? throw new ArgumentNullException(nameof(hostKey));
        Ring = ring;
        BatchNumber = batchNumber;
        Status = TargetStatus.Pending;
        AttemptCount = 0;
        NextEligibleAt = nextEligibleAt;
        LeaseEpoch = LeaseEpoch.Zero;
        UpdatedAt = updatedAt;
    }

    public TargetId Id { get; private set; }
    public RunId MigrationRunId { get; private set; }
    public TenantId TenantId { get; private set; }
    public HostKey HostKey { get; private set; } = null!;
    public int Ring { get; private set; }
    public int BatchNumber { get; private set; }
    public TargetStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset NextEligibleAt { get; private set; }
    public string? LeaseOwner { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public LeaseEpoch LeaseEpoch { get; private set; }
    public AttemptId? CurrentAttemptId { get; private set; }
    public ErrorClass? LastErrorClass { get; private set; }
    public string? LastSqlState { get; private set; }
    public string? LastErrorSignature { get; private set; }
    public string? SanitizedErrorMessage { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsTerminal => Status is
        TargetStatus.Succeeded or
        TargetStatus.Failed or
        TargetStatus.Skipped or
        TargetStatus.Cancelled;

    public bool IsInFlight => Status is
        TargetStatus.PreflightChecking or
        TargetStatus.Migrating or
        TargetStatus.Verifying;

    public bool IsClaimable => Status is
        TargetStatus.Pending or
        TargetStatus.BlockedByLock;

    public void Claim(
        string leaseOwner,
        AttemptId attemptId,
        DateTimeOffset leaseExpiresAt,
        DateTimeOffset now)
    {
        if (!IsClaimable)
        {
            throw new DomainInvariantException($"Cannot claim target in status {Status}.");
        }

        if (string.IsNullOrWhiteSpace(leaseOwner))
        {
            throw new DomainInvariantException("LeaseOwner is required.");
        }

        if (leaseExpiresAt <= now)
        {
            throw new DomainInvariantException("LeaseExpiresAt must be in the future relative to claim time.");
        }

        Status = TargetStatus.PreflightChecking;
        LeaseOwner = leaseOwner.Trim();
        CurrentAttemptId = attemptId;
        LeaseExpiresAt = leaseExpiresAt;
        LeaseEpoch = LeaseEpoch.Increment();
        AttemptCount = checked(AttemptCount + 1);
        StartedAt ??= now;
        UpdatedAt = now;
    }

    public void BeginMigrating(DateTimeOffset now)
    {
        if (Status != TargetStatus.PreflightChecking)
        {
            throw new DomainInvariantException($"Cannot transition to Migrating from {Status}.");
        }

        Status = TargetStatus.Migrating;
        UpdatedAt = now;
    }

    public void BeginVerifying(DateTimeOffset now)
    {
        if (Status != TargetStatus.Migrating)
        {
            throw new DomainInvariantException($"Cannot transition to Verifying from {Status}.");
        }

        Status = TargetStatus.Verifying;
        UpdatedAt = now;
    }

    public void MarkSucceeded(DateTimeOffset now)
    {
        if (Status != TargetStatus.Verifying)
        {
            throw new DomainInvariantException($"Cannot mark Succeeded from {Status}.");
        }

        Status = TargetStatus.Succeeded;
        ClearLease();
        CompletedAt = now;
        UpdatedAt = now;
    }

    public void DeferByLock(DateTimeOffset nextEligibleAt, string? sanitizedError, DateTimeOffset now)
    {
        if (Status is not (TargetStatus.PreflightChecking or TargetStatus.Migrating))
        {
            throw new DomainInvariantException($"Cannot defer by lock from {Status}.");
        }

        Status = TargetStatus.BlockedByLock;
        NextEligibleAt = nextEligibleAt;
        LastErrorClass = ErrorClass.Transient;
        LastSqlState = "55P03";
        SanitizedErrorMessage = sanitizedError;
        ClearLease();
        UpdatedAt = now;
    }

    public void DeferTransientRetry(
        DateTimeOffset nextEligibleAt,
        string? sqlState,
        string? errorSignature,
        string sanitizedError,
        DateTimeOffset now)
    {
        if (!IsInFlight)
        {
            throw new DomainInvariantException($"Cannot schedule transient retry from {Status}.");
        }

        Status = TargetStatus.Pending;
        NextEligibleAt = nextEligibleAt;
        LastErrorClass = ErrorClass.Transient;
        LastSqlState = sqlState;
        LastErrorSignature = errorSignature;
        SanitizedErrorMessage = sanitizedError;
        ClearLease();
        UpdatedAt = now;
    }

    public void BlockByDrift(string sanitizedError, DateTimeOffset now)
    {
        if (Status is not (TargetStatus.PreflightChecking or TargetStatus.Migrating))
        {
            throw new DomainInvariantException($"Cannot block by drift from {Status}.");
        }

        if (string.IsNullOrWhiteSpace(sanitizedError))
        {
            throw new DomainInvariantException("SanitizedError is required when blocking by drift.");
        }

        Status = TargetStatus.BlockedByDrift;
        SanitizedErrorMessage = sanitizedError;
        ClearLease();
        UpdatedAt = now;
    }

    public void MarkFailed(
        ErrorClass errorClass,
        string? sqlState,
        string? errorSignature,
        string sanitizedError,
        DateTimeOffset now)
    {
        if (!IsInFlight)
        {
            throw new DomainInvariantException($"Cannot mark Failed from {Status}.");
        }

        if (string.IsNullOrWhiteSpace(sanitizedError))
        {
            throw new DomainInvariantException("SanitizedError is required on failure.");
        }

        Status = TargetStatus.Failed;
        LastErrorClass = errorClass;
        LastSqlState = sqlState;
        LastErrorSignature = errorSignature;
        SanitizedErrorMessage = sanitizedError;
        ClearLease();
        CompletedAt = now;
        UpdatedAt = now;
    }

    public void RequeueAfterLeaseExpiry(DateTimeOffset nextEligibleAt, DateTimeOffset now)
    {
        if (!IsInFlight)
        {
            throw new DomainInvariantException($"Cannot requeue expired lease from {Status}.");
        }

        Status = TargetStatus.Pending;
        NextEligibleAt = nextEligibleAt;
        ClearLease();
        UpdatedAt = now;
    }

    public void Quarantine(DateTimeOffset now)
    {
        if (IsTerminal)
        {
            throw new DomainInvariantException($"Cannot quarantine terminal target in status {Status}.");
        }

        Status = TargetStatus.Quarantined;
        ClearLease();
        UpdatedAt = now;
    }

    public void Unquarantine(DateTimeOffset nextEligibleAt, DateTimeOffset now)
    {
        if (Status != TargetStatus.Quarantined)
        {
            throw new DomainInvariantException($"Cannot unquarantine target in status {Status}.");
        }

        Status = TargetStatus.Pending;
        NextEligibleAt = nextEligibleAt;
        UpdatedAt = now;
    }

    public void RequeueByOperator(DateTimeOffset nextEligibleAt, DateTimeOffset now)
    {
        if (Status is not (TargetStatus.Failed or TargetStatus.BlockedByDrift or TargetStatus.Quarantined))
        {
            throw new DomainInvariantException($"Cannot retry target in status {Status}.");
        }

        Status = TargetStatus.Pending;
        NextEligibleAt = nextEligibleAt;
        CompletedAt = null;
        UpdatedAt = now;
    }

    public void Skip(DateTimeOffset now)
    {
        if (Status is not (TargetStatus.Pending or TargetStatus.BlockedByLock or TargetStatus.BlockedByDrift or TargetStatus.Quarantined))
        {
            throw new DomainInvariantException($"Cannot skip target from {Status}.");
        }

        Status = TargetStatus.Skipped;
        ClearLease();
        CompletedAt = now;
        UpdatedAt = now;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (IsTerminal)
        {
            throw new DomainInvariantException($"Cannot cancel terminal target in status {Status}.");
        }

        Status = TargetStatus.Cancelled;
        ClearLease();
        CompletedAt = now;
        UpdatedAt = now;
    }

    private void ClearLease()
    {
        LeaseOwner = null;
        LeaseExpiresAt = null;
        CurrentAttemptId = null;
    }
}
