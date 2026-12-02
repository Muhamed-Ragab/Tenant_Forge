using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TenantForge.Application.Abstractions;

namespace TenantForge.Worker.Loops;

/// <summary>
/// Periodic idempotent safety net advancing canary/batch gates, evaluating circuit breakers,
/// and finalizing completed runs (Invariants I5, I8).
/// </summary>
public sealed class RunReconcilerWorker(
    IRolloutOrchestrator rolloutOrchestrator,
    TimeProvider timeProvider,
    ILogger<RunReconcilerWorker> logger) : BackgroundService
{
    private static readonly TimeSpan ReconcileInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await rolloutOrchestrator.EvaluateActiveRunsAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in RunReconcilerWorker loop.");
            }

            try
            {
                await Task.Delay(ReconcileInterval, timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
