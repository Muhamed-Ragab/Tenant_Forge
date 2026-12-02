using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;
using TenantForge.Persistence.Coordination;
using TenantForge.Postgres.Execution;
using TenantForge.Postgres.History;
using TenantForge.Postgres.Secrets;
using TenantForge.Worker.Leases;
using TenantForge.Worker.Loops;
using TenantForge.Worker.Options;
using Testcontainers.PostgreSql;

namespace TenantForge.Tests.Chaos;

[Trait("Category", "Chaos")]
public sealed class FleetChaosTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly INetwork _network = new NetworkBuilder().Build();
    private PostgreSqlContainer _postgres = null!;
    private IContainer _toxiproxy = null!;
    private IDbContextFactory<ControlPlaneDbContext> _dbFactory = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithNetwork(_network)
            .WithNetworkAliases("pg")
            .WithDatabase("tenantforge_chaos")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        _toxiproxy = new ContainerBuilder("ghcr.io/shopify/toxiproxy:2.9.0")
            .WithNetwork(_network)
            .WithPortBinding(8474, true)
            .Build();

        await _postgres.StartAsync();
        await _toxiproxy.StartAsync();

        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        _dbFactory = new SimpleDbContextFactory(options);
        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _toxiproxy.DisposeAsync();
        await _postgres.DisposeAsync();
        await _network.DisposeAsync();
    }

    [Fact]
    public async Task ZombieWorkerAfterPartition_WritesZeroRowsAndReclaimsSafely_InvariantsI2I3()
    {
        var hostKey = new HostKey("chaos-host");
        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("1.0.0"),
            new PlanSequence(1),
            new CanonicalChecksum(new string('d', 64)),
            MigrationPhase.Expand,
            "{}",
            "{}",
            "{}",
            "chaos",
            BaseTime);
        var run = new MigrationRun(
            RunId.New(),
            plan.Id,
            "chaos-op",
            2,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
        run.StartCanary(true, true, true, false, 1, BaseTime);

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("chaos-t1"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "chaos-ref",
            hostKey,
            BaseTime,
            new SchemaName("tenant_chaos"));

        var target = new TenantMigrationTarget(TargetId.New(), run.Id, tenant.Id, hostKey, 0, 0, BaseTime, BaseTime);
        target.Claim("zombie-worker", AttemptId.New(), BaseTime.AddSeconds(-30), BaseTime.AddSeconds(-60));
        target.BeginMigrating(BaseTime.AddSeconds(-59));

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
        var reclaimer = new LeaseReclaimerWorker(
            leaseStore,
            new EnvironmentSecretProvider(_ => _postgres.GetConnectionString()),
            new PostgresOrphanSessionTerminator(),
            new TenantHistoryRepository(),
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new WorkerOptions { QuarantineLeaseLossThreshold = 5 }),
            NullLogger<LeaseReclaimerWorker>.Instance);

        var reclaimed = await reclaimer.ReclaimOnceAsync(CancellationToken.None);
        Assert.Equal(1, reclaimed);

        // Zombie worker wakes up with stale epoch=1 and tries to mark Succeeded -> must be fenced (0 rows).
        var staleWrite = await leaseStore.TryMarkSucceededAsync(
            target.Id.Value,
            tenant.Id.Value,
            plan.Sequence.Value,
            "zombie-worker",
            target.LeaseEpoch.Value);
        Assert.False(staleWrite);
    }

    private sealed class SimpleDbContextFactory(DbContextOptions<ControlPlaneDbContext> options)
        : IDbContextFactory<ControlPlaneDbContext>
    {
        public ControlPlaneDbContext CreateDbContext() => new(options);
    }
}
