using System.Collections.Concurrent;
using System.Diagnostics;
using Npgsql;
using TenantForge.Application.Execution;
using TenantForge.Benchmarks;
using TenantForge.Postgres.Execution;

var connStr = args.Length > 0
    ? args[0]
    : Environment.GetEnvironmentVariable("TENANTFORGE_BENCHMARK_PG");

if (string.IsNullOrWhiteSpace(connStr))
{
    Console.Error.WriteLine("Usage: dotnet run --project tests/TenantForge.Benchmarks -- <postgres-connection-string>");
    Console.Error.WriteLine("Or set TENANTFORGE_BENCHMARK_PG.");
    return 2;
}

const int schemaCount = 200;
const int workerCount = 4;

await using (var setup = new NpgsqlConnection(connStr))
{
    await setup.OpenAsync();
    for (var i = 1; i <= schemaCount; i++)
    {
        var schema = $"bench_tenant_{i:D3}";
        await using var cmd = new NpgsqlCommand($"CREATE SCHEMA IF NOT EXISTS {schema}; CREATE TABLE IF NOT EXISTS {schema}.orders (id int PRIMARY KEY);", setup);
        await cmd.ExecuteNonQueryAsync();
    }
}

var tracker = new ProbeLatencyTracker();
using var probeCts = new CancellationTokenSource();

var probeTask = Task.Run(async () =>
{
    await using var probeConn = new NpgsqlConnection(connStr);
    await probeConn.OpenAsync(probeCts.Token);
    while (!probeCts.IsCancellationRequested)
    {
        var sw = Stopwatch.StartNew();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM bench_tenant_001.orders;", probeConn);
        await cmd.ExecuteScalarAsync(probeCts.Token);
        tracker.RecordMs(sw.Elapsed.TotalMilliseconds);
        await Task.Delay(20, probeCts.Token);
    }
});

var queue = new ConcurrentQueue<int>(Enumerable.Range(1, schemaCount));
var executor = new TenantTransactionalExecutor();
var totalSw = Stopwatch.StartNew();

var workers = Enumerable.Range(0, workerCount).Select(_ => Task.Run(async () =>
{
    while (queue.TryDequeue(out var idx))
    {
        var schema = $"bench_tenant_{idx:D3}";
        await executor.ExecuteTransactionalAsync(new TenantExecutionRequest(
            Guid.NewGuid(),
            schema,
            connStr,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            1,
            "1.0.0",
            new string('a', 64),
            [$"ALTER TABLE \"{schema}\".orders ADD COLUMN IF NOT EXISTS note text;"],
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromSeconds(5),
            "bench-0.1.0"));
    }
}));

await Task.WhenAll(workers);
totalSw.Stop();
await probeCts.CancelAsync();
try { await probeTask; } catch (OperationCanceledException) { }

var (count, p50, p95, max) = tracker.Summarize();
Console.WriteLine($"Migrated {schemaCount} schemas across {workerCount} workers in {totalSw.Elapsed.TotalSeconds:F2}s.");
Console.WriteLine($"Probe samples={count}, p50={p50:F2}ms, p95={p95:F2}ms, max={max:F2}ms");
return 0;
