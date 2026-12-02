using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

/// <summary>
/// Coordinates the rollout of a single immutable MigrationPlan across a scoped fleet.
/// </summary>
public sealed class MigrationRun
{
    private MigrationRun() { }

    public MigrationRun(
        RunId id,
        PlanId migrationPlanId,
        string createdBy,
        int maxParallelism,
        TimeoutPolicy timeoutPolicy,
        BreakerPolicy breakerPolicy,
        RolloutPolicy rolloutPolicy,
        DateTimeOffset createdAt,
        bool includeNewTenants = false)
    {
        if (string.IsNullOrWhiteSpace(createdBy))
        {
            throw new DomainInvariantException("CreatedBy is required.");
        }

        if (maxParallelism <= 0)
        {
            throw new DomainInvariantException("MaxParallelism must be positive.");
        }

        Id = id;
        MigrationPlanId = migrationPlanId;
        CreatedBy = createdBy.Trim();
        RowVersion = 1;
        Status = MigrationRunStatus.Draft;
        IncludeNewTenants = includeNewTenants;
        MaxParallelism = maxParallelism;
        TimeoutPolicy = timeoutPolicy ?? throw new ArgumentNullException(nameof(timeoutPolicy));
        BreakerPolicy = breakerPolicy ?? throw new ArgumentNullException(nameof(breakerPolicy));
        RolloutPolicy = rolloutPolicy ?? throw new ArgumentNullException(nameof(rolloutPolicy));
        CreatedAt = createdAt;
    }

