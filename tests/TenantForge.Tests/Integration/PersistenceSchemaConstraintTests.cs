using Microsoft.EntityFrameworkCore;
using Npgsql;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;
using Testcontainers.PostgreSql;

namespace TenantForge.Tests.Integration;

public sealed class PersistenceSchemaConstraintTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("tenantforge_cp_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }

    private ControlPlaneDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        return new ControlPlaneDbContext(options);
    }

    [Fact]
    public async Task PartialUniqueInFlightIndex_RejectsConcurrentInFlightTargetForSameTenant()
    {
        await using var db = CreateDbContext();

        var hostKey = new HostKey("pg-host-a");
        db.DbHosts.Add(new DbHost(hostKey, 10, 50, BaseTime));

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("acme-alpha"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "secret://pg-host-a/acme",
            hostKey,
            BaseTime,
            new SchemaName("tenant_acme"));
        db.Tenants.Add(tenant);

        var plan1 = CreatePlan(1, "1.0.0");
        var plan2 = CreatePlan(2, "1.0.1");
        db.MigrationPlans.AddRange(plan1, plan2);

        var run1 = CreateRun(plan1.Id);
        var run2 = CreateRun(plan2.Id);
        db.MigrationRuns.AddRange(run1, run2);

        var target1 = new TenantMigrationTarget(TargetId.New(), run1.Id, tenant.Id, hostKey, 0, 0, BaseTime, BaseTime);
        target1.Claim("worker-1", AttemptId.New(), BaseTime.AddSeconds(30), BaseTime);

        var target2 = new TenantMigrationTarget(TargetId.New(), run2.Id, tenant.Id, hostKey, 0, 0, BaseTime, BaseTime);
        target2.Claim("worker-2", AttemptId.New(), BaseTime.AddSeconds(30), BaseTime);

        db.TenantMigrationTargets.AddRange(target1, target2);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal("23505", pgEx.SqlState);
    }

    [Fact]
    public async Task ImmutabilityTriggers_RejectUpdateAndDeleteOnPlansAndAuditEvents()
    {
        await using var db = CreateDbContext();

        var plan = CreatePlan(10, "2.0.0");
        var audit = new AuditEvent(
            AuditEventId.New(),
            BaseTime,
            "ci-bot",
            "Publisher",
            "PlanPublished",
            "MigrationPlan",
            plan.Id.ToString(),
            "corr-1");

        db.MigrationPlans.Add(plan);
        db.AuditEvents.Add(audit);
        await db.SaveChangesAsync();

        var planUpdateEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE migration_plans SET version = 'tampered' WHERE id = {plan.Id.Value}"));
        Assert.Equal("P0001", planUpdateEx.SqlState);

        var planDeleteEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM migration_plans WHERE id = {plan.Id.Value}"));
        Assert.Equal("P0001", planDeleteEx.SqlState);

        var auditUpdateEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE audit_events SET action = 'tampered' WHERE id = {audit.Id.Value}"));
        Assert.Equal("P0001", auditUpdateEx.SqlState);

        var auditDeleteEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM audit_events WHERE id = {audit.Id.Value}"));
        Assert.Equal("P0001", auditDeleteEx.SqlState);

        var approval = PlanApproval.Create(plan, "approver-user", BaseTime.AddMinutes(5));
        db.PlanApprovals.Add(approval);
        await db.SaveChangesAsync();

        var approvalUpdateEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE plan_approvals SET approved_by = 'tampered' WHERE plan_id = {plan.Id.Value}"));
        Assert.Equal("P0001", approvalUpdateEx.SqlState);

        var approvalDeleteEx = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM plan_approvals WHERE plan_id = {plan.Id.Value}"));
        Assert.Equal("P0001", approvalDeleteEx.SqlState);
    }

    [Fact]
    public async Task MigrationRunRowVersion_EnforcesOptimisticConcurrency()
    {
        var plan = CreatePlan(20, "3.0.0");
        var run = CreateRun(plan.Id);

        await using (var setup = CreateDbContext())
        {
            setup.MigrationPlans.Add(plan);
            setup.MigrationRuns.Add(run);
            await setup.SaveChangesAsync();
        }

        await using var ctx1 = CreateDbContext();
        await using var ctx2 = CreateDbContext();

        var loaded1 = await ctx1.MigrationRuns.SingleAsync(x => x.Id == run.Id);
        var loaded2 = await ctx2.MigrationRuns.SingleAsync(x => x.Id == run.Id);

        loaded1.StartCanary(true, true, true, false, 1, BaseTime.AddMinutes(1));
        await ctx1.SaveChangesAsync();

        loaded2.Abort(BaseTime.AddMinutes(2));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());
    }

    [Fact]
    public async Task ClaimAndReclaimQueries_UsePartialIndexes()
    {
        await using var conn = new NpgsqlConnection(_postgres.GetConnectionString());
        await conn.OpenAsync();

        await using var disableSeqScan = new NpgsqlCommand("SET enable_seqscan = off;", conn);
        await disableSeqScan.ExecuteNonQueryAsync();

        var runId = Guid.NewGuid();
        var claimExplain = await ExplainAsync(
            conn,
            $"""
             EXPLAIN SELECT id
             FROM tenant_migration_targets
             WHERE migration_run_id = '{runId}'
               AND status IN ('Pending', 'BlockedByLock')
               AND next_eligible_at <= now()
             ORDER BY ring, batch_number, next_eligible_at
             LIMIT 1
             """);

        Assert.Contains("ix_targets_claimable", claimExplain, StringComparison.OrdinalIgnoreCase);

        var reclaimExplain = await ExplainAsync(
            conn,
            """
            EXPLAIN SELECT id
            FROM tenant_migration_targets
            WHERE status IN ('PreflightChecking', 'Migrating', 'Verifying')
              AND lease_expires_at < now()
            """);

        Assert.Contains("ix_targets_reclaimable", reclaimExplain, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> ExplainAsync(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        var lines = new List<string>();
        while (await reader.ReadAsync())
        {
            lines.Add(reader.GetString(0));
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static MigrationPlan CreatePlan(long sequence, string version) =>
        new(
            PlanId.New(),
            new PlanVersion(version),
            new PlanSequence(sequence),
            new CanonicalChecksum(new string('b', 64)),
            MigrationPhase.Expand,
            "{}",
            "{}",
            "{}",
            "ci-publisher",
            BaseTime);

    private static MigrationRun CreateRun(PlanId planId) =>
        new(
            RunId.New(),
            planId,
            "operator",
            maxParallelism: 5,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
}
