using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Operations;

/// <summary>
/// EF Core operator workflow service enforcing ETag optimistic concurrency (<c>RowVersion</c>),
/// four-eyes plan approvals via <see cref="PlanApproval"/>, forward-only abort (<c>I8</c>),
/// and transactional <see cref="AuditEvent"/> persistence.
/// </summary>
public sealed class EfCoreOperationsService(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    TimeProvider? timeProvider = null) : IOperationsService
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<OperationResult> ApprovePlanAsync(
        Guid planId,
        string approver,
        string actorRole,
        string correlationId,
        CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var id = new PlanId(planId);
        var plan = await db.MigrationPlans.SingleOrDefaultAsync(p => p.Id == id, ct).ConfigureAwait(false);
        if (plan is null)
        {
            return new OperationResult(false, 404, "Plan not found.");
        }

        if (await db.PlanApprovals.AnyAsync(a => a.PlanId == id, ct).ConfigureAwait(false))
        {
            return new OperationResult(false, 409, "Plan has already been approved.");
        }

        var now = _timeProvider.GetUtcNow();
        try
        {
            var approval = PlanApproval.Create(plan, approver, now);
            db.PlanApprovals.Add(approval);
            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                now,
                approver,
                actorRole,
                "PlanApproved",
                "MigrationPlan",
                plan.Id.ToString(),
                correlationId));

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return new OperationResult(true, 200);
        }
        catch (DomainInvariantException ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new OperationResult(false, 403, ex.Message);
        }
    }

    public Task<OperationResult> ApproveCanaryAsync(
        Guid runId,
        string approver,
        string actorRole,
        long? expectedRowVersion,
        string correlationId,
        CancellationToken ct = default)
        => ExecuteRunActionAsync(
            runId,
            expectedRowVersion,
            (run, now) => run.ApproveCanary(approver, now),
            approver,
            actorRole,
            "RunCanaryApproved",
            correlationId,
            reason: null,
            ct);

    public Task<OperationResult> PauseRunAsync(
        Guid runId,
        string reason,
        string actor,
        string actorRole,
        long? expectedRowVersion,
        string correlationId,
        CancellationToken ct = default)
        => ExecuteRunActionAsync(
            runId,
            expectedRowVersion,
            (run, now) => run.Pause(reason, now),
            actor,
            actorRole,
            "RunPaused",
            correlationId,
            reason,
            ct);

    public Task<OperationResult> ResumeRunAsync(
        Guid runId,
        string actor,
        string actorRole,
        long? expectedRowVersion,
        string correlationId,
        CancellationToken ct = default)
        => ExecuteRunActionAsync(
            runId,
            expectedRowVersion,
            (run, _) => run.Resume(gatesSatisfied: true),
            actor,
            actorRole,
            "RunResumed",
            correlationId,
            reason: null,
            ct);

    public async Task<OperationResult> AbortRunAsync(
        Guid runId,
        string reason,
        string actor,
        string actorRole,
        long? expectedRowVersion,
        string correlationId,
        CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var id = new RunId(runId);
        var run = await db.MigrationRuns.SingleOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return new OperationResult(false, 404, "Run not found.");
        }

        if (expectedRowVersion.HasValue && run.RowVersion != expectedRowVersion.Value)
        {
            return new OperationResult(false, 412, "ETag precondition failed (RowVersion mismatch).");
        }

        var now = _timeProvider.GetUtcNow();
        try
        {
            run.Abort(now);

            // Forward-only abort (Invariant I8): cancel only Pending/BlockedByLock targets; Succeeded remain intact.
            await db.TenantMigrationTargets
                .Where(t => t.MigrationRunId == id && (t.Status == TargetStatus.Pending || t.Status == TargetStatus.BlockedByLock))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.Status, TargetStatus.Cancelled)
                    .SetProperty(t => t.UpdatedAt, now),
                    ct)
                .ConfigureAwait(false);

            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                now,
                actor,
                actorRole,
                "RunAborted",
                "MigrationRun",
                run.Id.ToString(),
                correlationId,
                reason));

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return new OperationResult(true, 200, NewRowVersion: run.RowVersion);
        }
        catch (DomainInvariantException ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new OperationResult(false, 409, ex.Message);
        }
    }

    public Task<OperationResult> AcceptRunExceptionsAsync(
        Guid runId,
        string reason,
        string actor,
        string actorRole,
        long? expectedRowVersion,
        string correlationId,
        CancellationToken ct = default)
        => ExecuteRunActionAsync(
            runId,
            expectedRowVersion,
            (run, now) => run.CompleteWithExceptions(noWorkRemainsInFlightOrClaimable: true, hasExceptions: true, now),
            actor,
            actorRole,
            "RunExceptionsAccepted",
            correlationId,
            reason,
            ct);

    public async Task<OperationResult> RetryTargetAsync(
        Guid targetId,
        string actor,
        string actorRole,
        string correlationId,
        CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var id = new TargetId(targetId);
        var target = await db.TenantMigrationTargets.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (target is null)
        {
            return new OperationResult(false, 404, "Target not found.");
        }

        var now = _timeProvider.GetUtcNow();
        try
        {
            target.RequeueByOperator(now, now);
            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                now,
                actor,
                actorRole,
                "TargetRetried",
                "TenantMigrationTarget",
                target.Id.ToString(),
                correlationId));

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return new OperationResult(true, 200);
        }
        catch (DomainInvariantException ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new OperationResult(false, 409, ex.Message);
        }
    }

    public async Task<OperationResult> QuarantineTargetAsync(
        Guid targetId,
        string reason,
        string actor,
        string actorRole,
        string correlationId,
        CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var id = new TargetId(targetId);
        var target = await db.TenantMigrationTargets.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (target is null)
        {
            return new OperationResult(false, 404, "Target not found.");
        }

        var now = _timeProvider.GetUtcNow();
        try
        {
            target.Quarantine(now);
            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                now,
                actor,
                actorRole,
                "TargetQuarantined",
                "TenantMigrationTarget",
                target.Id.ToString(),
                correlationId,
                reason));

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return new OperationResult(true, 200);
        }
        catch (DomainInvariantException ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new OperationResult(false, 409, ex.Message);
        }
    }

    private async Task<OperationResult> ExecuteRunActionAsync(
        Guid runId,
        long? expectedRowVersion,
        Action<MigrationRun, DateTimeOffset> action,
        string actor,
        string actorRole,
        string auditAction,
        string correlationId,
        string? reason,
        CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var id = new RunId(runId);
        var run = await db.MigrationRuns.SingleOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return new OperationResult(false, 404, "Run not found.");
        }

        if (expectedRowVersion.HasValue && run.RowVersion != expectedRowVersion.Value)
        {
            return new OperationResult(false, 412, "ETag precondition failed (RowVersion mismatch).");
        }

        var now = _timeProvider.GetUtcNow();
        try
        {
            action(run, now);
            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                now,
                actor,
                actorRole,
                auditAction,
                "MigrationRun",
                run.Id.ToString(),
                correlationId,
                reason));

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return new OperationResult(true, 200, NewRowVersion: run.RowVersion);
        }
        catch (DomainInvariantException ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new OperationResult(false, 409, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return new OperationResult(false, 412, "Concurrent modification detected.");
        }
    }
}