    public RunId Id { get; private set; }
    public PlanId MigrationPlanId { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public long RowVersion { get; private set; }
    public MigrationRunStatus Status { get; private set; }
    public MigrationRunStatus? PausedFromStatus { get; private set; }
    public string? PauseReason { get; private set; }
    public bool IncludeNewTenants { get; private set; }
    public int MaxParallelism { get; private set; }
    public TimeoutPolicy TimeoutPolicy { get; private set; } = null!;
    public BreakerPolicy BreakerPolicy { get; private set; } = null!;
    public RolloutPolicy RolloutPolicy { get; private set; } = null!;
    public DateTimeOffset? CanarySoakUntil { get; private set; }
    public string? CanaryApprovedBy { get; private set; }
    public DateTimeOffset? CanaryApprovedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public bool IsTerminal => Status is
        MigrationRunStatus.Completed or
        MigrationRunStatus.CompletedWithExceptions or
        MigrationRunStatus.Aborted;

    public void StartCanary(
        bool lintPassed,
        bool dependenciesSatisfied,
        bool planApproved,
        bool hasConflictingActiveRun,
        int targetCount,
        DateTimeOffset now)
    {
        if (Status != MigrationRunStatus.Draft)
        {
            throw new DomainInvariantException($"Cannot start canary from status {Status}.");
        }

        if (!lintPassed)
        {
            throw new DomainInvariantException("Cannot start run: plan lint did not pass.");
        }

        if (!dependenciesSatisfied)
        {
            throw new DomainInvariantException("Cannot start run: prerequisite plan dependencies are not satisfied.");
        }

        if (!planApproved)
        {
            throw new DomainInvariantException("Cannot start run: required plan approval is missing.");
        }

        if (hasConflictingActiveRun)
        {
            throw new DomainInvariantException("Cannot start run: a conflicting active run exists.");
        }

        if (targetCount < 1)
        {
            throw new DomainInvariantException("Cannot start run with zero targets.");
        }

        Status = MigrationRunStatus.CanaryRunning;
        StartedAt = now;
        IncrementRowVersion();
    }

    public void StartCanarySoak(DateTimeOffset now)
    {
        if (Status != MigrationRunStatus.CanaryRunning)
        {
            throw new DomainInvariantException($"Cannot start canary soak from status {Status}.");
        }

        if (CanarySoakUntil.HasValue)
        {
            return;
        }

        CanarySoakUntil = now + RolloutPolicy.CanarySoakDuration;
        IncrementRowVersion();
    }

    public void ApproveCanary(string approver, DateTimeOffset now)
    {
        if (Status is not (MigrationRunStatus.CanaryRunning or MigrationRunStatus.Paused))
        {
            throw new DomainInvariantException($"Cannot approve canary from status {Status}.");
        }

        if (string.IsNullOrWhiteSpace(approver))
        {
            throw new DomainInvariantException("Canary approver identity is required.");
        }

        CanaryApprovedBy = approver.Trim();
        CanaryApprovedAt = now;
        IncrementRowVersion();
    }

    public void PromoteToRollingOut(bool allCanariesSucceeded, DateTimeOffset now)
    {
        if (Status != MigrationRunStatus.CanaryRunning)
        {
            throw new DomainInvariantException($"Cannot promote to RollingOut from status {Status}.");
        }

        if (!allCanariesSucceeded)
        {
            throw new DomainInvariantException("Cannot promote to RollingOut: not all canary targets have succeeded.");
        }

        if (RolloutPolicy.CanarySoakDuration > TimeSpan.Zero)
        {
            if (!CanarySoakUntil.HasValue)
            {
                throw new DomainInvariantException("Cannot promote to RollingOut: canary soak has not started.");
            }

            if (now < CanarySoakUntil.Value)
            {
                throw new DomainInvariantException("Cannot promote to RollingOut: canary soak duration has not elapsed.");
            }
        }

        if (RolloutPolicy.RequireManualCanaryApproval && string.IsNullOrWhiteSpace(CanaryApprovedBy))
        {
            throw new DomainInvariantException("Cannot promote to RollingOut: manual canary approval is required.");
        }

        Status = MigrationRunStatus.RollingOut;
        IncrementRowVersion();
    }

    public void Pause(string reason, DateTimeOffset now)
    {
        if (Status is not (MigrationRunStatus.CanaryRunning or MigrationRunStatus.RollingOut))
        {
            throw new DomainInvariantException($"Cannot pause run from status {Status}.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainInvariantException("Pause reason is required.");
        }

        PausedFromStatus = Status;
        Status = MigrationRunStatus.Paused;
        PauseReason = reason.Trim();
        IncrementRowVersion();
    }

    public void Resume(bool gatesSatisfied)
    {
        if (Status != MigrationRunStatus.Paused)
        {
            throw new DomainInvariantException($"Cannot resume run from status {Status}.");
        }

        if (!gatesSatisfied)
        {
            throw new DomainInvariantException("Cannot resume run: safety gates are not satisfied.");
        }

        Status = PausedFromStatus ?? MigrationRunStatus.RollingOut;
        PausedFromStatus = null;
        PauseReason = null;
        IncrementRowVersion();
    }

    public void Abort(DateTimeOffset now)
    {
        if (IsTerminal)
        {
            throw new DomainInvariantException($"Cannot abort run in terminal status {Status}.");
        }

        Status = MigrationRunStatus.Aborted;
        CompletedAt = now;
        IncrementRowVersion();
    }

    public void Complete(bool allTargetsSucceededOrSkipped, DateTimeOffset now)
    {
        if (Status != MigrationRunStatus.RollingOut)
        {
            throw new DomainInvariantException($"Cannot complete run from status {Status}.");
        }

        if (!allTargetsSucceededOrSkipped)
        {
            throw new DomainInvariantException(
                "Cannot mark run Completed while failed, quarantined, blocked, or in-flight targets remain.");
        }

        Status = MigrationRunStatus.Completed;
        CompletedAt = now;
        IncrementRowVersion();
    }

    public void CompleteWithExceptions(
        bool noWorkRemainsInFlightOrClaimable,
        bool hasExceptions,
        DateTimeOffset now)
    {
        if (Status != MigrationRunStatus.RollingOut)
        {
            throw new DomainInvariantException($"Cannot complete run with exceptions from status {Status}.");
        }

        if (!noWorkRemainsInFlightOrClaimable)
        {
            throw new DomainInvariantException(
                "Cannot finish run while claimable or in-flight targets remain.");
        }

        if (!hasExceptions)
        {
            throw new DomainInvariantException(
                "Use Complete() when no failed, quarantined, or drift-blocked targets exist.");
        }

        Status = MigrationRunStatus.CompletedWithExceptions;
        CompletedAt = now;
        IncrementRowVersion();
    }

    private void IncrementRowVersion() => RowVersion = checked(RowVersion + 1);
}
