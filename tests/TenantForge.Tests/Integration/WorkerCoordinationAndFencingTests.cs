using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using TenantForge.Application.Execution;
using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;
using TenantForge.Persistence.Coordination;
using TenantForge.Postgres.Execution;
using TenantForge.Postgres.History;
using TenantForge.Postgres.Secrets;
using TenantForge.Worker.Execution;
using TenantForge.Worker.Leases;
using TenantForge.Worker.Loops;
using TenantForge.Worker.Options;
using Testcontainers.PostgreSql;

namespace TenantForge.Tests.Integration;

public sealed class WorkerCoordinationAndFencingTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("tenantforge_worker_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    private IDbContextFactory<ControlPlaneDbContext> _dbFactory = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        _dbFactory = new SimpleDbContextFactory(options);

        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ConcurrentClaimAndStaleEpochFencing_EnforceInvariantsI2AndI3()
    {
        var hostKey = new HostKey("pg-host-1");
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [new RawSqlStep("001", "CREATE TABLE IF NOT EXISTS {{schema}}.items (id int PRIMARY KEY);", Idempotent: true, Acknowledged: true)]);

        var json = CanonicalManifestSerializer.Serialize(manifest);
        var checksum = PlanChecksumCalculator.Compute(manifest);

        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("1.0.0"),
            new PlanSequence(1),
            checksum,
            MigrationPhase.Expand,
            json,
            "{}",
            "{}",
            "ci",
            BaseTime);

        var run = new MigrationRun(
            RunId.New(),
            plan.Id,
            "op",
            maxParallelism: 1,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
        run.StartCanary(true, true, true, false, 1, BaseTime);

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("t-alpha"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "tenant-conn",
            hostKey,
            BaseTime,
            new SchemaName("tenant_alpha"));

        var target = new TenantMigrationTarget(TargetId.New(), run.Id, tenant.Id, hostKey, 0, 0, BaseTime, BaseTime);

        await using (var db = await _dbFactory.CreateDbContextAsync())
        {
            db.DbHosts.Add(new DbHost(hostKey, 4, 20, BaseTime));
            db.MigrationPlans.Add(plan);
            db.MigrationRuns.Add(run);
            db.Tenants.Add(tenant);
            db.TenantMigrationTargets.Add(target);
            await db.SaveChangesAsync();
        }

        var leaseStore = new PostgresTargetLeaseStore(_dbFactory);

        // Two workers race to claim the single available target (Invariant I2).
        var claimTasks = await Task.WhenAll(
            leaseStore.TryClaimNextAsync("worker-a", TimeSpan.FromSeconds(30)),
            leaseStore.TryClaimNextAsync("worker-b", TimeSpan.FromSeconds(30)));

        var claimed = Assert.Single(claimTasks, c => c is not null)!;
        Assert.Equal(1, claimed.LeaseEpoch);

        // Stale epoch / wrong owner fenced write must affect 0 rows (Invariant I3).
        Assert.False(await leaseStore.TryMarkMigratingAsync(claimed.TargetId, "wrong-worker", claimed.LeaseEpoch));
        Assert.False(await leaseStore.TryMarkMigratingAsync(claimed.TargetId, claimed.LeaseOwner, claimed.LeaseEpoch - 1));
        Assert.True(await leaseStore.TryMarkMigratingAsync(claimed.TargetId, claimed.LeaseOwner, claimed.LeaseEpoch));
    }

    [Fact]
    public async Task Reclaimer_ReconcilesCommittedAttemptFromHistory_InvariantI1()
    {
        var connStr = _postgres.GetConnectionString();
        await using (var conn = new NpgsqlConnection(connStr))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("CREATE SCHEMA IF NOT EXISTS tenant_reconcile;", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        var hostKey = new HostKey("pg-host-reclaim");
        var manifest = new PlanManifestDto(
            "1.0.1",
            PlanPhaseDto.Expand,
            null,
            [new RawSqlStep("001", "CREATE TABLE IF NOT EXISTS {{schema}}.reconciled (id int PRIMARY KEY);", Idempotent: true, Acknowledged: true)]);

        var json = CanonicalManifestSerializer.Serialize(manifest);
        var checksum = PlanChecksumCalculator.Compute(manifest);

        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("1.0.1"),
            new PlanSequence(2),
            checksum,
            MigrationPhase.Expand,
            json,
            "{}",
            "{}",
            "ci",
            BaseTime);

        var run = new MigrationRun(
            RunId.New(),
            plan.Id,
            "op",
            maxParallelism: 2,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
        run.StartCanary(true, true, true, false, 1, BaseTime);

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("t-reconcile"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "tenant-reconcile-ref",
            hostKey,
            BaseTime,
            new SchemaName("tenant_reconcile"));

        var target = new TenantMigrationTarget(TargetId.New(), run.Id, tenant.Id, hostKey, 0, 0, BaseTime, BaseTime);
        var attemptId = AttemptId.New();
        target.Claim("crashed-worker", attemptId, BaseTime.AddSeconds(-10), BaseTime.AddSeconds(-40));
        target.BeginMigrating(BaseTime.AddSeconds(-39));

        await using (var db = await _dbFactory.CreateDbContextAsync())
        {
            db.DbHosts.Add(new DbHost(hostKey, 4, 20, BaseTime));
            db.MigrationPlans.Add(plan);
            db.MigrationRuns.Add(run);
            db.Tenants.Add(tenant);
            db.TenantMigrationTargets.Add(target);
            await db.SaveChangesAsync();
        }

        // Simulate worker having committed tenant DDL + history right before crashing.
        var executor = new TenantTransactionalExecutor();
        var execResult = await executor.ExecuteTransactionalAsync(new TenantExecutionRequest(
            tenant.Id.Value,
            "tenant_reconcile",
            connStr,
            run.Id.Value,
            target.Id.Value,
            attemptId.Value,
            target.LeaseEpoch.Value,
            plan.Sequence.Value,
            plan.Version.Value,
            checksum.Value,
            ["CREATE TABLE IF NOT EXISTS \"tenant_reconcile\".reconciled (id int PRIMARY KEY);"],
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(5),
            "0.1.0"));
        Assert.Equal(TenantExecutionOutcome.Succeeded, execResult.Outcome);

        var reclaimer = new LeaseReclaimerWorker(
            new PostgresTargetLeaseStore(_dbFactory),
            new EnvironmentSecretProvider(_ => connStr),
            new PostgresOrphanSessionTerminator(),
            new TenantHistoryRepository(),
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new WorkerOptions()),
            NullLogger<LeaseReclaimerWorker>.Instance);

        var reconciled = await reclaimer.ReclaimOnceAsync(CancellationToken.None);
        Assert.Equal(1, reconciled);

        await using (var verifyDb = await _dbFactory.CreateDbContextAsync())
        {
            var reloaded = await verifyDb.TenantMigrationTargets.SingleAsync(x => x.Id == target.Id);
            Assert.Equal(TargetStatus.Succeeded, reloaded.Status);
        }
    }

    private sealed class SimpleDbContextFactory(DbContextOptions<ControlPlaneDbContext> options)
        : IDbContextFactory<ControlPlaneDbContext>
    {
        public ControlPlaneDbContext CreateDbContext() => new(options);
    }
}
