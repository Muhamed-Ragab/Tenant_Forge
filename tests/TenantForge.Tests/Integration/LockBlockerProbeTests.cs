using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using TenantForge.Application.Execution;
using TenantForge.Postgres.Execution;
using Testcontainers.PostgreSql;

namespace TenantForge.Tests.Integration;

public sealed class LockBlockerProbeTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("tenantforge_probe")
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
            CREATE SCHEMA IF NOT EXISTS tenant_probe;
            CREATE TABLE tenant_probe.items (id int PRIMARY KEY, label text NOT NULL);
            INSERT INTO tenant_probe.items (id, label) VALUES (1, 'seed');
            """,
            conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task AlterTable_FailsWith55P03WithinLockTimeout_AndProbeQueriesDoNotStall()
    {
        var lockTimeout = TimeSpan.FromMilliseconds(200);
        var maxAllowedProbeLatency = TimeSpan.FromMilliseconds(1500);

        // Session A: hold ACCESS SHARE lock on tenant_probe.items in an open transaction
        await using var blockerConn = new NpgsqlConnection(_postgres.GetConnectionString());
        await blockerConn.OpenAsync();
        await using var blockerTx = await blockerConn.BeginTransactionAsync();
        await using (var lockCmd = new NpgsqlCommand("SELECT id FROM tenant_probe.items WHERE id = 1;", blockerConn, blockerTx))
        {
            await lockCmd.ExecuteScalarAsync();
        }

        // Session C (Probe): continuously run application SELECT queries concurrently with Session B
        using var probeCts = new CancellationTokenSource();
        var maxProbeLatency = TimeSpan.Zero;
        var probeCount = 0;

        var probeTask = Task.Run(async () =>
        {
            await using var probeConn = new NpgsqlConnection(_postgres.GetConnectionString());
            await probeConn.OpenAsync(probeCts.Token);

            while (!probeCts.IsCancellationRequested)
            {
                var sw = Stopwatch.StartNew();
                await using var probeCmd = new NpgsqlCommand("SELECT count(*) FROM tenant_probe.items;", probeConn);
                var count = (long)(await probeCmd.ExecuteScalarAsync(probeCts.Token))!;
                sw.Stop();

                Assert.Equal(1, count);
                if (sw.Elapsed > maxProbeLatency)
                {
                    maxProbeLatency = sw.Elapsed;
                }

                probeCount++;
                await Task.Delay(25, probeCts.Token);
            }
        });

        // Session B: attempt ALTER TABLE (requires ACCESS EXCLUSIVE) with bounded lock_timeout
        var executor = new TenantTransactionalExecutor();
        var checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("alter-items")));

        var result = await executor.ExecuteTransactionalAsync(new TenantExecutionRequest(
            TenantId: Guid.NewGuid(),
            SchemaName: "tenant_probe",
            ConnectionString: _postgres.GetConnectionString(),
            RunId: Guid.NewGuid(),
            TargetId: Guid.NewGuid(),
            AttemptId: Guid.NewGuid(),
            LeaseEpoch: 1,
            PlanSequence: 1,
            PlanVersion: "1.0.0",
            PlanChecksum: checksum,
            Statements: ["ALTER TABLE items ADD COLUMN note text;"],
            LockTimeout: lockTimeout,
            StatementTimeout: TimeSpan.FromSeconds(5),
            IdleInTransactionTimeout: TimeSpan.FromSeconds(10),
            ToolVersion: "0.1.0-test"));

        // Let probe run a few more iterations after Session B aborts to prove queue cleared
        await Task.Delay(150);
        await probeCts.CancelAsync();

        try
        {
            await probeTask;
        }
        catch (OperationCanceledException)
        {
            // Expected on cancellation
        }

        await blockerTx.RollbackAsync();

        // Invariant I4 & I5: 55P03 lock_not_available within bounded duration
        Assert.Equal(TenantExecutionOutcome.LockContention, result.Outcome);
        Assert.Equal("55P03", result.SqlState);
        Assert.True(
            result.Duration < TimeSpan.FromSeconds(3),
            $"Expected lock timeout abort quickly, actual duration: {result.Duration}");

        Assert.True(probeCount >= 3, $"Expected >= 3 probe queries, got {probeCount}");
        Assert.True(
            maxProbeLatency <= maxAllowedProbeLatency,
            $"Application probe query stalled for {maxProbeLatency} (limit {maxAllowedProbeLatency})");
    }
}
