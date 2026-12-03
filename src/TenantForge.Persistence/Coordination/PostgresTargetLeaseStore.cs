using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Coordination;

/// <summary>
/// EF Core implementation of <see cref="ITargetLeaseStore"/> using <see cref="IDbContextFactory{ControlPlaneDbContext}"/>,
/// <c>ExecuteUpdateAsync</c> for epoch-fenced mutations, and <c>FOR UPDATE SKIP LOCKED</c> with canonical
/// lock ordering (<c>migration_runs</c> -> <c>db_hosts</c>) for atomic claims (Invariants I2, I3).
/// </summary>
public sealed class PostgresTargetLeaseStore(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    TimeProvider? timeProvider = null) : ITargetLeaseStore
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    private static readonly TargetStatus[] InFlightStatuses =
    [
        TargetStatus.PreflightChecking,
        TargetStatus.Migrating,
        TargetStatus.Verifying
    ];

    public async Task<ClaimedTargetWork?> TryClaimNextAsync(
        string workerId,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var now = await GetDatabaseNowAsync(db, cancellationToken).ConfigureAwait(false);

        var candidate = db.Database.IsNpgsql()
            ? await TryClaimNextPostgresAsync(db, cancellationToken).ConfigureAwait(false)
            : await TryClaimNextPortableAsync(db, now, cancellationToken).ConfigureAwait(false);

        if (candidate is null)
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var targetId = new TargetId(candidate.TargetId);
        var expectedEpoch = new LeaseEpoch(candidate.LeaseEpoch);
        var attemptId = AttemptId.New();
        var leaseExpiresAt = now + leaseTtl;

        var nextEpoch = new LeaseEpoch(candidate.LeaseEpoch + 1);

        var updated = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == targetId &&
                t.LeaseEpoch == expectedEpoch &&
                (t.Status == TargetStatus.Pending || t.Status == TargetStatus.BlockedByLock))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.PreflightChecking)
                .SetProperty(t => t.LeaseOwner, workerId)
                .SetProperty(t => t.LeaseExpiresAt, leaseExpiresAt)
                .SetProperty(t => t.LeaseEpoch, nextEpoch)
                .SetProperty(t => t.CurrentAttemptId, attemptId)
                .SetProperty(t => t.AttemptCount, t => t.AttemptCount + 1)
                .SetProperty(t => t.StartedAt, t => t.StartedAt ?? now)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        if (updated != 1)
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var row = await (
            from t in db.TenantMigrationTargets.AsNoTracking()
            join r in db.MigrationRuns.AsNoTracking() on t.MigrationRunId equals r.Id
            join p in db.MigrationPlans.AsNoTracking() on r.MigrationPlanId equals p.Id
            join tn in db.Tenants.AsNoTracking() on t.TenantId equals tn.Id
            where t.Id == targetId
            select new
            {
                TargetId = t.Id.Value,
                RunId = t.MigrationRunId.Value,
                TenantId = t.TenantId.Value,
                HostKey = t.HostKey.Value,
                LeaseOwner = t.LeaseOwner!,
                LeaseEpoch = t.LeaseEpoch.Value,
                AttemptId = t.CurrentAttemptId!.Value.Value,
                LeaseExpiresAt = t.LeaseExpiresAt!.Value,
                t.AttemptCount,
                tn.ConnectionRef,
                SchemaName = tn.SchemaName != null ? tn.SchemaName.Value : null,
                tn.IsolationMode,
                PlanId = p.Id.Value,
                PlanVersion = p.Version.Value,
                PlanSequence = p.Sequence.Value,
                PlanChecksum = p.Checksum.Value,
                p.ManifestJson,
                r.TimeoutPolicy
            })
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        return new ClaimedTargetWork(
            row.TargetId,
            row.RunId,
            row.TenantId,
            row.HostKey,
            row.LeaseOwner,
            row.LeaseEpoch,
            row.AttemptId,
            row.LeaseExpiresAt,
            row.AttemptCount,
            row.ConnectionRef,
            row.SchemaName,
            row.IsolationMode,
            row.PlanId,
            row.PlanVersion,
            row.PlanSequence,
            row.PlanChecksum,
            row.ManifestJson,
            (int)row.TimeoutPolicy.LockTimeout.TotalMilliseconds,
            (int)row.TimeoutPolicy.StatementTimeout.TotalMilliseconds,
            (int)row.TimeoutPolicy.IdleInTransactionTimeout.TotalMilliseconds);
    }

    public async Task<IReadOnlyList<LeaseRenewalResult>> RenewLeasesAsync(
        string workerId,
        IReadOnlyList<LeaseRenewalItem> leases,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default)
    {
        if (leases.Count == 0)
        {
            return [];
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = await GetDatabaseNowAsync(db, cancellationToken).ConfigureAwait(false);
        var newExpiry = now + leaseTtl;

        var results = new List<LeaseRenewalResult>(leases.Count);
        foreach (var lease in leases)
        {
            var id = new TargetId(lease.TargetId);
            var epoch = new LeaseEpoch(lease.LeaseEpoch);

            var rows = await db.TenantMigrationTargets
                .Where(t =>
                    t.Id == id &&
                    t.LeaseOwner == workerId &&
                    t.LeaseEpoch == epoch &&
                    InFlightStatuses.Contains(t.Status))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.LeaseExpiresAt, newExpiry)
                    .SetProperty(t => t.UpdatedAt, now),
                    cancellationToken)
                .ConfigureAwait(false);

            results.Add(rows == 1
                ? new LeaseRenewalResult(lease.TargetId, true, newExpiry)
                : new LeaseRenewalResult(lease.TargetId, false, null));
        }

        return results;
    }

    public async Task<bool> TryMarkMigratingAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseOwner == leaseOwner &&
                t.LeaseEpoch == epoch &&
                t.Status == TargetStatus.PreflightChecking)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.Migrating)
                .SetProperty(t => t.UpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);

        return rows == 1;
    }

    public async Task<bool> TryMarkVerifyingAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseOwner == leaseOwner &&
                t.LeaseEpoch == epoch &&
                t.Status == TargetStatus.Migrating)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.Verifying)
                .SetProperty(t => t.UpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);

        return rows == 1;
    }

    public async Task<bool> TryMarkSucceededAsync(
        Guid targetId,
        Guid tenantId,
        long planSequence,
        string leaseOwner,
        long leaseEpoch,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);
        var now = DateTimeOffset.UtcNow;

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseOwner == leaseOwner &&
                t.LeaseEpoch == epoch &&
                InFlightStatuses.Contains(t.Status))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.Succeeded)
                .SetProperty(t => t.LeaseOwner, (string?)null)
                .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(t => t.CompletedAt, now)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        if (rows != 1)
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        await AdvanceTenantSequenceAsync(db, new TenantId(tenantId), new PlanSequence(planSequence), now, cancellationToken)
            .ConfigureAwait(false);

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> TryScheduleRetryAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        DateTimeOffset nextEligibleAt,
        ErrorClass errorClass,
        string? sqlState,
        string? errorSignature,
        string sanitizedError,
        bool isLockContention,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);
        var nextStatus = isLockContention ? TargetStatus.BlockedByLock : TargetStatus.Pending;

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseOwner == leaseOwner &&
                t.LeaseEpoch == epoch &&
                InFlightStatuses.Contains(t.Status))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, nextStatus)
                .SetProperty(t => t.NextEligibleAt, nextEligibleAt)
                .SetProperty(t => t.LastErrorClass, errorClass)
                .SetProperty(t => t.LastSqlState, sqlState)
                .SetProperty(t => t.LastErrorSignature, errorSignature)
                .SetProperty(t => t.SanitizedErrorMessage, sanitizedError)
                .SetProperty(t => t.LeaseOwner, (string?)null)
                .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(t => t.UpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);

        return rows == 1;
    }

    public async Task<bool> TryMarkBlockedByDriftAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        string sanitizedError,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseOwner == leaseOwner &&
                t.LeaseEpoch == epoch &&
                (t.Status == TargetStatus.PreflightChecking || t.Status == TargetStatus.Migrating))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.BlockedByDrift)
                .SetProperty(t => t.SanitizedErrorMessage, sanitizedError)
                .SetProperty(t => t.LeaseOwner, (string?)null)
                .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(t => t.UpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);

        return rows == 1;
    }

    public async Task<bool> TryMarkFailedAsync(
        Guid targetId,
        string leaseOwner,
        long leaseEpoch,
        ErrorClass errorClass,
        string? sqlState,
        string? errorSignature,
        string sanitizedError,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(leaseEpoch);
        var now = DateTimeOffset.UtcNow;

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseOwner == leaseOwner &&
                t.LeaseEpoch == epoch &&
                InFlightStatuses.Contains(t.Status))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.Failed)
                .SetProperty(t => t.LastErrorClass, errorClass)
                .SetProperty(t => t.LastSqlState, sqlState)
                .SetProperty(t => t.LastErrorSignature, errorSignature)
                .SetProperty(t => t.SanitizedErrorMessage, sanitizedError)
                .SetProperty(t => t.LeaseOwner, (string?)null)
                .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(t => t.CompletedAt, now)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        return rows == 1;
    }

    public async Task PauseHostForResourceErrorAsync(
        string hostKey,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var key = new HostKey(hostKey);

        await db.DbHosts
            .Where(h => h.HostKey == key)
            .ExecuteUpdateAsync(s => s
                .SetProperty(h => h.Paused, true)
                .SetProperty(h => h.PauseReason, reason)
                .SetProperty(h => h.UpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ExpiredLeaseWork>> FindExpiredLeasesAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var now = await GetDatabaseNowAsync(db, cancellationToken).ConfigureAwait(false);

        if (db.Database.IsNpgsql())
        {
            return await (
                from t in db.TenantMigrationTargets.AsNoTracking()
                join r in db.MigrationRuns.AsNoTracking() on t.MigrationRunId equals r.Id
                join p in db.MigrationPlans.AsNoTracking() on r.MigrationPlanId equals p.Id
                join tn in db.Tenants.AsNoTracking() on t.TenantId equals tn.Id
                where InFlightStatuses.Contains(t.Status)
                      && t.LeaseExpiresAt != null
                      && t.LeaseExpiresAt < now
                      && t.CurrentAttemptId != null
                orderby t.LeaseExpiresAt
                select new ExpiredLeaseWork(
                    t.Id.Value,
                    t.MigrationRunId.Value,
                    t.TenantId.Value,
                    t.HostKey.Value,
                    t.LeaseOwner,
                    t.LeaseEpoch.Value,
                    t.CurrentAttemptId!.Value.Value,
                    t.AttemptCount,
                    tn.ConnectionRef,
                    tn.SchemaName != null ? tn.SchemaName.Value : null,
                    p.Sequence.Value))
                .Take(batchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        var inFlight = await (
            from t in db.TenantMigrationTargets.AsNoTracking()
            join r in db.MigrationRuns.AsNoTracking() on t.MigrationRunId equals r.Id
            join p in db.MigrationPlans.AsNoTracking() on r.MigrationPlanId equals p.Id
            join tn in db.Tenants.AsNoTracking() on t.TenantId equals tn.Id
            where (t.Status == TargetStatus.PreflightChecking
                   || t.Status == TargetStatus.Migrating
                   || t.Status == TargetStatus.Verifying)
                  && t.LeaseExpiresAt != null
                  && t.CurrentAttemptId != null
            select new
            {
                t.LeaseExpiresAt,
                Work = new ExpiredLeaseWork(
                    t.Id.Value,
                    t.MigrationRunId.Value,
                    t.TenantId.Value,
                    t.HostKey.Value,
                    t.LeaseOwner,
                    t.LeaseEpoch.Value,
                    t.CurrentAttemptId!.Value.Value,
                    t.AttemptCount,
                    tn.ConnectionRef,
                    tn.SchemaName != null ? tn.SchemaName.Value : null,
                    p.Sequence.Value)
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return inFlight
            .Where(x => x.LeaseExpiresAt < now)
            .OrderBy(x => x.LeaseExpiresAt)
            .Take(batchSize)
            .Select(x => x.Work)
            .ToList();
    }

    public async Task<bool> TryReconcileSucceededAsync(
        Guid targetId,
        Guid tenantId,
        long planSequence,
        long expectedLeaseEpoch,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(expectedLeaseEpoch);
        var now = DateTimeOffset.UtcNow;

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseEpoch == epoch &&
                InFlightStatuses.Contains(t.Status))
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TargetStatus.Succeeded)
                .SetProperty(t => t.LeaseOwner, (string?)null)
                .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(t => t.CompletedAt, now)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        if (rows != 1)
        {
            await tx.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        await AdvanceTenantSequenceAsync(db, new TenantId(tenantId), new PlanSequence(planSequence), now, cancellationToken)
            .ConfigureAwait(false);

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> TryRequeueExpiredAsync(
        Guid targetId,
        long expectedLeaseEpoch,
        DateTimeOffset nextEligibleAt,
        int quarantineThreshold,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var id = new TargetId(targetId);
        var epoch = new LeaseEpoch(expectedLeaseEpoch);
        var now = await GetDatabaseNowAsync(db, cancellationToken).ConfigureAwait(false);

        if (!db.Database.IsNpgsql())
        {
            var leaseExpiresAt = await db.TenantMigrationTargets
                .AsNoTracking()
                .Where(t =>
                    t.Id == id &&
                    t.LeaseEpoch == epoch &&
                    InFlightStatuses.Contains(t.Status))
                .Select(t => t.LeaseExpiresAt)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (leaseExpiresAt is null || leaseExpiresAt >= now)
            {
                return false;
            }

            var portableRows = await db.TenantMigrationTargets
                .Where(t =>
                    t.Id == id &&
                    t.LeaseEpoch == epoch &&
                    InFlightStatuses.Contains(t.Status))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(
                        t => t.Status,
                        t => t.AttemptCount >= quarantineThreshold ? TargetStatus.Quarantined : TargetStatus.Pending)
                    .SetProperty(t => t.NextEligibleAt, nextEligibleAt)
                    .SetProperty(
                        t => t.SanitizedErrorMessage,
                        t => t.AttemptCount >= quarantineThreshold
                            ? "Quarantined after repeated lease expirations."
                            : "Requeued after worker lease expiration.")
                    .SetProperty(t => t.LeaseOwner, (string?)null)
                    .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(t => t.UpdatedAt, now),
                    cancellationToken)
                .ConfigureAwait(false);

            return portableRows == 1;
        }

        var rows = await db.TenantMigrationTargets
            .Where(t =>
                t.Id == id &&
                t.LeaseEpoch == epoch &&
                InFlightStatuses.Contains(t.Status) &&
                t.LeaseExpiresAt != null &&
                t.LeaseExpiresAt < now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(
                    t => t.Status,
                    t => t.AttemptCount >= quarantineThreshold ? TargetStatus.Quarantined : TargetStatus.Pending)
                .SetProperty(t => t.NextEligibleAt, nextEligibleAt)
                .SetProperty(
                    t => t.SanitizedErrorMessage,
                    t => t.AttemptCount >= quarantineThreshold
                        ? "Quarantined after repeated lease expirations."
                        : "Requeued after worker lease expiration.")
                .SetProperty(t => t.LeaseOwner, (string?)null)
                .SetProperty(t => t.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        return rows == 1;
    }

    private static async Task AdvanceTenantSequenceAsync(
        ControlPlaneDbContext db,
        TenantId tenantId,
        PlanSequence planSequence,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tenant = await db.Tenants
            .SingleOrDefaultAsync(tn => tn.Id == tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (tenant is not null && (tenant.LastAppliedSequence is null || tenant.LastAppliedSequence.Value.Value < planSequence.Value))
        {
            tenant.UpdateLastAppliedSequence(planSequence, now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<DateTimeOffset> GetDatabaseNowAsync(
        ControlPlaneDbContext db,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
        {
            return await db.Database.SqlQuery<DateTimeOffset>($"SELECT NOW() AS \"Value\"")
                .SingleAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        return _timeProvider.GetUtcNow();
    }

    private static async Task<ClaimCandidate?> TryClaimNextPostgresAsync(
        ControlPlaneDbContext db,
        CancellationToken cancellationToken)
    {
        // PostgreSQL FOR UPDATE SKIP LOCKED has no LINQ equivalent; select candidate IDs first.
        var candidate = await db.Database.SqlQueryRaw<ClaimCandidate>("""
            SELECT
                t.id AS "TargetId",
                t.migration_run_id AS "RunId",
                t.tenant_id AS "TenantId",
                t.host_key AS "HostKey",
                t.lease_epoch AS "LeaseEpoch"
            FROM tenant_migration_targets t
            INNER JOIN migration_runs r ON r.id = t.migration_run_id
            INNER JOIN db_hosts h ON h.host_key = t.host_key
            INNER JOIN tenants tn ON tn.id = t.tenant_id
            WHERE t.status IN ('Pending', 'BlockedByLock')
              AND t.next_eligible_at <= NOW()
              AND r.status IN ('CanaryRunning', 'RollingOut')
              AND ((r.status = 'CanaryRunning' AND t.ring = 0) OR r.status = 'RollingOut')
              AND h.paused = FALSE
              AND tn.status IN ('Active', 'Adopting')
              AND NOT EXISTS (
                  SELECT 1
                  FROM system_control sc
                  WHERE sc.key = 'global_kill_switch'
                    AND sc.kill_switch_active = TRUE
              )
              AND NOT EXISTS (
                  SELECT 1
                  FROM tenant_migration_targets inflight
                  WHERE inflight.tenant_id = t.tenant_id
                    AND inflight.status IN ('PreflightChecking', 'Migrating', 'Verifying')
              )
              AND (
                  SELECT COUNT(*)
                  FROM tenant_migration_targets ri
                  WHERE ri.migration_run_id = r.id
                    AND ri.status IN ('PreflightChecking', 'Migrating', 'Verifying')
              ) < r.max_parallelism
              AND (
                  SELECT COUNT(*)
                  FROM tenant_migration_targets hi
                  WHERE hi.host_key = h.host_key
                    AND hi.status IN ('PreflightChecking', 'Migrating', 'Verifying')
              ) < h.max_concurrent_migrations
            ORDER BY t.ring ASC, t.batch_number ASC, t.next_eligible_at ASC, t.id ASC
            FOR UPDATE OF t SKIP LOCKED
            LIMIT 1
            """)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (candidate is null)
        {
            return null;
        }

        // Canonical lock order: migration_runs -> db_hosts to prevent 40P01 deadlocks and enforce global caps.
        var capOk = await db.Database.SqlQuery<bool>($"""
            WITH locked_run AS (
                SELECT id, max_parallelism
                FROM migration_runs
                WHERE id = {candidate.RunId}
                  AND status IN ('CanaryRunning', 'RollingOut')
                FOR UPDATE
            ),
            locked_host AS (
                SELECT host_key, max_concurrent_migrations
                FROM db_hosts
                WHERE host_key = {candidate.HostKey}
                  AND paused = FALSE
                FOR UPDATE
            )
            SELECT
                (SELECT COUNT(*) FROM tenant_migration_targets WHERE migration_run_id = {candidate.RunId} AND status IN ('PreflightChecking', 'Migrating', 'Verifying')) < lr.max_parallelism
                AND
                (SELECT COUNT(*) FROM tenant_migration_targets WHERE host_key = {candidate.HostKey} AND status IN ('PreflightChecking', 'Migrating', 'Verifying')) < lh.max_concurrent_migrations
                AS "Value"
            FROM locked_run lr
            CROSS JOIN locked_host lh
            """)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return capOk ? candidate : null;
    }

    private static async Task<ClaimCandidate?> TryClaimNextPortableAsync(
        ControlPlaneDbContext db,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var killSwitchActive = await db.SystemControlStates
            .AsNoTracking()
            .AnyAsync(sc => sc.Key == "global_kill_switch" && sc.KillSwitchActive, cancellationToken)
            .ConfigureAwait(false);

        if (killSwitchActive)
        {
            return null;
        }

        var candidates = await (
            from t in db.TenantMigrationTargets.AsNoTracking()
            join r in db.MigrationRuns.AsNoTracking() on t.MigrationRunId equals r.Id
            join h in db.DbHosts.AsNoTracking() on t.HostKey equals h.HostKey
            join tn in db.Tenants.AsNoTracking() on t.TenantId equals tn.Id
            where (t.Status == TargetStatus.Pending || t.Status == TargetStatus.BlockedByLock)
                  && (r.Status == MigrationRunStatus.CanaryRunning || r.Status == MigrationRunStatus.RollingOut)
                  && ((r.Status == MigrationRunStatus.CanaryRunning && t.Ring == 0) || r.Status == MigrationRunStatus.RollingOut)
                  && !h.Paused
                  && (tn.Status == TenantStatus.Active || tn.Status == TenantStatus.Adopting)
                  && !db.TenantMigrationTargets.Any(inflight =>
                      inflight.TenantId == t.TenantId &&
                      (inflight.Status == TargetStatus.PreflightChecking ||
                       inflight.Status == TargetStatus.Migrating ||
                       inflight.Status == TargetStatus.Verifying))
                  && db.TenantMigrationTargets.Count(ri =>
                      ri.MigrationRunId == r.Id &&
                      (ri.Status == TargetStatus.PreflightChecking ||
                       ri.Status == TargetStatus.Migrating ||
                       ri.Status == TargetStatus.Verifying)) < r.MaxParallelism
                  && db.TenantMigrationTargets.Count(hi =>
                      hi.HostKey == h.HostKey &&
                      (hi.Status == TargetStatus.PreflightChecking ||
                       hi.Status == TargetStatus.Migrating ||
                       hi.Status == TargetStatus.Verifying)) < h.MaxConcurrentMigrations
            select new
            {
                t.Id,
                t.MigrationRunId,
                t.TenantId,
                t.HostKey,
                t.LeaseEpoch,
                t.Ring,
                t.BatchNumber,
                t.NextEligibleAt
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Where(c => c.NextEligibleAt <= now)
            .OrderBy(c => c.Ring)
            .ThenBy(c => c.BatchNumber)
            .ThenBy(c => c.NextEligibleAt)
            .ThenBy(c => c.Id.Value)
            .Select(c => new ClaimCandidate(
                c.Id.Value,
                c.MigrationRunId.Value,
                c.TenantId.Value,
                c.HostKey.Value,
                c.LeaseEpoch.Value))
            .FirstOrDefault();
    }

    private sealed record ClaimCandidate(Guid TargetId, Guid RunId, Guid TenantId, string HostKey, long LeaseEpoch);
}
