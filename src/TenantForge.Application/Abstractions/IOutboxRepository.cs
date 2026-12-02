namespace TenantForge.Application.Abstractions;

public sealed record OutboxMessageDto(
    Guid EventId,
    string EventType,
    string AggregateType,
    string AggregateId,
    string PayloadJson,
    DateTimeOffset OccurredAt,
    int AttemptCount);

/// <summary>
/// Outbox persistence port for sanitized at-least-once event dispatch and retention pruning (Invariant I7).
/// </summary>
public interface IOutboxRepository
{
    Task<IReadOnlyList<OutboxMessageDto>> GetPendingBatchAsync(int batchSize, CancellationToken ct = default);
    Task MarkDispatchedAsync(Guid eventId, CancellationToken ct = default);
    Task MarkFailedAsync(Guid eventId, string sanitizedError, DateTimeOffset nextAttemptAt, CancellationToken ct = default);
    Task<int> PruneDispatchedOlderThanAsync(TimeSpan retention, CancellationToken ct = default);
}
