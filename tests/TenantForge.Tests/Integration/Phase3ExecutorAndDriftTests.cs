using Microsoft.EntityFrameworkCore;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Execution;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;
using TenantForge.Persistence.Coordination;
using TenantForge.Postgres.Connections;
using TenantForge.Postgres.Drift;
using TenantForge.Postgres.Execution;
using Testcontainers.PostgreSql;

namespace TenantForge.Tests.Integration;

public sealed class Phase3ExecutorAndDriftTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("tenantforge_p3_test")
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
    public async Task PooledSchemaConnections_DoNotLeakLocalSearchPathOrTimeouts()
    {
        var connStr = _postgres.GetConnectionString();
        await using var factory = new TenantConnectionFactory();

        await using (var conn1 = (NpgsqlConnection)await factory.OpenPooledSchemaConnectionAsync("host-a", connStr))
        {
            await using var cmdSetup = new NpgsqlCommand("CREATE SCHEMA IF NOT EXISTS tenant_pool_a;", conn1);
            await cmdSetup.ExecuteNonQueryAsync();

            await using var tx = await conn1.BeginTransactionAsync();
            await using var localCmd = new NpgsqlCommand("SET LOCAL lock_timeout = '123ms'; SET LOCAL search_path TO tenant_pool_a, pg_catalog;", conn1, tx);
            await localCmd.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }

        await using (var conn2 = (NpgsqlConnection)await factory.OpenPooledSchemaConnectionAsync("host-a", connStr))
        {
            await using var checkCmd = new NpgsqlCommand("SELECT current_setting('lock_timeout'), current_setting('search_path');", conn2);
            await using var reader = await checkCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.NotEqual("123ms", reader.GetString(0));
            Assert.DoesNotContain("tenant_pool_a", reader.GetString(1), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task NonTransactionalExecutor_RecoversInvalidIndexAndRebuildsConcurrently()
    {
        var connStr = _postgres.GetConnectionString();
        await using (var setup = new NpgsqlConnection(connStr))
        {
            await setup.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                CREATE SCHEMA IF NOT EXISTS tenant_nontx;
                CREATE TABLE IF NOT EXISTS tenant_nontx.orders (id int PRIMARY KEY, status text);
                INSERT INTO tenant_nontx.orders (id, status) VALUES (1, 'a'), (2, 'b') ON CONFLICT DO NOTHING;
                CREATE INDEX IF NOT EXISTS ix_orders_status ON tenant_nontx.orders (status);
                UPDATE pg_index SET indisvalid = false
                WHERE indexrelid = 'tenant_nontx.ix_orders_status'::regclass;
                """, setup);
            await cmd.ExecuteNonQueryAsync();
        }

        await using var factory = new TenantConnectionFactory();
        var executor = new TenantNonTransactionalExecutor(factory);

        var result = await executor.ExecuteAsync(new NonTransactionalExecutionRequest(
            Guid.NewGuid(),
            "tenant_nontx",
            connStr,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            1,
            "1.0.0",
            new string('a', 64),
            [
                new AddIndexConcurrentlyStep(
                    "001-idx",
                    "{{schema}}.orders",
                    "ix_orders_status",
                    "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_orders_status ON {{schema}}.orders (status);")
            ],
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(10),
            "0.1.0"));

        Assert.Equal(TenantExecutionOutcome.Succeeded, result.Outcome);

        await using (var verify = new NpgsqlConnection(connStr))
        {
            await verify.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                SELECT i.indisvalid
                FROM pg_index i
                WHERE i.indexrelid = 'tenant_nontx.ix_orders_status'::regclass;
                """, verify);
            Assert.True(await cmd.ExecuteScalarAsync() is true);
        }
    }

    [Fact]
    public async Task BackfillStepExecutor_ResumesFromFencedCheckpointAndPassesVerificationSweep()
    {
        var connStr = _postgres.GetConnectionString();
        await using (var setup = new NpgsqlConnection(connStr))
        {
            await setup.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                CREATE SCHEMA IF NOT EXISTS tenant_bf;
                CREATE TABLE IF NOT EXISTS tenant_bf.items (id int PRIMARY KEY, v2 int);
                INSERT INTO tenant_bf.items (id, v2)
                SELECT g, NULL FROM generate_series(1, 5) AS g
                ON CONFLICT DO NOTHING;
                """, setup);
            await cmd.ExecuteNonQueryAsync();
        }

        var hostKey = new HostKey("pg-bf");
        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("1.0.0"),
            new PlanSequence(1),
            new CanonicalChecksum(new string('c', 64)),
            MigrationPhase.Backfill,
            "{}",
            "{}",
            "{}",
            "ci",
            BaseTime);
        var run = new MigrationRun(
            RunId.New(),
            plan.Id,
            "op",
            1,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("t-bf"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "bf-ref",
            hostKey,
            BaseTime,
            new SchemaName("tenant_bf"));
        var target = new TenantMigrationTarget(TargetId.New(), run.Id, tenant.Id, hostKey, 0, 0, BaseTime, BaseTime);
        var attemptId = AttemptId.New();
        target.Claim("w1", attemptId, BaseTime.AddMinutes(5), BaseTime);
        target.BeginMigrating(BaseTime);

        await using (var db = await _dbFactory.CreateDbContextAsync())
        {
            db.DbHosts.Add(new DbHost(hostKey, 4, 10, BaseTime));
            db.MigrationPlans.Add(plan);
            db.MigrationRuns.Add(run);
            db.Tenants.Add(tenant);
            db.TenantMigrationTargets.Add(target);
            await db.SaveChangesAsync();
        }

        await using var factory = new TenantConnectionFactory();
        var progressRepo = new StepProgressRepository(_dbFactory);
        var executor = new BackfillStepExecutor(factory, progressRepo);

        const string batchSql = """
            WITH batch AS (
                SELECT id
                FROM {{schema}}.items
                WHERE v2 IS NULL
                  AND (@cursor IS NULL OR id > (@cursor)::int)
                ORDER BY id
                LIMIT @batch_size
            ),
            upd AS (
                UPDATE {{schema}}.items i
                SET v2 = i.id * 10
                FROM batch b
                WHERE i.id = b.id
                RETURNING i.id
            )
            SELECT COUNT(*)::bigint, MAX(id)::text FROM upd;
            """;

        const string verifySql = "SELECT COUNT(*)::bigint FROM {{schema}}.items WHERE v2 IS NULL;";

        var result = await executor.ExecuteAsync(new BackfillExecutionRequest(
            tenant.Id.Value,
            "tenant_bf",
            connStr,
            "pg-bf",
            run.Id.Value,
            target.Id.Value,
            "w1",
            target.LeaseEpoch.Value,
            attemptId.Value,
            "001-bf",
            batchSql,
            verifySql,
            BatchSize: 2,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(10)));

        Assert.Equal(TenantExecutionOutcome.Succeeded, result.Outcome);

        var progress = await progressRepo.GetAsync(target.Id.Value, "001-bf");
        Assert.NotNull(progress);
        Assert.Equal(StepProgressStatus.Completed, progress!.Status);
        Assert.Equal(5, progress.RowsProcessed);
    }

    private sealed class SimpleDbContextFactory(DbContextOptions<ControlPlaneDbContext> options)
        : IDbContextFactory<ControlPlaneDbContext>
    {
        public ControlPlaneDbContext CreateDbContext() => new(options);
    }
}
