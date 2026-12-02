using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Persistence.Entities;

namespace TenantForge.Persistence.System;

public sealed class EfCoreIdempotencyStore(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    TimeProvider? timeProvider = null) : IIdempotencyStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<IdempotencyEntry?> TryGetAsync(
        string key,
        string routeKey,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await db.IdempotencyRecords
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.IdempotencyKey == key && x.RouteKey == routeKey, cancellationToken)
            .ConfigureAwait(false);

        return record is null
            ? null
            : new IdempotencyEntry(record.StatusCode, record.ResponseBodyJson);
    }

    public async Task SaveAsync(
        string key,
        string routeKey,
        int statusCode,
        string responseBodyJson,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var exists = await db.IdempotencyRecords
            .AnyAsync(x => x.IdempotencyKey == key && x.RouteKey == routeKey, cancellationToken)
            .ConfigureAwait(false);

        if (exists)
        {
            return;
        }

        db.IdempotencyRecords.Add(new IdempotencyRecord
        {
            IdempotencyKey = key,
            RouteKey = routeKey,
            StatusCode = statusCode,
            ResponseBodyJson = responseBodyJson,
            CreatedAt = _timeProvider.GetUtcNow()
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
