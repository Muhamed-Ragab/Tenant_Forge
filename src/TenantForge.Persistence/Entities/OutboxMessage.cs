namespace TenantForge.Persistence.Entities;

/// <summary>
/// Transactional outbox record for at-least-once sanitized event dispatch.
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage() { }

    public OutboxMessage(
        Guid eventId,
        string eventType,
        string aggregateType,
        string aggregateId,
        string payloadJson,
        DateTimeOffset occurredAt)
    {
        EventId = eventId;
        EventType = eventType;
        AggregateType = aggregateType;
        AggregateId = aggregateId;
        PayloadJson = payloadJson;
        OccurredAt = occurredAt;
        AttemptCount = 0;
        NextAttemptAt = occurredAt;
    }

    public Guid EventId { get; private set; }
    public string EventType { get; private set; } = null!;
    public string AggregateType { get; private set; } = null!;
    public string AggregateId { get; private set; } = null!;
    public string PayloadJson { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? DispatchedAt { get; private set; }
    public string? LastError { get; private set; }
}
