using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TenantForge.Application.Abstractions;
using TenantForge.Worker.Execution;
using TenantForge.Worker.Options;

namespace TenantForge.Worker.Loops;

/// <summary>
/// Hot-path claim and execution loop without mediator indirection (Invariants I2, I3, I6).
/// </summary>
public sealed class TargetClaimWorker(
    ITargetLeaseStore leaseStore,
    TargetExecutionRunner runner,
    TimeProvider timeProvider,
    IOptions<WorkerOptions> options,
    ILogger<TargetClaimWorker> logger) : BackgroundService
{
    private readonly WorkerOptions _options = options.Value;

    public async Task<bool> ClaimAndExecuteOnceAsync(CancellationToken cancellationToken)
    {
        var claimed = await leaseStore.TryClaimNextAsync(
            _options.WorkerId,
            _options.LeaseTtl,
            cancellationToken).ConfigureAwait(false);

        if (claimed is null)
        {
            return false;
        }

        await runner.RunAsync(claimed, cancellationToken).ConfigureAwait(false);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var concurrencyGate = new SemaphoreSlim(_options.MaxLocalConcurrency, _options.MaxLocalConcurrency);
        var inFlight = new List<Task>();

        while (!stoppingToken.IsCancellationRequested)
        {
            await concurrencyGate.WaitAsync(stoppingToken).ConfigureAwait(false);

            ClaimedTargetWork? claimed = null;
            try
            {
                claimed = await leaseStore.TryClaimNextAsync(
                    _options.WorkerId,
                    _options.LeaseTtl,
                    stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                concurrencyGate.Release();
                break;
            }
            catch (Exception ex)
            {
                concurrencyGate.Release();
                logger.LogError(ex, "Error claiming next target.");
                await Task.Delay(_options.ClaimPollInterval, timeProvider, stoppingToken).ConfigureAwait(false);
                continue;
            }

            if (claimed is null)
            {
                concurrencyGate.Release();
                await Task.Delay(_options.ClaimPollInterval, timeProvider, stoppingToken).ConfigureAwait(false);
                continue;
            }

            var task = RunWithReleaseAsync(claimed, concurrencyGate, stoppingToken);
            inFlight.Add(task);
            inFlight.RemoveAll(t => t.IsCompleted);
        }

        if (inFlight.Count > 0)
        {
            await Task.WhenAll(inFlight).ConfigureAwait(false);
        }
    }

    private async Task RunWithReleaseAsync(
        ClaimedTargetWork claimed,
        SemaphoreSlim gate,
        CancellationToken stoppingToken)
    {
        try
        {
            await runner.RunAsync(claimed, stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Unhandled error executing target {TargetId}.", claimed.TargetId);
        }
        finally
        {
            gate.Release();
        }
    }
}
