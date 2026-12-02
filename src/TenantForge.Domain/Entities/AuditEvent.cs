using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

/// <summary>
/// Append-only security and operational audit event.
/// </summary>
public sealed class AuditEvent
{
    private AuditEvent() { }

    public AuditEvent(
        AuditEventId id,
        DateTimeOffset occurredAt,
        string actorId,
        string actorRole,
        string action,
        string subjectType,
        string subjectId,
        string correlationId,
        string? reason = null,
        string? beforeStateJson = null,
        string? afterStateJson = null,
        string? idempotencyKey = null)
    {
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw new DomainInvariantException("ActorId is required.");
        }

        if (string.IsNullOrWhiteSpace(actorRole))
        {
            throw new DomainInvariantException("ActorRole is required.");
        }

        if (string.IsNullOrWhiteSpace(action))
        {
            throw new DomainInvariantException("Action is required.");
        }

        if (string.IsNullOrWhiteSpace(subjectType))
        {
            throw new DomainInvariantException("SubjectType is required.");
        }

        if (string.IsNullOrWhiteSpace(subjectId))
        {
            throw new DomainInvariantException("SubjectId is required.");
        }

        if (string.IsNullOrWhiteSpace(correlationId))
        {
            throw new DomainInvariantException("CorrelationId is required.");
        }

        Id = id;
        OccurredAt = occurredAt;
        ActorId = actorId.Trim();
        ActorRole = actorRole.Trim();
        Action = action.Trim();
        SubjectType = subjectType.Trim();
        SubjectId = subjectId.Trim();
        CorrelationId = correlationId.Trim();
        Reason = reason?.Trim();
        BeforeStateJson = beforeStateJson;
        AfterStateJson = afterStateJson;
        IdempotencyKey = idempotencyKey?.Trim();
    }

    public AuditEventId Id { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string ActorId { get; private set; } = null!;
    public string ActorRole { get; private set; } = null!;
    public string Action { get; private set; } = null!;
    public string SubjectType { get; private set; } = null!;
    public string SubjectId { get; private set; } = null!;
    public string? Reason { get; private set; }
    public string? BeforeStateJson { get; private set; }
    public string? AfterStateJson { get; private set; }
    public string CorrelationId { get; private set; } = null!;
    public string? IdempotencyKey { get; private set; }
}
