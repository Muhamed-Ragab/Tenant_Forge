using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Coordination;

/// <summary>
/// EF Core implementation of <see cref="IStepProgressRepository"/> verifying the parent target's
/// <c>(target_id, lease_owner, lease_epoch)</c> fence before recording progress (Invariant I3).
/// </summary>
public sealed class StepProgressRepository(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    TimeProvider? timeProvider = null) : IStepProgressRepository
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<StepProgressSnapshot?> GetAsync(
        Guid targetId,
        string stepKey,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);

        return await db.TargetStepProgress
            .AsNoTracking()
            .Where(p => p.TargetId == id && p.StepKey == stepKey)
            .Select(p => new StepProgressSnapshot(
                p.TargetId.Value,
                p.StepKey,
                p.Status,
                p.CursorJson,
                p.RowsProcessed,
                p.AttemptId != null ? p.AttemptId.Value.Value : null))
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> TryUpsertFencedAsync(
        Guid targetId,
        string stepKey,
        string leaseOwner,
        long leaseEpoch,
        Guid attemptId,
        StepProgressStatus status,
        long rowsProcessed,
        string? cursorJson,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);

        var leaseValid = await db.TenantMigrationTargets
            .AsNoTracking()
            .AnyAsync(
                t => t.Id == id &&
                     t.LeaseOwner == leaseOwner &&
                     t.LeaseEpoch == epoch &&
                     (t.Status == TargetStatus.PreflightChecking ||
                      t.Status == TargetStatus.Migrating ||
                      t.Status == TargetStatus.Verifying),
                cancellationToken)
            .ConfigureAwait(false);

        if (!leaseValid)
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        var existing = await db.TargetStepProgress
            .SingleOrDefaultAsync(p => p.TargetId == id && p.StepKey == stepKey, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            existing = new TargetStepProgress(id, stepKey, now);
            existing.RecordProgress(status, new AttemptId(attemptId), rowsProcessed, cursorJson, now);
            db.TargetStepProgress.Add(existing);
        }
        else
        {
            existing.RecordProgress(status, new AttemptId(attemptId), rowsProcessed, cursorJson, now);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
