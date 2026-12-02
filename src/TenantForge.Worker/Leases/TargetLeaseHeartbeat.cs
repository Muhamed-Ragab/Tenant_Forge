using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TenantForge.Application.Abstractions;
using TenantForge.Worker.Options;

namespace TenantForge.Worker.Leases;

/// <summary>
/// Batched control-plane lease renewal loop with monotonic local deadline self-fencing (Invariants I3, I4).
/// Uses a single shared <see cref="ITargetLeaseStore"/> data source rather than one connection per target.
/// </summary>
public sealed class TargetLeaseHeartbeat(
    ITargetLeaseStore leaseStore,
    TimeProvider timeProvider,
    IOptions<WorkerOptions> options,
    ILogger<TargetLeaseHeartbeat> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<Guid, ActiveLease> _activeLeases = new();
    private readonly WorkerOptions _options = options.Value;

    public LeaseRegistration Register(Guid targetId, long leaseEpoch, DateTimeOffset leaseExpiresAt)
    {
        var cts = new CancellationTokenSource();
        var active = new ActiveLease(targetId, leaseEpoch, cts, leaseExpiresAt - _options.LeaseSafetyMargin);
        _activeLeases[targetId] = active;
        return new LeaseRegistration(this, targetId, cts);
    }

    internal void Unregister(Guid targetId)
    {
        if (_activeLeases.TryRemove(targetId, out var lease))
        {
            lease.Dispose();
        }
    }

    /// <summary>
    /// Executes one renewal + local-deadline fencing tick. Exposed internally for deterministic testing.
    /// </summary>
    public async Task TickAsync(CancellationToken cancellationToken)
    {
        if (_activeLeases.IsEmpty)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var toRenew = new List<LeaseRenewalItem>();

        foreach (var kvp in _activeLeases)
        {
            var lease = kvp.Value;
            if (now >= lease.LocalDeadlineUtc)
            {
                TriggerSelfFence(lease, "Monotonic local lease deadline reached.");
                continue;
            }

            toRenew.Add(new LeaseRenewalItem(lease.TargetId, lease.LeaseEpoch));
        }

        if (toRenew.Count == 0)
        {
            return;
        }

        IReadOnlyList<LeaseRenewalResult> results;
        try
        {
            results = await leaseStore.RenewLeasesAsync(
                _options.WorkerId,
                toRenew,
                _options.LeaseTtl,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Heartbeat renewal failed; checking monotonic local deadlines.");
            var afterFailureNow = timeProvider.GetUtcNow();
            foreach (var item in toRenew)
            {
                if (_activeLeases.TryGetValue(item.TargetId, out var lease) &&
                    afterFailureNow >= lease.LocalDeadlineUtc)
                {
                    TriggerSelfFence(lease, "Heartbeat renewal failed and local deadline expired.");
                }
            }

            return;
        }

        foreach (var result in results)
        {
            if (!_activeLeases.TryGetValue(result.TargetId, out var lease))
            {
                continue;
            }

            if (!result.Renewed || result.NewLeaseExpiresAt is null)
            {
                TriggerSelfFence(lease, "Heartbeat affected 0 rows (lease lost or reclaimed).");
            }
            else
            {
                lease.LocalDeadlineUtc = result.NewLeaseExpiresAt.Value - _options.LeaseSafetyMargin;
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in TargetLeaseHeartbeat loop.");
            }

            try
            {
                await Task.Delay(_options.HeartbeatInterval, timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private void TriggerSelfFence(ActiveLease lease, string reason)
    {
        if (_activeLeases.TryRemove(lease.TargetId, out _))
        {
            logger.LogWarning(
                "Self-fencing target {TargetId} (epoch {LeaseEpoch}): {Reason}",
                lease.TargetId,
                lease.LeaseEpoch,
                reason);
            lease.CancelAndDispose();
        }
    }

    private sealed class ActiveLease(
        Guid targetId,
        long leaseEpoch,
        CancellationTokenSource cts,
        DateTimeOffset localDeadlineUtc) : IDisposable
    {
        public Guid TargetId { get; } = targetId;
        public long LeaseEpoch { get; } = leaseEpoch;
        public DateTimeOffset LocalDeadlineUtc { get; set; } = localDeadlineUtc;

        public void CancelAndDispose()
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public void Dispose() => cts.Dispose();
    }

    public sealed class LeaseRegistration(
        TargetLeaseHeartbeat owner,
        Guid targetId,
        CancellationTokenSource cts) : IDisposable
    {
        public CancellationToken Token => cts.Token;

        public void Dispose() => owner.Unregister(targetId);
    }
}
