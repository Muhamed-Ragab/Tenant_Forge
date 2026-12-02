using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TenantForge.Application.Abstractions;

namespace TenantForge.Worker.Loops;

/// <summary>
/// Polls unsent <c>outbox_messages</c>, emits sanitized events, and prunes expired dispatched rows.
/// </summary>
public sealed class OutboxDispatcherWorker(
    IOutboxRepository outboxRepository,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcherWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    public async Task<int> DispatchOnceAsync(CancellationToken ct)
    {
        var pending = await outboxRepository.GetPendingBatchAsync(50, ct).ConfigureAwait(false);
        var dispatched = 0;

        foreach (var msg in pending)
        {
            try
            {
                logger.LogInformation(
                    "Outbox event {EventId} ({EventType}) for {AggregateType}:{AggregateId}",
                    msg.EventId,
                    msg.EventType,
                    msg.AggregateType,
                    msg.AggregateId);

                await outboxRepository.MarkDispatchedAsync(msg.EventId, ct).ConfigureAwait(false);
                dispatched++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await outboxRepository.MarkFailedAsync(
                    msg.EventId,
                    ex.Message,
                    timeProvider.GetUtcNow().AddSeconds(15),
                    ct).ConfigureAwait(false);
            }
        }

        await outboxRepository.PruneDispatchedOlderThanAsync(Retention, ct).ConfigureAwait(false);
        return dispatched;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error in OutboxDispatcherWorker.");
            }

            try
            {
                await Task.Delay(PollInterval, timeProvider, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
