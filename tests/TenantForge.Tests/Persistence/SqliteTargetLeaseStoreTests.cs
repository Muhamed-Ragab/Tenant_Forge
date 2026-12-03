using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;
using TenantForge.Persistence.Coordination;
using TenantForge.Persistence.Entities;

namespace TenantForge.Tests.Persistence;

public sealed class SqliteTargetLeaseStoreTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private SqliteConnection _connection = null!;
    private IDbContextFactory<ControlPlaneDbContext> _dbFactory = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbFactory = new PooledSqliteFactory(options);

        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task ClaimRenewExpireAndRequeue_WorkOnSqlite()
    {
        var timeProvider = new FakeTimeProvider(BaseTime);
        var hostKey = new HostKey("host-sqlite-1");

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
            maxParallelism: 2,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
        run.StartCanary(true, true, true, false, 1, BaseTime);

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("t-sqlite"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "tenant-conn",
            hostKey,
            BaseTime,
            new SchemaName("tenant_sqlite"));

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

        var leaseStore = new PostgresTargetLeaseStore(_dbFactory, timeProvider);

        // Claim
        var claimed = await leaseStore.TryClaimNextAsync("worker-sqlite", TimeSpan.FromSeconds(30));
        Assert.NotNull(claimed);
        Assert.Equal(target.Id.Value, claimed.TargetId);
        Assert.Equal("worker-sqlite", claimed.LeaseOwner);
        Assert.Equal(1, claimed.LeaseEpoch);

        // Second claim returns null while in-flight
        var second = await leaseStore.TryClaimNextAsync("worker-other", TimeSpan.FromSeconds(30));
        Assert.Null(second);

        // Renew
        timeProvider.Advance(TimeSpan.FromSeconds(10));
        var renewed = await leaseStore.RenewLeasesAsync(
            "worker-sqlite",
            [new LeaseRenewalItem(claimed.TargetId, claimed.LeaseEpoch)],
            TimeSpan.FromSeconds(30));
        Assert.Single(renewed);
        Assert.True(renewed[0].Renewed);

        // Advance past lease expiry -> FindExpiredLeasesAsync + TryRequeueExpiredAsync
        timeProvider.Advance(TimeSpan.FromSeconds(45));
        var expired = await leaseStore.FindExpiredLeasesAsync(10);
        Assert.Single(expired);
        Assert.Equal(claimed.TargetId, expired[0].TargetId);

        var requeued = await leaseStore.TryRequeueExpiredAsync(
            claimed.TargetId,
            claimed.LeaseEpoch,
            timeProvider.GetUtcNow(),
            quarantineThreshold: 3);
        Assert.True(requeued);

        // Kill switch blocks claim
        await using (var db = await _dbFactory.CreateDbContextAsync())
        {
            db.SystemControlStates.Add(new SystemControlState
            {
                Key = "global_kill_switch",
                KillSwitchActive = true,
                Reason = "test",
                UpdatedBy = "op",
                UpdatedAt = timeProvider.GetUtcNow()
            });
            await db.SaveChangesAsync();
        }

        var blockedByKillSwitch = await leaseStore.TryClaimNextAsync("worker-sqlite", TimeSpan.FromSeconds(30));
        Assert.Null(blockedByKillSwitch);
    }

    private sealed class PooledSqliteFactory(DbContextOptions<ControlPlaneDbContext> options) : IDbContextFactory<ControlPlaneDbContext>
    {
        public ControlPlaneDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}
