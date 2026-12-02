using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Policies;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Persistence.Rollouts;

/// <summary>
/// EF Core implementation of <see cref="IRolloutOrchestrator"/> that advances canary/batch gates,
/// trips circuit breakers idempotently, and finalizes runs to <c>Completed</c> or
/// <c>CompletedWithExceptions</c> (Invariants I5, I8).
/// </summary>
public sealed class EfCoreRolloutOrchestrator(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    TimeProvider timeProvider,
    ILogger<EfCoreRolloutOrchestrator> logger) : IRolloutOrchestrator
{
    private readonly CircuitBreakerEvaluator _breakerEvaluator = new();

    public async Task EvaluateActiveRunsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var activeRunIds = await db.MigrationRuns
            .AsNoTracking()
            .Where(r => r.Status == MigrationRunStatus.CanaryRunning || r.Status == MigrationRunStatus.RollingOut)
            .Select(r => r.Id.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var runId in activeRunIds)
        {
            await EvaluateRunAsync(runId, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> EvaluateRunAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var id = new RunId(runId);
        var run = await db.MigrationRuns
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (run is null || run.Status is not (MigrationRunStatus.CanaryRunning or MigrationRunStatus.RollingOut))
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        var targets = await db.TenantMigrationTargets
            .AsNoTracking()
            .Where(t => t.MigrationRunId == id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var now = timeProvider.GetUtcNow();

        // 1. Evaluate circuit breaker first (idempotent if already paused).
        var samples = targets.Select(t => new BreakerTargetSample(
            t.Id.Value,
            t.TenantId.Value,
            t.Ring,
            t.Status,
            t.LastErrorClass,
            t.LastErrorSignature,
            t.UpdatedAt)).ToList();

        var breakerDecision = _breakerEvaluator.Evaluate(run.BreakerPolicy, samples);
        if (breakerDecision.ShouldTrip)
        {
            var reason = $"BreakerTripped: {breakerDecision.Reason}";
            run.Pause(reason, now);
            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                now,
                "system-breaker",
                "System",
                "RunBreakerTripped",
                "MigrationRun",
                run.Id.ToString(),
                Guid.NewGuid().ToString("N"),
                reason: reason));

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

            logger.LogWarning("Circuit breaker tripped for run {RunId}: {Reason}", runId, reason);
            return true;
        }

        // 2. Advance CanaryRunning -> soak -> RollingOut.
        if (run.Status == MigrationRunStatus.CanaryRunning)
        {
            var canaryTargets = targets.Where(t => t.Ring == 0).ToList();
            var allCanarySucceeded = canaryTargets.Count > 0 && canaryTargets.All(t => t.Status == TargetStatus.Succeeded);

            if (allCanarySucceeded && run.CanarySoakUntil is null && run.RolloutPolicy.CanarySoakDuration > TimeSpan.Zero)
            {
                run.StartCanarySoak(now);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }

            if (allCanarySucceeded &&
                (run.CanarySoakUntil is null || now >= run.CanarySoakUntil.Value) &&
                (!run.RolloutPolicy.RequireManualCanaryApproval || !string.IsNullOrWhiteSpace(run.CanaryApprovedBy)))
            {
                var nonCanaryCount = targets.Count(t => t.Ring > 0);
                if (nonCanaryCount > 0)
                {
                    run.PromoteToRollingOut(allCanariesSucceeded: true, now);
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return true;
                }
            }
        }

        // 3. Finalize run when no active/pending targets remain (Quarantined excluded from active work).
        var hasRemainingActive = targets.Any(t => t.Status is
            TargetStatus.Pending or
            TargetStatus.BlockedByLock or
            TargetStatus.PreflightChecking or
            TargetStatus.Migrating or
            TargetStatus.Verifying);

        if (!hasRemainingActive && targets.Count > 0)
        {
            var hasExceptions = targets.Any(t => t.Status is
                TargetStatus.Failed or
                TargetStatus.BlockedByDrift or
                TargetStatus.Quarantined);

            if (!hasExceptions)
            {
                run.Complete(allTargetsSucceededOrSkipped: true, now);
            }
            else
            {
                run.CompleteWithExceptions(noWorkRemainsInFlightOrClaimable: true, hasExceptions: true, now);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }

        await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
        return false;
    }
}
