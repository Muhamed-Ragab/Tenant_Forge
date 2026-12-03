# TenantForge

**Zero-downtime-oriented, fleet-wide PostgreSQL schema and migration orchestration for multi-tenant SaaS.**

TenantForge coordinates the safe rollout of pre-authored database migration plans across hundreds or thousands of tenant schemas or databases. It focuses on the operational problems that ordinary per-database migration runners do not solve as a fleet: bounded lock waits, partial rollouts, worker crashes, stale workers, schema drift, rollout gates, and operator recovery.

> TenantForge is a design and implementation project. Do not interpret the intended capabilities below as proof that every feature is already implemented. Check the repository and test status.

## Why it exists

A fleet migration can fail in ways that a single-database migration runner does not address:

- A DDL statement waits for a strong table lock, causing later tenant queries to queue behind it.
- A rollout stops partway through, leaving tenants on different schema versions.
- Manual database changes cause schema drift.
- A worker crashes or loses its lease while its database session is still executing.
- Multiple workers or overlapping runs attempt to migrate the same tenant.
- A technically successful migration breaks an older application version.

TenantForge treats migration rollout as a distributed coordination and safety problem.

## Core capabilities

The target design includes:

1. Canary and batched rollout rings with soak time and approval gates.
2. Bounded tenant-side DDL using PostgreSQL `lock_timeout`, `statement_timeout`, and idle-transaction timeout.
3. Resumable target state machines coordinated by PostgreSQL leases and `FOR UPDATE SKIP LOCKED`.
4. Fencing epochs, tenant-side advisory locks, and tenant-side migration history.
5. SQLSTATE-based error classification, exponential backoff with full jitter, and circuit breakers.
6. Drift detection using history checks, scoped preconditions, and scheduled catalog fingerprints.
7. Typed migration steps and a plan linter for lock/rewrite/transaction risks.
8. Forward-only recovery through compensating plans.
9. RBAC, four-eyes approvals, immutable plans, sanitized errors, and append-only audit events.
10. API and CLI operations, OpenTelemetry metrics/traces, and an SSE progress stream.

## Scope

### In scope

- PostgreSQL 16+ (version matrix should test the oldest supported and newest stable release).
- `SchemaPerTenant` as the first implementation target.
- `DatabasePerTenant` behind the same connection-factory abstraction, with hardening staged after the schema-per-tenant MVP.
- Control-plane orchestration, tenant-side execution, drift, rollout coordination, and operator recovery.

### Not goals

- Generating migrations from an ORM model or performing general-purpose schema diff authoring.
- Deploying application code.
- Cross-tenant distributed transactions.
- Multi-region active-active control plane in the initial version.
- Tenant data movement or resharding.
- Automatic down migrations.

## Architecture

The intended architecture is a modular monolith:

| Project | Responsibility |
|---|---|
| `TenantForge.Contracts` | DTOs, commands, queries, event contracts |
| `TenantForge.Domain` | Pure domain model, state machines, policies |
| `TenantForge.Application` | Use cases, ports, validation |
| `TenantForge.Persistence` | Control-plane EF Core persistence |
| `TenantForge.Postgres` | Tenant PostgreSQL executor, drift, lock inspection, linter |
| `TenantForge.Api` | ASP.NET Core Minimal API, auth, OpenAPI |
| `TenantForge.Worker` | Claim, heartbeat, execution, reclaim, reconcile |
| `TenantForge.Cli` | Operator/CI client for the API |
| `TenantForge.Tests` | Unit, property, integration, and chaos tests |

`Domain` must not reference AstraFlow, EF Core, or Npgsql. AstraFlow is intended only at the API/application boundary where its value is verified. The worker hot path remains direct to reduce indirection in lease-sensitive code.

See [Architecture](docs/architecture/overview.md) and [ADR index](docs/decisions/README.md).

## Safety model in one page

