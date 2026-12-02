# Performance Benchmarks & Stall Probes

TenantForge measures fleet migration throughput and application-facing lock stall latency (`[I4]`) using `tests/TenantForge.Benchmarks`.

## Running the Benchmark

1. Start a local PostgreSQL 16+ instance (or `docker compose up -d tenant-host-a`):
   ```pwsh
   dotnet run --project tests/TenantForge.Benchmarks --configuration Release -- "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres"
   ```
2. The harness provisions `200` tenant schemas (`bench_tenant_001`..`bench_tenant_200`), runs `4` concurrent worker loops executing transactional DDL + `__tenantforge_history` writes, and continuously executes application probe queries to report `p50`, `p95`, and `max` stall latency.

> **Note:** No throughput or zero-downtime claims are made without a recorded run against target hardware. Record environment specs, PostgreSQL version, `lock_timeout`, and measured `p50`/`p95`/`max` probe latencies when publishing results.
