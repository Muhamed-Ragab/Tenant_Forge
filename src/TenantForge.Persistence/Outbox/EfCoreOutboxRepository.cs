using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Security;

namespace TenantForge.Persistence.Outbox;

public sealed class EfCoreOutboxRepository(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    ISecretRedactor secretRedactor,
    TimeProvider? timeProvider = null) : IOutboxRepository
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<IReadOnlyList<OutboxMessageDto>> GetPendingBatchAsync(int batchSize, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();

        var candidates = await db.OutboxMessages
            .AsNoTracking()
            .Where(m => m.DispatchedAt == null)
            .Select(m => new
            {
                m.EventId,
                m.EventType,
                m.AggregateType,
                m.AggregateId,
                m.PayloadJson,
                m.OccurredAt,
                m.NextAttemptAt,
                m.AttemptCount
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return candidates
            .Where(m => m.NextAttemptAt <= now)
            .OrderBy(m => m.OccurredAt)
            .Take(batchSize)
            .Select(m => new OutboxMessageDto(
                m.EventId,
                m.EventType,
                m.AggregateType,
                m.AggregateId,
                m.PayloadJson,
                m.OccurredAt,
                m.AttemptCount))
            .ToList();
    }

    public async Task MarkDispatchedAsync(Guid eventId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var now = _timeProvider.GetUtcNow();

        await db.OutboxMessages
            .Where(m => m.EventId == eventId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.DispatchedAt, now),
                ct)
            .ConfigureAwait(false);
    }

    public async Task MarkFailedAsync(Guid eventId, string sanitizedError, DateTimeOffset nextAttemptAt, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var redacted = secretRedactor.Redact(sanitizedError);

        await db.OutboxMessages
            .Where(m => m.EventId == eventId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.AttemptCount, m => m.AttemptCount + 1)
                .SetProperty(m => m.NextAttemptAt, nextAttemptAt)
                .SetProperty(m => m.LastError, redacted),
                ct)
            .ConfigureAwait(false);
    }

    public async Task<int> PruneDispatchedOlderThanAsync(TimeSpan retention, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var cutoff = _timeProvider.GetUtcNow() - retention;

        var candidates = await db.OutboxMessages
            .Where(m => m.DispatchedAt != null)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var expired = candidates.Where(m => m.DispatchedAt < cutoff).ToList();
        if (expired.Count == 0)
        {
            return 0;
        }

        db.OutboxMessages.RemoveRange(expired);
        return await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