- **Source of truth:** `__tenantforge_history` inside each tenant database/schema. The control plane is coordination state and can be reconciled from tenant history.
- **Mutual exclusion:** tenant-side PostgreSQL advisory lock, not merely a control-plane lease.
- **Fencing:** each claim increments `lease_epoch`; every worker write includes owner and epoch. A stale worker must self-fence.
- **Bounded locks:** every tenant-side statement is bounded. Pre-flight lock inspection is a hint, not a correctness guarantee.
- **Atomicity:** transactional DDL and its history row commit together. Non-transactional steps are individually idempotent and recorded per step.
- **Recovery:** no automatic rollback. Stop rollout and publish a compensating plan.
- **Security:** the control plane stores secret references only; errors and telemetry are sanitized.

Full invariants: [docs/architecture/invariants.md](docs/architecture/invariants.md).

## Technology baseline

- .NET 10 / C#
- ASP.NET Core Minimal APIs and Worker Service
- Multi-provider control-plane persistence: **PostgreSQL** (`Production`), **SQLite** (`Development` and `Testing`), and **SQL Server** (configurable)
- Raw Npgsql for tenant DDL, catalog inspection, advisory locks, and claim operations
- xUnit, Testcontainers, Toxiproxy, and FsCheck
- OpenTelemetry
- Docker Compose

### Environment & Provider Configuration

Control-plane persistence and stage behavior are driven by configuration files per environment:

| Stage | Default Provider | Configuration File |
|---|---|---|
| `Development` | `SQLite` | `appsettings.Development.json` |
| `Testing` | `SQLite` | `appsettings.Testing.json` |
| `Production` | `PostgreSQL` | `appsettings.Production.json` |

Supported providers (`PostgreSQL`, `SqlServer`, `Sqlite`) can be switched declaratively via `Persistence:Provider` and `ConnectionStrings:ControlPlane` in the corresponding stage config file.

**Dependency verification is a prerequisite.** Verify actual AstraFlow package IDs, versions, target frameworks, and APIs before pinning. The plan specifically flags uncertainty around package versions and the existence of `AstraFlow.Security` / `AstraFlow.Assertions`. See [dependency policy](docs/development/dependencies.md).

## Development status

The implementation plan is a 24-week phased roadmap. The risk-first sequence is deliberate: prove lock-safe execution in a small vertical slice before building broad API/dashboard features.

See [roadmap](docs/development/roadmap.md) and [definition of done](docs/development/definition-of-done.md).

## Local development

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/) and Docker (for Compose and Testcontainers integration tests).

1. **Copy local environment defaults (optional):**
   ```bash
   cp .env.example .env
   ```
2. **Start local infrastructure** (`control-db`, `tenant-host-a`, `tenant-host-b`, `toxiproxy`, and `otel-viewer`):
   ```bash
   docker compose up -d
   docker compose ps
   ```
   - `control-db`: `localhost:5432`
   - `tenant-host-a`: `localhost:5433` (pre-seeded schemas: `tenant_alpha`, `tenant_beta`, `tenant_gamma`)
   - `tenant-host-b`: `localhost:5434` (pre-seeded schemas: `tenant_alpha`, `tenant_beta`, `tenant_gamma`)
   - `toxiproxy` API: `http://localhost:8474`
   - `otel-viewer` (Aspire Dashboard): `http://localhost:18888` (OTLP gRPC `4317`, HTTP `4318`)
3. **Restore, build, and run tests:**
   ```bash
   dotnet restore --use-lock-file
   dotnet build --no-restore
   dotnet test --no-build
   ```
4. **Tear down local infrastructure:**
   ```bash
   docker compose down -v
   ```

## Running the App & Dashboard

In `Development`, `TenantForge.Api` uses SQLite and automatically seeds sample hosts, tenants, migration plans, drift findings, and a baseline run on first startup.

1. **Install dashboard dependencies (first time only):**
   ```bash
   pnpm --dir src/TenantForge.Dashboard install
   ```
