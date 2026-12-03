# Performance Benchmarks & Stall Probes

TenantForge measures fleet migration throughput and application-facing lock stall latency (`[I4]`) using `tests/TenantForge.Benchmarks`.

## Running the Benchmark

1. Start a local PostgreSQL 16+ instance (or `docker compose up -d tenant-host-a`):
   ```pwsh
   dotnet run --project tests/TenantForge.Benchmarks --configuration Release -- "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres"
   ```
2. The harness provisions `200` tenant schemas (`bench_tenant_001`..`bench_tenant_200`), runs `4` concurrent worker loops executing transactional DDL + `__tenantforge_history` writes, and continuously executes application probe queries to report `p50`, `p95`, and `max` stall latency.

> **Note:** No throughput or zero-downtime claims are made without a recorded run against target hardware. Record environment specs, PostgreSQL version, `lock_timeout`, and measured `p50`/`p95`/`max` probe latencies when publishing results.

## Recorded Run (2026-12-02)

- **Target**: `postgres:16-alpine` (`PostgreSQL 16.16 on x86_64-pc-linux-musl`) via Docker (Kiri 0.3.0 / Docker Engine 27.5.1, 8 vCPU, ~8 GiB VM)
- **Configuration**: `200` schemas (`bench_tenant_001`..`bench_tenant_200`), `4` concurrent workers, `lock_timeout = 2s`, `statement_timeout = 10s`, `idle_in_transaction_session_timeout = 5s`
- **Command**: `dotnet run --project tests/TenantForge.Benchmarks --configuration Release -- "<connstr>"`
- **Results**:
  - Total wall time: `3.29s` (`200` schemas across `4` workers)
  - Application probe latency (`120` samples): `p50 = 0.83ms`, `p95 = 1.99ms`, `max = 56.08ms`
