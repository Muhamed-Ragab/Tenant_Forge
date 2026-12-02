using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Policies;
using TenantForge.Worker.Options;

namespace TenantForge.Worker.Loops;

/// <summary>
/// Reclaims expired worker leases: terminates orphaned tenant backends, waits for exit,
/// checks authoritative <c>__tenantforge_history</c> before requeueing, and reconciles
/// already-committed targets as <c>Succeeded</c> (Invariants I1, I2, I3).
/// </summary>
public sealed class LeaseReclaimerWorker(
    ITargetLeaseStore leaseStore,
    ISecretProvider secretProvider,
    IOrphanSessionTerminator orphanTerminator,
    ITenantHistoryReader historyReader,
    TimeProvider timeProvider,
    IOptions<WorkerOptions> options,
    ILogger<LeaseReclaimerWorker> logger) : BackgroundService
{
    private readonly WorkerOptions _options = options.Value;
    private readonly RetryBackoffPolicy _backoffPolicy = new();

    public async Task<int> ReclaimOnceAsync(CancellationToken cancellationToken)
    {
        var expired = await leaseStore.FindExpiredLeasesAsync(_options.ReclaimBatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (expired.Count == 0)
        {
            return 0;
        }

        var processed = 0;
        foreach (var item in expired)
        {
            try
            {
                var connectionString = await secretProvider
                    .ResolveConnectionStringAsync(item.ConnectionRef, cancellationToken)
                    .ConfigureAwait(false);

                var terminated = await orphanTerminator
                    .TerminateByAttemptAsync(connectionString, item.AttemptId, cancellationToken)
                    .ConfigureAwait(false);

                if (terminated > 0)
                {
                    logger.LogWarning(
                        "Terminated {Count} orphan backend(s) for target {TargetId} (attempt {AttemptId}).",
                        terminated,
                        item.TargetId,
                        item.AttemptId);
                }

                var applied = await historyReader
                    .FindAppliedAsync(connectionString, item.SchemaName, item.PlanSequence, item.AttemptId, cancellationToken)
                    .ConfigureAwait(false);

                if (applied is not null)
                {
                    var reconciled = await leaseStore.TryReconcileSucceededAsync(
                        item.TargetId,
                        item.TenantId,
                        item.PlanSequence,
                        item.LeaseEpoch,
                        cancellationToken).ConfigureAwait(false);

                    if (reconciled)
                    {
                        logger.LogInformation(
                            "Reconciled target {TargetId} as Succeeded from tenant history (epoch {Epoch}).",
                            item.TargetId,
                            item.LeaseEpoch);
                        processed++;
                    }
                }
                else
                {
                    var nextEligibleAt = _backoffPolicy.ComputeNextEligibleAt(
                        Math.Max(1, item.AttemptCount),
                        timeProvider.GetUtcNow());

                    var requeued = await leaseStore.TryRequeueExpiredAsync(
                        item.TargetId,
                        item.LeaseEpoch,
                        nextEligibleAt,
                        _options.QuarantineLeaseLossThreshold,
                        cancellationToken).ConfigureAwait(false);

                    if (requeued)
                    {
                        logger.LogWarning(
                            "Requeued expired target {TargetId} (epoch {Epoch}, attempt {AttemptCount}).",
                            item.TargetId,
                            item.LeaseEpoch,
                            item.AttemptCount);
                        processed++;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error reclaiming expired lease for target {TargetId}.", item.TargetId);
            }
        }

        return processed;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReclaimOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unexpected error in LeaseReclaimerWorker loop.");
            }

            try
            {
                await Task.Delay(_options.ReclaimInterval, timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
