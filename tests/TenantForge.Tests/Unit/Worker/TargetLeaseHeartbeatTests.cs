using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Enums;
using TenantForge.Worker.Leases;
using TenantForge.Worker.Options;

namespace TenantForge.Tests.Unit.Worker;

public sealed class TargetLeaseHeartbeatTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TickAsync_CancelsLeaseToken_WhenRenewalAffectsZeroRows()
    {
        var time = new FakeTimeProvider(BaseTime);
        var store = new StubLeaseStore((_, _, _) =>
            Task.FromResult<IReadOnlyList<LeaseRenewalResult>>([new LeaseRenewalResult(Guid.Empty, false, null)]));

        var heartbeat = new TargetLeaseHeartbeat(
            store,
            time,
            Microsoft.Extensions.Options.Options.Create(new WorkerOptions
            {
                WorkerId = "w1",
                LeaseTtl = TimeSpan.FromSeconds(30),
                LeaseSafetyMargin = TimeSpan.FromSeconds(5)
            }),
            NullLogger<TargetLeaseHeartbeat>.Instance);

        var targetId = Guid.NewGuid();
        store.NextRenewal = (id, _) => [new LeaseRenewalResult(id, false, null)];

        using var reg = heartbeat.Register(targetId, 1, BaseTime.AddSeconds(30));
        Assert.False(reg.Token.IsCancellationRequested);

        await heartbeat.TickAsync(CancellationToken.None);

        Assert.True(reg.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task TickAsync_SelfFencesLocally_WhenMonotonicDeadlineExpiresDuringPartition()
    {
        var time = new FakeTimeProvider(BaseTime);
        var store = new StubLeaseStore((_, _, _) => throw new TimeoutException("Control plane unreachable"));

        var heartbeat = new TargetLeaseHeartbeat(
            store,
            time,
            Microsoft.Extensions.Options.Options.Create(new WorkerOptions
            {
                WorkerId = "w1",
                LeaseTtl = TimeSpan.FromSeconds(30),
                LeaseSafetyMargin = TimeSpan.FromSeconds(5)
            }),
            NullLogger<TargetLeaseHeartbeat>.Instance);

        var targetId = Guid.NewGuid();
        using var reg = heartbeat.Register(targetId, 1, BaseTime.AddSeconds(30));

        // Before local deadline (BaseTime + 25s): exception does not fence yet.
        time.Advance(TimeSpan.FromSeconds(10));
        await heartbeat.TickAsync(CancellationToken.None);
        Assert.False(reg.Token.IsCancellationRequested);

        // At/past local deadline (BaseTime + 25s): self-fences immediately.
        time.Advance(TimeSpan.FromSeconds(15));
        await heartbeat.TickAsync(CancellationToken.None);
        Assert.True(reg.Token.IsCancellationRequested);
    }

    private sealed class StubLeaseStore(
        Func<string, IReadOnlyList<LeaseRenewalItem>, TimeSpan, Task<IReadOnlyList<LeaseRenewalResult>>> onRenew)
        : ITargetLeaseStore
    {
        public Func<Guid, long, IReadOnlyList<LeaseRenewalResult>>? NextRenewal { get; set; }

        public Task<IReadOnlyList<LeaseRenewalResult>> RenewLeasesAsync(
            string workerId,
            IReadOnlyList<LeaseRenewalItem> leases,
            TimeSpan leaseTtl,
            CancellationToken cancellationToken = default)
        {
            if (NextRenewal is not null && leases.Count > 0)
            {
                return Task.FromResult(NextRenewal(leases[0].TargetId, leases[0].LeaseEpoch));
            }

            return onRenew(workerId, leases, leaseTtl);
        }

        public Task<ClaimedTargetWork?> TryClaimNextAsync(string workerId, TimeSpan leaseTtl, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryMarkMigratingAsync(Guid targetId, string leaseOwner, long leaseEpoch, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryMarkVerifyingAsync(Guid targetId, string leaseOwner, long leaseEpoch, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryMarkSucceededAsync(Guid targetId, Guid tenantId, long planSequence, string leaseOwner, long leaseEpoch, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryScheduleRetryAsync(Guid targetId, string leaseOwner, long leaseEpoch, DateTimeOffset nextEligibleAt, ErrorClass errorClass, string? sqlState, string? errorSignature, string sanitizedError, bool isLockContention, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryMarkBlockedByDriftAsync(Guid targetId, string leaseOwner, long leaseEpoch, string sanitizedError, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryMarkFailedAsync(Guid targetId, string leaseOwner, long leaseEpoch, ErrorClass errorClass, string? sqlState, string? errorSignature, string sanitizedError, CancellationToken ct = default) => throw new NotImplementedException();
        public Task PauseHostForResourceErrorAsync(string hostKey, string reason, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<ExpiredLeaseWork>> FindExpiredLeasesAsync(int batchSize, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryReconcileSucceededAsync(Guid targetId, Guid tenantId, long planSequence, long expectedLeaseEpoch, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> TryRequeueExpiredAsync(Guid targetId, long expectedLeaseEpoch, DateTimeOffset nextEligibleAt, int quarantineThreshold, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