2. **Start the API, Worker, and Dashboard:**
   ```bash
   # Option A: Start all three concurrently via Make
   make dev

   # Option B: Run in separate terminals
   dotnet run --project src/TenantForge.Api
   dotnet run --project src/TenantForge.Worker
   pnpm --dir src/TenantForge.Dashboard dev
   ```
3. **Open the Dashboard:**
   - Dashboard UI: `http://localhost:5173/`
   - API / OpenAPI: `http://localhost:5270/`

## Operator Workflow (Step-by-Step)

Follow this order when operating or testing TenantForge from the Dashboard:

1. **Overview (`/`)**
   - Verify `API Status: ok` in the sidebar and `Fleet Execution Armed` in the top banner (confirming the global kill switch is not active).
   - Select the appropriate actor `Role:` in the top bar (`Admin` or `Operator` to execute, `Approver` to approve plans, `Viewer` for read-only).
2. **DB Hosts (`/hosts`)**
   - Review registered PostgreSQL hosts, concurrency caps, and connection budgets.
   - Use **Register Host** to add a new host, or **Pause** / **Resume** to halt or restore worker claims on a host.
3. **Tenants (`/tenants`)**
   - Review tenant schemas/databases, isolation modes (`SchemaPerTenant` / `DatabasePerTenant`), and last applied plan sequence.
   - Use **Register Tenant** to onboard a tenant using a secret reference (for example, `kv://tenantforge/pg-us-east-1/acme`).
4. **Schema Drift (`/drift`)**
   - Check for open drift findings before starting a rollout. Any `Blocking` drift prevents migration on that tenant until resolved or **Waive**d with a reason and expiration.
5. **Migration Plans & Linter (`/plans`)**
   - Click **+ Lint & Publish Plan** to validate a JSON manifest with **Run Linter** (checking lock/rewrite/transaction risks) and **Publish Plan**.
   - Click **Inspect** on any published plan to review its canonical SHA-256 checksum and generated SQL steps.
   - If a plan requires approval, an **Approver** different from the publisher must click **Approve** (four-eyes separation of duties).
6. **Migration Runs (`/runs`)**
   - Click **+ Start Migration Run** and select a published plan.
   - Review the **Plan SQL Steps Preview** and the **Fleet Impact Diff** table (showing which tenants will migrate, which are already up-to-date, and which are blocked by drift or a paused host), set `Max Parallelism`, and click **Start Run**.
   - Open the run details (`/runs/{id}`) to monitor canary rings, approve canary promotion (**Approve Canary**), or intervene (**Pause** / **Resume** / **Abort**).
7. **Audit Trail (`/audit`)**
   - Review the append-only audit log of all operator actions, approvals, and kill-switch events.

## Documentation map

- [Architecture overview](docs/architecture/overview.md)
- [Core invariants](docs/architecture/invariants.md)
- [Data model](docs/architecture/data-model.md)
- [Execution protocol](docs/architecture/execution.md)
- [Rollout and state machines](docs/architecture/rollout.md)
- [Security model](docs/architecture/security.md)
- [Plan manifest and linter](docs/architecture/plan-manifest.md)
- [Testing and chaos matrix](docs/development/testing.md)
- [Dependency verification](docs/development/dependencies.md)
- [Six-month roadmap](docs/development/roadmap.md)
- [Implementation tasks](docs/development/tasks.md)
- [Definition of done](docs/development/definition-of-done.md)
- [Operator runbook](docs/operations/runbook.md)
- [ADR index](docs/decisions/README.md)

## Project status disclaimer

The architecture and capabilities described here are the intended design baseline. A capability is implemented only when the code exists, relevant tests pass, and operational behavior is demonstrated. Benchmarks must report measured throughput, retry/reclaim behavior, and probe-measured application-query stall; do not publish unsupported scale or zero-downtime claims.
