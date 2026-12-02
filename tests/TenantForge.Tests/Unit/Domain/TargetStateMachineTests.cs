using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Unit.Domain;

public sealed class TargetStateMachineTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static TenantMigrationTarget CreatePendingTarget() =>
        new(
            TargetId.New(),
            RunId.New(),
            TenantId.New(),
            new HostKey("pg-primary-01"),
            ring: 0,
            batchNumber: 0,
            BaseTime,
            BaseTime);

    [Fact]
    public void HappyPath_TransitionsForwardAndClearsLeaseOnSuccess()
    {
        var target = CreatePendingTarget();

        target.Claim("worker-1", AttemptId.New(), BaseTime.AddSeconds(30), BaseTime);
        Assert.Equal(TargetStatus.PreflightChecking, target.Status);
        Assert.Equal(1, target.LeaseEpoch.Value);
        Assert.Equal(1, target.AttemptCount);

        target.BeginMigrating(BaseTime.AddSeconds(1));
        Assert.Equal(TargetStatus.Migrating, target.Status);

        target.BeginVerifying(BaseTime.AddSeconds(2));
        Assert.Equal(TargetStatus.Verifying, target.Status);

        target.MarkSucceeded(BaseTime.AddSeconds(3));
        Assert.Equal(TargetStatus.Succeeded, target.Status);
        Assert.True(target.IsTerminal);
        Assert.Null(target.LeaseOwner);
        Assert.Null(target.LeaseExpiresAt);
        Assert.Null(target.CurrentAttemptId);
    }

    [Fact]
    public void LeaseExpiryRequeue_PreservesMonotonicEpochAcrossReclaims()
    {
        var target = CreatePendingTarget();
        target.Claim("worker-1", AttemptId.New(), BaseTime.AddSeconds(30), BaseTime);
        target.BeginMigrating(BaseTime.AddSeconds(1));

        target.RequeueAfterLeaseExpiry(BaseTime.AddSeconds(31), BaseTime.AddSeconds(31));
        Assert.Equal(TargetStatus.Pending, target.Status);
        Assert.Equal(1, target.LeaseEpoch.Value);

        target.Claim("worker-2", AttemptId.New(), BaseTime.AddSeconds(61), BaseTime.AddSeconds(31));
        Assert.Equal(TargetStatus.PreflightChecking, target.Status);
        Assert.Equal(2, target.LeaseEpoch.Value);
        Assert.Equal(2, target.AttemptCount);
    }

    [Fact]
    public void SucceededTarget_CannotBeRolledBackOrReclaimed()
    {
        var target = CreatePendingTarget();
        target.Claim("worker-1", AttemptId.New(), BaseTime.AddSeconds(30), BaseTime);
        target.BeginMigrating(BaseTime.AddSeconds(1));
        target.BeginVerifying(BaseTime.AddSeconds(2));
        target.MarkSucceeded(BaseTime.AddSeconds(3));

        Assert.Throws<DomainInvariantException>(() =>
            target.Claim("worker-2", AttemptId.New(), BaseTime.AddSeconds(60), BaseTime.AddSeconds(4)));
        Assert.Throws<DomainInvariantException>(() => target.Cancel(BaseTime.AddSeconds(4)));
        Assert.Throws<DomainInvariantException>(() => target.Quarantine(BaseTime.AddSeconds(4)));
        Assert.Throws<DomainInvariantException>(() =>
            target.MarkFailed(ErrorClass.Deterministic, "42000", "sig", "err", BaseTime.AddSeconds(4)));
    }

    [Fact]
    public void BlockByDrift_SucceedsFromMigrating_ForInTransactionL1Check()
    {
        var target = CreatePendingTarget();
        target.Claim("worker-1", AttemptId.New(), BaseTime.AddSeconds(30), BaseTime);
        target.BeginMigrating(BaseTime.AddSeconds(1));

        target.BlockByDrift("L1 precondition failed", BaseTime.AddSeconds(2));

        Assert.Equal(TargetStatus.BlockedByDrift, target.Status);
        Assert.Null(target.LeaseOwner);
    }
}
