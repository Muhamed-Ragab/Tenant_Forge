using System.Security.Cryptography;
using System.Text;
using Npgsql;
using TenantForge.Application.Execution;
using TenantForge.Postgres.Execution;
using Testcontainers.PostgreSql;

namespace TenantForge.Tests.Integration;

public sealed class WalkingSkeletonExecutionTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("tenantforge_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var conn = new NpgsqlConnection(_postgres.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            CREATE SCHEMA IF NOT EXISTS tenant_alpha;
            CREATE SCHEMA IF NOT EXISTS tenant_beta;
            CREATE SCHEMA IF NOT EXISTS tenant_gamma;
            CREATE SCHEMA IF NOT EXISTS tenant_rollback;
            """,
            conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task ExecuteTransactional_AppliesAcrossThreeSchemas_ReadsBackTimeouts_AndIsIdempotent()
    {
        var executor = new TenantTransactionalExecutor();
        var schemas = new[] { "tenant_alpha", "tenant_beta", "tenant_gamma" };
        var planChecksum = ComputeHexSha256("v1-orders-table");
        var runId = Guid.NewGuid();

        foreach (var schema in schemas)
        {
            var tenantId = Guid.NewGuid();
            var request = new TenantExecutionRequest(
                TenantId: tenantId,
                SchemaName: schema,
                ConnectionString: _postgres.GetConnectionString(),
                RunId: runId,
                TargetId: Guid.NewGuid(),
                AttemptId: Guid.NewGuid(),
                LeaseEpoch: 1,
                PlanSequence: 1,
                PlanVersion: "1.0.0",
                PlanChecksum: planChecksum,
                Statements:
                [
                    "CREATE TABLE orders (id uuid PRIMARY KEY, total numeric(12,2) NOT NULL);",
                    "CREATE INDEX ix_orders_total ON orders (total);"
                ],
                LockTimeout: TimeSpan.FromMilliseconds(250),
                StatementTimeout: TimeSpan.FromSeconds(5),
                IdleInTransactionTimeout: TimeSpan.FromSeconds(10),
                ToolVersion: "0.1.0-test");

            var result = await executor.ExecuteTransactionalAsync(request);

            // Invariant I1 & I4: succeeded and timeouts read back active inside the transaction
            Assert.Equal(TenantExecutionOutcome.Succeeded, result.Outcome);
            Assert.Equal("250ms", result.ObservedLockTimeout);
            Assert.Equal("5s", result.ObservedStatementTimeout);
            Assert.Equal("10s", result.ObservedIdleTimeout);

            // Verify table and __tenantforge_history exist in the target schema
            await using var conn = new NpgsqlConnection(_postgres.GetConnectionString());
            await conn.OpenAsync();
            await using var verifyCmd = new NpgsqlCommand(
                $"""
                 SELECT count(*) FROM information_schema.tables
                 WHERE table_schema = @schema AND table_name = 'orders';
                 """,
                conn);
            verifyCmd.Parameters.AddWithValue("schema", schema);
            var tableCount = (long)(await verifyCmd.ExecuteScalarAsync())!;
            Assert.Equal(1, tableCount);

            await using var histCmd = new NpgsqlCommand(
                $"""
                 SELECT plan_version, TRIM(plan_checksum), lease_epoch
                 FROM "{schema}".__tenantforge_history
                 WHERE plan_sequence = 1 AND step_key = '*';
                 """,
                conn);
            await using var reader = await histCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("1.0.0", reader.GetString(0));
            Assert.Equal(planChecksum, reader.GetString(1));
            Assert.Equal(1L, reader.GetInt64(2));
        }

        // Re-running same plan on tenant_alpha must return AlreadyApplied (Invariant I1)
        var rerunResult = await executor.ExecuteTransactionalAsync(new TenantExecutionRequest(
            TenantId: Guid.NewGuid(),
            SchemaName: "tenant_alpha",
            ConnectionString: _postgres.GetConnectionString(),
            RunId: Guid.NewGuid(),
            TargetId: Guid.NewGuid(),
            AttemptId: Guid.NewGuid(),
            LeaseEpoch: 2,
            PlanSequence: 1,
            PlanVersion: "1.0.0",
            PlanChecksum: planChecksum,
            Statements: ["CREATE TABLE should_not_run (id int);"],
            LockTimeout: TimeSpan.FromMilliseconds(250),
            StatementTimeout: TimeSpan.FromSeconds(5),
            IdleInTransactionTimeout: TimeSpan.FromSeconds(10),
            ToolVersion: "0.1.0-test"));

        Assert.Equal(TenantExecutionOutcome.AlreadyApplied, rerunResult.Outcome);
    }

    [Fact]
    public async Task ExecuteTransactional_RollsBackDdlAndHistory_WhenStatementFails()
    {
        var executor = new TenantTransactionalExecutor();
        var request = new TenantExecutionRequest(
            TenantId: Guid.NewGuid(),
            SchemaName: "tenant_rollback",
            ConnectionString: _postgres.GetConnectionString(),
            RunId: Guid.NewGuid(),
            TargetId: Guid.NewGuid(),
            AttemptId: Guid.NewGuid(),
            LeaseEpoch: 1,
            PlanSequence: 1,
            PlanVersion: "1.0.0",
            PlanChecksum: ComputeHexSha256("v1-failing"),
            Statements:
            [
                "CREATE TABLE partial_table (id int PRIMARY KEY);",
                "ALTER TABLE missing_table ADD COLUMN x int;"
            ],
            LockTimeout: TimeSpan.FromMilliseconds(250),
            StatementTimeout: TimeSpan.FromSeconds(5),
            IdleInTransactionTimeout: TimeSpan.FromSeconds(10),
            ToolVersion: "0.1.0-test");

        var result = await executor.ExecuteTransactionalAsync(request);

        Assert.Equal(TenantExecutionOutcome.DeterministicFailure, result.Outcome);
        Assert.Equal("42P01", result.SqlState);

        // Invariant I1: neither partial_table nor __tenantforge_history row committed
        await using var conn = new NpgsqlConnection(_postgres.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM information_schema.tables
            WHERE table_schema = 'tenant_rollback'
              AND table_name IN ('partial_table', '__tenantforge_history');
            """,
            conn);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        Assert.Equal(0, count);
    }

    private static string ComputeHexSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(bytes);
    }
}
