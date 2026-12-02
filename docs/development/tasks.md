# Implementation Tasks & Sub-tasks

This document expands the [24-Week Roadmap](roadmap.md) into detailed implementation tasks across Phases 0–6. For every task, it specifies:

1. **What will be done** (actionable sub-tasks and behavior).
2. **Planned files & code to create** (target repository paths, C# types, SQL migrations, infrastructure manifests, and test suites).
3. **System impact & effect** (how the change alters runtime behavior, safety guarantees, operations, and [core invariants](../architecture/invariants.md)).

> **Status note:** The files, projects, namespaces, and C# types listed below are **planned implementation targets** aligned with [overview.md](../architecture/overview.md) and [AGENTS.md](../../AGENTS.md), not proof that those files already exist in the repository. Verify NuGet package IDs and APIs (especially AstraFlow per [dependencies.md](dependencies.md)) before writing code against them.

## Conventions & Legend

- **Priority** (aligned with [roadmap.md](roadmap.md)):
  - `[Must]` — MVP and safety-critical baseline.
  - `[Should]` — Important hardening and resilience capabilities.
  - `[Could]` — Stretch capabilities; drop before delaying `[Must]` safety work.
- **Layers** (aligned with [overview.md](../architecture/overview.md)): `Contracts`, `Domain`, `Application`, `Persistence`, `Postgres`, `Api`, `Worker`, `Cli`, `Tests`, `Infra/Docs`.
- **Invariants**: `[I1]`–`[I8]` from [invariants.md](../architecture/invariants.md).
- **Feature Definition of Done**: Every task is complete only when it satisfies [definition-of-done.md](definition-of-done.md).

---

## Phase 0: Walking Skeleton (Weeks 1–2)

Goal: Prove bounded lock-safe tenant execution and history atomicity end-to-end across three schemas before building broad API or UI surfaces.

### 0.1 Repository, Solution & Tooling Baseline `[Must]` `Infra/Docs`

- **What will be done**
  - [ ] Create the `.NET 10` solution and all 9 modular-monolith project skeletons with strict project references enforcing clean dependency direction (`Domain` has zero dependencies on EF Core, Npgsql, or AstraFlow).
  - [ ] Configure Central Package Management (`Directory.Packages.props`), NuGet lock files, `Directory.Build.props`, deterministic builds, warnings-as-errors, code analyzers, and `.editorconfig` formatting.
  - [ ] Standardize `TimeProvider` usage across domain/application abstractions and forbid `DateTime.UtcNow` / `DateTimeOffset.UtcNow` in domain logic.
- **Planned files & code to create**
  - `TenantForge.slnx` (or `TenantForge.sln`) — root solution wiring all 9 projects.
  - `Directory.Build.props` — shared TFM (`net10.0`), nullable reference types, implicit usings policy, Roslyn analyzers.
  - `Directory.Packages.props` — Central Package Management pin file (`ManagePackageVersionsCentrally=true`).
  - `.editorconfig` — formatting, naming, and analyzer severity rules.
  - `src/TenantForge.Contracts/TenantForge.Contracts.csproj`
  - `src/TenantForge.Domain/TenantForge.Domain.csproj`
  - `src/TenantForge.Application/TenantForge.Application.csproj` (references `Domain`, `Contracts`)
  - `src/TenantForge.Persistence/TenantForge.Persistence.csproj` (references `Application`, `Domain`)
  - `src/TenantForge.Postgres/TenantForge.Postgres.csproj` (references `Application`, `Domain`)
  - `src/TenantForge.Api/TenantForge.Api.csproj` (references `Application`, `Persistence`, `Postgres`, `Contracts`)
  - `src/TenantForge.Worker/TenantForge.Worker.csproj` (references `Application`, `Persistence`, `Postgres`)
  - `src/TenantForge.Cli/TenantForge.Cli.csproj` (references `Contracts`)
  - `tests/TenantForge.Tests/TenantForge.Tests.csproj` (references `Domain`, `Application`, `Persistence`, `Postgres`, `Api`, `Worker`, `Cli`)
  - `tests/TenantForge.Tests/Architecture/DependencyBoundaryTests.cs` — NetArchTest / reflection test asserting `Domain` has no forbidden assembly references.
- **System impact & effect**
  - Establishes compile-time architectural isolation so database, HTTP, and third-party framework leaks cannot silently enter pure domain state machines.
  - Enables deterministic unit and state-machine tests via `FakeTimeProvider` from day one.

### 0.2 Dependency Verification `[Must]` `Infra/Docs`

- **What will be done**
  - [ ] Query NuGet metadata/package contents for any candidate AstraFlow packages per [dependencies.md](dependencies.md).
  - [ ] Confirm exact package IDs, latest stable versions, `.NET 10` compatibility, and whether `AstraFlow.Security` / `AstraFlow.Assertions` exist; substitute owned interfaces (`ISecretRedactor`) and standard xUnit/Fluent assertions if absent.
  - [ ] Verify and pin baseline packages (`Microsoft.EntityFrameworkCore`, `Npgsql`, `Npgsql.EntityFrameworkCore.PostgreSQL`, `xunit`, `Testcontainers.PostgreSql`, `ToxiproxyNetCore` or HTTP client, `FsCheck`, `OpenTelemetry`).
  - [ ] Record verification date, NuGet source, and boundary decisions in `ADR-001`.
- **Planned files & code to create**
  - `Directory.Packages.props` (updated with verified `PackageVersion` entries and lock files `packages.lock.json`).
  - `docs/decisions/ADR-001-modular-monolith-and-astraflow.md` — documents verified package findings and why AstraFlow (if adopted) stays strictly at the API boundary.
  - `src/TenantForge.Application/Security/ISecretRedactor.cs` — owned redaction abstraction (if `AstraFlow.Security` does not exist).
- **System impact & effect**
  - Eliminates build/runtime surprises from unverified or fictional packages.
  - Protects the worker hot path from mediator/reflection overhead and keeps external dependencies easily replaceable.

### 0.3 Local Docker Compose Infrastructure `[Must]` `Infra/Docs`

- **What will be done**
  - [ ] Create Docker Compose definitions for control-plane PostgreSQL 16+, two tenant PostgreSQL 16+ hosts (`tenant-host-a`, `tenant-host-b`), Toxiproxy fault-injection proxy, and an OpenTelemetry collector/viewer.
  - [ ] Configure healthchecks, init scripts creating sample tenant schemas, and environment templates without hardcoded production secrets.
  - [ ] Validate cold-boot startup and document exact local commands in `README.md`.
- **Planned files & code to create**
  - `docker-compose.yml` — services: `control-db`, `tenant-host-a`, `tenant-host-b`, `toxiproxy`, `otel-viewer` (e.g., Aspire Dashboard or Jaeger/OTEL).
  - `infra/postgres/init-control-db.sql` and `infra/postgres/init-tenant-hosts.sql` — local dev roles and initial tenant schemas (`tenant_alpha`, `tenant_beta`, `tenant_gamma`).
  - `.env.example` — local non-secret configuration variables.
  - `README.md` (updated Local Development section with verified `docker compose` and `dotnet test` commands).
- **System impact & effect**
  - Gives every developer and CI workflow a reproducible multi-host, fault-injectable environment matching production topology (`SchemaPerTenant` + multiple hosts + network proxy).

### 0.4 Vertical Execution Slice & Lock-Blocker Proof `[Must]` `Postgres` `Worker` `Tests` `[I1][I2][I4]`

- **What will be done**
  - [ ] Implement tenant-side `__tenantforge_history` schema bootstrapper and insert/read queries.
  - [ ] Implement the core transactional execution protocol (`SET LOCAL lock_timeout`, `statement_timeout`, `idle_in_transaction_session_timeout`, `application_name`, identifier-quoted `SET LOCAL search_path`, `pg_try_advisory_xact_lock`, in-tx history re-check, SQL execution, history insert, `COMMIT`).
  - [ ] Execute a vertical-slice migration across 3 tenant schemas against Testcontainers PostgreSQL.
  - [ ] Build the lock-blocker probe test proving `55P03` occurs within `lock_timeout` and concurrent application queries do not stall beyond `lock_timeout` + tolerance.
- **Planned files & code to create**
  - `src/TenantForge.Postgres/Identifiers/PostgresIdentifierQuoter.cs` — strict schema/object validation + `NpgsqlCommandBuilder.QuoteIdentifier` wrapper.
  - `src/TenantForge.Postgres/History/TenantHistoryRepository.cs` — creates `__tenantforge_history` if absent, reads applied sequences, inserts history rows inside active `NpgsqlTransaction`.
  - `src/TenantForge.Postgres/Execution/TenantTransactionalExecutor.cs` (`ITenantExecutor` initial implementation) — executes the 9-step transactional protocol.
  - `src/TenantForge.Postgres/Execution/AdvisoryLockKey.cs` — deterministic 64-bit advisory lock key derivation from `TenantId`.
  - `tests/TenantForge.Tests/Integration/WalkingSkeletonExecutionTests.cs` — 3-schema execution + `current_setting('lock_timeout')` / `current_setting('statement_timeout')` readback tests.
  - `tests/TenantForge.Tests/Integration/LockBlockerProbeTests.cs` — Session A holds `ACCESS SHARE` / `ROW EXCLUSIVE` lock, Session B attempts `ALTER TABLE`, probe Session C measures max application query latency <= `lock_timeout` + tolerance.
- **System impact & effect**
  - Proves the primary safety mechanism of TenantForge before building higher layers: tenant DDL cannot hang production application queries indefinitely behind an `ACCESS EXCLUSIVE` lock queue (`[I4]`), and history commits atomically with DDL (`[I1]`).

---

## Phase 1: Domain & Control-Plane Persistence (Weeks 3–6)

Goal: Model core aggregates, state machines, control-plane schema, immutable checksummed plans, and initial safety linter.

### 1.1 Pure Domain Model & Value Objects `[Must]` `Domain` `[I1][I3][I4][I6][I8]`

- **What will be done**
  - [ ] Implement strongly typed IDs and validated value objects rejecting hostile inputs (e.g., invalid schema identifiers, non-positive timeouts, negative sequence numbers).
  - [ ] Implement domain entities/aggregates modeling hosts, tenants, plans, runs, targets, step progress, drift findings, and audit events.
  - [ ] Implement `MigrationRun` state machine (`Draft` -> `CanaryRunning` -> `RollingOut` / `Paused` / `Aborted` / `Completed` / `CompletedWithExceptions`) with explicit guard methods.
  - [ ] Implement `TenantMigrationTarget` state machine (`Pending` / `BlockedByLock` -> `PreflightChecking` -> `Migrating` -> `Verifying` -> `Succeeded`, plus `BlockedByDrift`, `Failed`, `Quarantined`, `Skipped`, `Cancelled`) enforcing forward-only transitions (`[I8]`).
- **Planned files & code to create**
  - `src/TenantForge.Domain/ValueObjects/` — `HostKey.cs`, `TenantId.cs`, `TenantSlug.cs`, `SchemaName.cs`, `PlanId.cs`, `PlanVersion.cs`, `PlanSequence.cs`, `CanonicalChecksum.cs`, `LeaseEpoch.cs`, `AttemptId.cs`, `TimeoutPolicy.cs`, `RolloutPolicy.cs`, `BreakerPolicy.cs`.
  - `src/TenantForge.Domain/Enums/` — `IsolationMode.cs`, `TenantStatus.cs`, `MigrationPhase.cs`, `MigrationRunStatus.cs`, `TargetStatus.cs`, `ErrorClass.cs`, `DriftLayer.cs`, `DriftSeverity.cs`, `DriftResolutionStatus.cs`, `StepProgressStatus.cs`.
  - `src/TenantForge.Domain/Entities/` — `DbHost.cs`, `Tenant.cs`, `MigrationPlan.cs`, `MigrationRun.cs`, `TenantMigrationTarget.cs`, `TargetStepProgress.cs`, `DriftFinding.cs`, `AuditEvent.cs`.
  - `src/TenantForge.Domain/Exceptions/DomainInvariantException.cs` — explicit invariant violation errors.
- **System impact & effect**
  - Centralizes all transition rules and policy invariants in pure, framework-free C# so illegal state changes (such as promoting a run without canary completion, self-approving a Contract plan, or rolling back an applied target) are structurally impossible.

### 1.2 Domain Unit & Property Tests `[Must]` `Tests` `[I3][I5][I8]`

- **What will be done**
  - [ ] Write unit tests covering value object edge cases (hostile schema names with quotes/semicolons/newlines, zero/negative timeouts) and every valid/invalid state transition guard.
  - [ ] Write FsCheck property-based tests generating arbitrary sequences of target and run commands/events (claim, heartbeat, expire, reconcile, pause, resume, abort, fail, quarantine) and asserting invariants always hold.
- **Planned files & code to create**
  - `tests/TenantForge.Tests/Unit/Domain/ValueObjectValidationTests.cs`
  - `tests/TenantForge.Tests/Unit/Domain/MigrationRunStateMachineTests.cs`
  - `tests/TenantForge.Tests/Unit/Domain/TargetStateMachineTests.cs`
  - `tests/TenantForge.Tests/Property/StateMachinePropertyTests.cs` — FsCheck arbitraries & properties asserting no illegal transitions, monotonic `lease_epoch`, and guaranteed terminal convergence (`Completed` / `CompletedWithExceptions` / `Aborted`).
- **System impact & effect**
  - Catches subtle corner-case interleavings (such as pause + abort + reclaim races) in milliseconds before database or worker code relies on them.

### 1.3 Control-Plane EF Core Persistence & Constraints `[Must]` `Persistence` `Tests` `[I2][I3][I6][I7]`

- **What will be done**
  - [ ] Implement `ControlPlaneDbContext` and EF Core entity type configurations matching all 9 control-plane tables in [data-model.md](../architecture/data-model.md).
  - [ ] Map `MigrationRun.RowVersion` as an optimistic concurrency token (`IsConcurrencyToken()`).
  - [ ] Generate EF Core migrations creating all partial/unique indexes (`tenant_migration_targets` unique `(migration_run_id, tenant_id)`, partial unique in-flight index per `tenant_id`, partial claim index, partial reclaim index, partial pending outbox index, drift lookup index, audit lookup index).
  - [ ] Add migration SQL for `BEFORE UPDATE OR DELETE` immutability triggers and revoked privileges on `migration_plans` and `audit_events`.
  - [ ] Write integration tests verifying constraints, trigger rejections, and `EXPLAIN` query plans on seeded representative data.
- **Planned files & code to create**
  - `src/TenantForge.Persistence/ControlPlaneDbContext.cs`
  - `src/TenantForge.Persistence/Configurations/` — `DbHostConfiguration.cs`, `TenantConfiguration.cs`, `MigrationPlanConfiguration.cs`, `MigrationRunConfiguration.cs`, `TenantMigrationTargetConfiguration.cs`, `TargetStepProgressConfiguration.cs`, `DriftFindingConfiguration.cs`, `AuditEventConfiguration.cs`, `OutboxMessageConfiguration.cs`.
  - `src/TenantForge.Persistence/Migrations/0001_InitialControlPlaneSchema.cs` (and designer/snapshot + trigger SQL).
  - `tests/TenantForge.Tests/Integration/PersistenceSchemaConstraintTests.cs` — proves overlapping in-flight target insert fails, `migration_plans`/`audit_events` update/delete fails at DB level, and claim/reclaim queries use partial indexes.
- **System impact & effect**
  - Turns control-plane guarantees into database-enforced invariants: even a buggy worker or API handler cannot create two concurrent in-flight targets for one tenant (`[I2]`) or tamper with published plans (`[I6]`) or audit logs.

### 1.4 Immutable Plans, Canonical Checksums & Linter `[Must]`/`[Should]` `Application` `Postgres` `Cli` `Tests` `[I6]`

- **What will be done**
  - [ ] Define the typed plan manifest model supporting `AddColumn`, `AddIndexConcurrently`, `AddConstraintNotValid`, `ValidateConstraint`, `SetNotNull`, `Backfill`, `DropColumn`, `DropTable`, and `RawSql` (with mandatory acknowledgement).
  - [ ] Implement deterministic canonical JSON serialization and SHA-256 checksum computation over the full manifest (step types, SQL, timeouts, flags, order).
  - [ ] Implement `IPlanLinter` checking all documented unsafe patterns (non-concurrent `CREATE INDEX`, volatile defaults, table-rewriting `ALTER COLUMN TYPE`, `SET NOT NULL` without validated `CHECK`, constraints without `NOT VALID`, breaking renames, drops outside `Contract`, `LOCK TABLE`/`VACUUM FULL`/`CLUSTER`, non-transactional steps missing idempotency, inconsistent table lock ordering, unknown raw SQL).
  - [ ] Implement `plan lint` in `TenantForge.Cli`, lint endpoint/handler in `Application`/`Api`, and a read-only dry-run estimator (`L0`/`L1` + lock risk heuristics labeled strictly as estimates).
- **Planned files & code to create**
  - `src/TenantForge.Contracts/Plans/PlanManifestDto.cs` & typed step records (`AddColumnStep`, `AddIndexConcurrentlyStep`, `RawSqlStep`, etc.).
  - `src/TenantForge.Application/Plans/CanonicalManifestSerializer.cs` & `PlanChecksumCalculator.cs`.
  - `src/TenantForge.Application/Abstractions/IPlanLinter.cs` & `PlanLintReport.cs`.
  - `src/TenantForge.Postgres/Linting/PostgresPlanLinter.cs` — SQL & typed-step safety rules (using a verified PostgreSQL parser binding if viable, otherwise typed ops + conservative SQL pattern checks).
  - `src/TenantForge.Application/Plans/DryRunService.cs` — runs read-only L0/L1 checks + lock-risk classification and returns clearly labeled estimates.
  - `src/TenantForge.Cli/Commands/PlanLintCommand.cs`
  - `tests/TenantForge.Tests/Unit/Plans/CanonicalChecksumTests.cs` & `PlanLinterRuleTests.cs`.
- **System impact & effect**
  - Prevents dangerous lock-amplifying or table-rewriting DDL from reaching production fleets unreviewed, and ensures any post-publish byte change to a manifest invalidates its SHA-256 checksum (`[I6]`).

---

## Phase 2: Worker Engine, Leases & Fencing (Weeks 7–10)

Goal: Build crash-safe distributed coordination across multiple worker replicas with zero stale-write corruption.

### 2.1 Atomic Target Claiming & Global Concurrency Caps `[Must]` `Persistence` `Worker` `[I2][I3][I6]`

- **What will be done**
  - [ ] Implement atomic claim repository method using raw Npgsql / `FOR UPDATE SKIP LOCKED` filtering by active run status, ring/batch gate, `next_eligible_at <= NOW()`, host not paused, and global kill switch off.
  - [ ] Enforce global `migration_runs.max_parallelism` and `db_hosts.max_concurrent_migrations` across all worker replicas using short run/host advisory or row locks inside the claim transaction (not local `SemaphoreSlim`).
  - [ ] Atomically update `status = 'PreflightChecking'`, `lease_owner`, `lease_expires_at = NOW() + lease_ttl`, `lease_epoch = lease_epoch + 1`, and `current_attempt_id = gen_random_uuid()`.
  - [ ] Recompute `CanonicalManifestSerializer` + SHA-256 checksum at claim time against `migration_plans.checksum`; refuse execution and raise alert on mismatch (`[I6]`).
- **Planned files & code to create**
  - `src/TenantForge.Application/Abstractions/ITargetClaimStore.cs`
  - `src/TenantForge.Persistence/Coordination/PostgresTargetClaimStore.cs` — direct Npgsql claim SQL (`FOR UPDATE SKIP LOCKED` + run/host cap lock + atomic lease assignment).
  - `src/TenantForge.Worker/Loops/TargetClaimWorker.cs` — worker polling/execution coordinator on hot path (no mediator indirection).
  - `tests/TenantForge.Tests/Integration/ClaimConcurrencyTests.cs`
- **System impact & effect**
  - Guarantees multiple worker replicas never double-claim a target or overwhelm a shared PostgreSQL host beyond its configured concurrency cap (`[I2]`), while ensuring tampered plans are caught before touching any tenant (`[I6]`).

### 2.2 Dedicated Heartbeat & Self-Fencing `[Must]` `Persistence` `Worker` `[I3][I4]`

- **What will be done**
  - [ ] Implement a dedicated heartbeat task opening its own control-plane connection (never blocked by tenant query waits) to renew `lease_expires_at` while `(id, lease_owner, lease_epoch)` still matches.
  - [ ] Update all worker persistence writes (status transitions, step progress, completion, failure) to include `WHERE id = @target_id AND lease_owner = @owner AND lease_epoch = @epoch`.
  - [ ] When any heartbeat or fenced write affects `0` rows, cancel the linked `CancellationTokenSource` immediately (self-fencing), abort tenant command execution, discard local results, and increment the fenced-write metric.
- **Planned files & code to create**
  - `src/TenantForge.Persistence/Coordination/FencedTargetRepository.cs` — all fenced mutations returning `bool` (`rowsAffected == 1`).
  - `src/TenantForge.Worker/Leases/TargetLeaseHeartbeat.cs` — background renewal loop + `CancellationTokenSource` linking lease loss and shutdown tokens.
  - `src/TenantForge.Worker/Execution/TargetExecutionRunner.cs` — orchestrates claim -> heartbeat -> execute -> fenced completion.
- **System impact & effect**
  - Eliminates split-brain control-plane updates: a GC-paused or network-partitioned worker cannot overwrite outcomes written after another worker reclaimed the target (`[I3]`), and actively aborts its own tenant work on lease loss (`[I4]`).

### 2.3 Lease Reclaimer, Orphan Termination & History Reconciliation `[Must]` `Worker` `Postgres` `Persistence` `[I1][I2][I3]`

- **What will be done**
  - [ ] Implement periodic reclaimer scanning `tenant_migration_targets` where `status IN ('PreflightChecking', 'Migrating', 'Verifying') AND lease_expires_at < NOW()`.
  - [ ] Implement orphan backend terminator in `TenantForge.Postgres` querying `pg_stat_activity` for `application_name` matching the expired `(run_id, target_id, lease_epoch)` and calling `pg_terminate_backend(pid)` using a separate operations credential.
  - [ ] Query tenant-side `__tenantforge_history` for `(plan_sequence, attempt_id)` **before** requeueing: if history proves commit succeeded, reconcile the target as `Succeeded` (and update cached `tenants.last_applied_sequence`); otherwise reset to `Pending` with backoff and alert if repeated lease losses cross quarantine threshold.
- **Planned files & code to create**
  - `src/TenantForge.Application/Abstractions/IOrphanSessionTerminator.cs`
  - `src/TenantForge.Postgres/Execution/PostgresOrphanSessionTerminator.cs` — `pg_stat_activity` match + `pg_terminate_backend`.
  - `src/TenantForge.Worker/Loops/LeaseReclaimerWorker.cs` — expired lease scan -> terminate orphan -> read tenant history -> reconcile `Succeeded` or requeue.
  - `tests/TenantForge.Tests/Integration/ReclaimAndHistoryReconcileTests.cs`
- **System impact & effect**
  - Prevents crashed workers from leaving stuck targets or lingering tenant locks, and prevents double-execution or false failure alerts when a worker crashes right after `COMMIT` (`[I1]`, `[I2]`, `[I3]`).

### 2.4 SQLSTATE Classification & Retry Backoff `[Must]` `Domain` `Postgres` `Worker` `[I5]`

- **What will be done**
  - [ ] Implement explicit `SqlStateClassifier` mapping PostgreSQL `PostgresException.SqlState` codes into `Transient` (`55P03`, `40P01`, `40001`, `57014`, `08xxx`, `57P01`–`57P03`, `53300`), `Deterministic` (`42xxx`, `23xxx`, `22xxx`), `Config` (`42501`, `28xxx`, `3D000`/`3F000`), and `Resource` (`53100`, `53200`), treating unknown SQLSTATEs explicitly as non-success (`Deterministic` or configured fallback).
  - [ ] Compute `next_eligible_at` via exponential backoff with full jitter for `Transient` and `BlockedByLock` retries without counting transient retries as deterministic failures.
  - [ ] On `Resource` errors (`53100` disk full, `53200` OOM), pause the affected `db_hosts` row and emit an operational alert.
- **Planned files & code to create**
  - `src/TenantForge.Postgres/Errors/PostgresSqlStateClassifier.cs`
  - `src/TenantForge.Domain/Policies/RetryBackoffPolicy.cs` — deterministic/seeded full-jitter backoff calculator using `TimeProvider` / `Random`.
  - `tests/TenantForge.Tests/Unit/Postgres/SqlStateClassifierTests.cs` & `RetryBackoffPolicyTests.cs`.
- **System impact & effect**
  - Stops temporary lock contention (`55P03`) or deadlocks (`40P01`) from falsely tripping circuit breakers or failing healthy migrations (`[I5]`), while automatically isolating out-of-disk/OOM hosts before cascading damage occurs.

### 2.5 Coordination & Fencing Integration/Fault Tests `[Must]` `Tests` `[I1][I2][I3][I5]`

- **What will be done**
  - [ ] Build multi-worker Testcontainers integration tests verifying mutual exclusion, global run/host caps, and overlapping-run rejection.
  - [ ] Build Toxiproxy / paused-worker fault tests simulating zombie workers waking up after lease expiry, worker crashes right after tenant `COMMIT`, crashes mid-transaction, and worker host clock skew.
- **Planned files & code to create**
  - `tests/TenantForge.Tests/Fault/ToxiproxyFixture.cs` — Testcontainers Toxiproxy helper for latency/partition injection.
  - `tests/TenantForge.Tests/Fault/ZombieWorkerFencingTests.cs` — proves stale worker writes 0 rows and tenant advisory lock/backend termination blocks stale DDL.
  - `tests/TenantForge.Tests/Fault/CrashRecoveryTests.cs` — crash post-commit vs mid-tx reconciliation.
  - `tests/TenantForge.Tests/Integration/GlobalCapAndClockSkewTests.cs`
- **System impact & effect**
  - Delivers automated, reproducible proof of Invariants `I1`, `I2`, `I3`, and `I5` under real PostgreSQL + network partition semantics rather than mock assumptions.

---

## Phase 3: Tenant Executor, Non-Transactional Steps & Drift (Weeks 11–14)

Goal: Harden schema and database isolation modes, non-transactional DDL recovery, three-layer drift checks, and resumable backfills.

### 3.1 Connection Factory & Isolation Modes `[Must]`/`[Should]` `Application` `Postgres` `Tests` `[I2][I4][I7]`

- **What will be done**
  - [ ] Implement `ITenantConnectionFactory` sharing one `NpgsqlDataSource` per `(host_key, database, role)` for `SchemaPerTenant` `[Must]` (never one pool per schema).
  - [ ] Enforce strict schema validation and identifier quoting when rendering `{{schema}}` and setting `SET LOCAL search_path = "<schema>", pg_catalog`.
  - [ ] Add pooled-session isolation tests proving `SET LOCAL` timeouts and `search_path` never leak to subsequent checkouts from the shared `NpgsqlDataSource`.
  - [ ] Implement `DatabasePerTenant` `NpgsqlDataSource` cache/eviction respecting `db_hosts.connection_budget` and add smoke integration tests `[Should]`.
- **Planned files & code to create**
  - `src/TenantForge.Application/Abstractions/ITenantConnectionFactory.cs`
  - `src/TenantForge.Postgres/Connections/TenantConnectionFactory.cs` — pooled `SchemaPerTenant`, managed `DatabasePerTenant` data sources, and dedicated non-pooled connection factory.
  - `src/TenantForge.Postgres/Execution/PlanStepSqlRenderer.cs` — safe `{{schema}}` rendering + `rendered_sql_hash` calculation.
  - `tests/TenantForge.Tests/Integration/PooledSessionIsolationTests.cs` & `DatabasePerTenantSmokeTests.cs`.
- **System impact & effect**
  - Keeps connection counts bounded on high-density multi-tenant hosts, prevents cross-tenant `search_path` or timeout leakage across pooled sessions (`[I4]`), and blocks schema-name SQL injection (`[I7]`).

### 3.2 Non-Transactional Execution & Invalid Index Recovery `[Should]` `Postgres` `Persistence` `Worker` `Tests` `[I1][I2][I4]`

- **What will be done**
  - [ ] Implement `TenantNonTransactionalExecutor` opening a dedicated **non-pooled** connection (never returned to a shared pool), applying session-level `lock_timeout`/`statement_timeout` and `pg_try_advisory_lock`, and rejecting PgBouncer transaction-pooling configurations.
  - [ ] Execute one step at a time, persisting `__tenantforge_history` (`(plan_sequence, step_key)`) and `target_step_progress` after each completed step; resume from the first step lacking a completed history row.
  - [ ] Before retrying `AddIndexConcurrently`, inspect `pg_index.indisvalid`: if an `INVALID` index exists from a prior crashed build, run `DROP INDEX CONCURRENTLY IF EXISTS` and rebuild safely.
- **Planned files & code to create**
  - `src/TenantForge.Postgres/Execution/TenantNonTransactionalExecutor.cs`
  - `src/TenantForge.Postgres/Catalog/IndexStateInspector.cs` — checks `pg_class` / `pg_index.indisvalid` for leftover invalid concurrent indexes.
  - `tests/TenantForge.Tests/Integration/NonTransactionalIndexRecoveryTests.cs` — induces failure during `CREATE INDEX CONCURRENTLY`, verifies invalid index detection, concurrent drop, rebuild, and step-resume history.
- **System impact & effect**
  - Enables zero-lock-blocking concurrent index creation (`CREATE INDEX CONCURRENTLY`) safely across fleets without leaving broken `INVALID` indexes or re-running already completed steps (`[I1]`, `[I2]`).

### 3.3 Drift Detection (L0, L1, L2) & Waivers `[Must]`/`[Should]` `Application` `Postgres` `Persistence` `Tests` `[I1]`

- **What will be done**
  - [ ] Implement **L0** drift check (verifying `__tenantforge_history` head, `plan_sequence`, and `plan_checksum`) at preflight and again inside the migration transaction `[Must]`.
  - [ ] Implement **L1** scoped precondition check (querying `pg_catalog` for objects touched/depended on by the plan) inside the migration transaction to catch preflight-to-execution TOCTOU races `[Must]`.
  - [ ] Implement **L2** scheduled/on-demand full `pg_catalog` canonical fingerprint comparator against a reference schema (ignoring unstable OIDs/statistics, comparing columns by name) `[Should]`.
  - [ ] Persist `drift_findings` (`Blocking`/`Warning`/`Info`), block affected targets as `BlockedByDrift`, and implement scoped, reasoned, expiring waiver evaluation requiring independent `Approver` (`waiver_approved_by != waived_by`) for `Blocking` findings.
- **Planned files & code to create**
  - `src/TenantForge.Application/Abstractions/IDriftDetector.cs` & `ILockInspector.cs`.
  - `src/TenantForge.Postgres/Drift/CatalogFingerprintReader.cs` — `pg_catalog` reader (never `information_schema`).
  - `src/TenantForge.Postgres/Drift/PostgresDriftDetector.cs` — L0, L1, and L2 evaluators + `PostgresLockInspector.cs` (advisory lock-blocker check).
  - `src/TenantForge.Application/Drift/DriftWaiverService.cs` — validates waiver reason, expiry, and four-eyes approval.
  - `tests/TenantForge.Tests/Integration/DriftDetectionTests.cs` — missing object isolation, warning-only extra index, in-tx L1 TOCTOU catch, expired waiver re-blocking.
- **System impact & effect**
  - Isolates manually altered or out-of-sync tenants (`BlockedByDrift`) instead of failing blindly mid-DDL or corrupting healthy fleet rollout, while preventing silent permanent waivers.

### 3.4 Resumable Keyset Backfills `[Should]` `Postgres` `Persistence` `Worker` `Tests`

- **What will be done**
  - [ ] Implement `BackfillStepExecutor` executing indexed keyset-paginated batches, each in its own short bounded transaction, using idempotent update predicates.
  - [ ] Persist `cursor_json`, `rows_processed`, and `attempt_id` to `target_step_progress` (fenced by parent lease) after every batch, honoring pause/abort/lease-loss cancellation cleanly between batches.
  - [ ] Run a mandatory final verification sweep proving zero matching unprocessed rows remain (catching rows inserted/modified behind the advancing cursor).
- **Planned files & code to create**
  - `src/TenantForge.Postgres/Execution/BackfillStepExecutor.cs`
  - `src/TenantForge.Persistence/Coordination/StepProgressRepository.cs`
  - `tests/TenantForge.Tests/Integration/ResumableBackfillTests.cs` — pause/resume at batch boundary, crash recovery from `cursor_json`, concurrent inserts caught by final sweep.
- **System impact & effect**
  - Keeps backfill transactions tiny (avoiding table bloat, replication lag spikes, and long lock holds) while guaranteeing resumable, complete data backfills even across worker restarts or run pauses.

---

## Phase 4: Rollout Orchestration, API & CLI (Weeks 15–18)

Goal: Deliver safe fleet rollout controls, circuit breakers, operator recovery APIs, RBAC/four-eyes enforcement, audit trails, and CLI tooling.

### 4.1 Canary, Batch Gates & Run Progression `[Must]` `Domain` `Application` `Worker` `Tests` `[I8]`

- **What will be done**
  - [ ] Implement canary ring (`ring = 0`) gating, soak timer (`canary_soak_until`), and optional manual canary promotion approval before unlocking `ring >= 1`.
  - [ ] Implement strict and rolling batch gates within rings.
  - [ ] Implement run gate evaluator locking the `migration_runs` row after target terminal transitions (promoting `CanaryRunning` -> `RollingOut`, or finalizing `Completed` vs `CompletedWithExceptions`), backed by a periodic idempotent reconciler safety net.
- **Planned files & code to create**
  - `src/TenantForge.Application/Rollouts/RunGateEvaluator.cs` — row-locked run state advancement (`SELECT ... FOR UPDATE` on `migration_runs`).
  - `src/TenantForge.Worker/Loops/RunReconcilerWorker.cs` — periodic idempotent gate/completion safety net.
  - `tests/TenantForge.Tests/Integration/RolloutProgressionTests.cs` — canary soak, manual approval, strict/rolling batches, `CompletedWithExceptions` non-hanging resolution.
- **System impact & effect**
  - Contains blast radius to canary tenants first, prevents premature fleet rollout during soak, and guarantees runs converge cleanly to `Completed` or `CompletedWithExceptions`.

### 4.2 Fleet Lifecycle & Contract Phase Gates `[Must]` `Domain` `Application` `Persistence` `Tests` `[I8]`

- **What will be done**
  - [ ] Implement mid-run fleet rules: `include_new_tenants` late target enrollment vs baseline reference-schema provisioning, `Suspended` skip + reactivation catch-up block, `Decommissioned` safe boundary stop, and `Adopting` baseline drift scan + history seeding without DDL.
  - [ ] Enforce `Contract` phase launch gates: independent approval (`approved_by != published_by`), all `requires_sequence` dependencies satisfied across all in-scope tenants, and explicit assertion/integration confirming no old application version remains active.
- **Planned files & code to create**
  - `src/TenantForge.Application/Tenants/TenantLifecycleService.cs` — onboarding, adoption, suspension, reactivation catch-up check, decommission.
  - `src/TenantForge.Application/Rollouts/RunCreationValidator.cs` — prerequisite & Contract-phase guard checks.
  - `src/TenantForge.Application/Abstractions/IAppVersionAssertion.cs` — configurable check before `Contract` rollout starts.
  - `tests/TenantForge.Tests/Integration/FleetLifecycleAndContractGateTests.cs`
- **System impact & effect**
  - Prevents destructive `Contract` drops (`DropColumn`/`DropTable`) from breaking older application instances or skipping Expand/Backfill prerequisites, and keeps fleet membership changes safe mid-rollout (`[I8]`).

### 4.3 Circuit Breaker & Adaptive Throttling `[Must]`/`[Could]` `Domain` `Application` `Worker` `Tests` `[I5]`

- **What will be done**
  - [ ] Implement sliding-window circuit breaker evaluating completed targets with minimum sample size, separating deterministic/drift failures from transient-exhausted failures, tripping immediately on canary deterministic failure (zero tolerance) or repeated identical `last_error_signature` across distinct tenants `[Must]`.
  - [ ] Exclude `Quarantined` targets from normal breaker and run-completion math until operator action `[Must]`.
  - [ ] Implement AIMD adaptive concurrency throttling adjusting effective parallelism on rising latency/contention `[Could]`.
- **Planned files & code to create**
  - `src/TenantForge.Domain/Policies/CircuitBreakerEvaluator.cs`
  - `src/TenantForge.Domain/Policies/AimdThrottlePolicy.cs` `[Could]`
  - `src/TenantForge.Application/Rollouts/BreakerService.cs` — pauses `MigrationRun` (`pause_reason = BreakerTripped`) + writes `AuditEvent`.
  - `tests/TenantForge.Tests/Unit/Domain/CircuitBreakerTests.cs` — verifies 1/1 minimum-sample guard, canary zero tolerance, repeated-signature trip, and quarantine exclusion.
- **System impact & effect**
  - Automatically halts broken migrations before they damage the entire fleet while preventing transient lock noise from triggering false rollouts stops (`[I5]`).

### 4.4 Operator Recovery Workflows & Global Kill Switch `[Must]` `Application` `Api` `Worker` `Tests` `[I8]`

- **What will be done**
  - [ ] Implement operator workflows: `PauseRun`, `ResumeRun` (re-evaluating canary, soak, approval, host, and dependency gates), `RetryTarget` (checking tenant history first), `QuarantineTarget`, `AbortRun` (forward-only drain, never rolling back applied tenants), and `AcceptRunExceptions`.
  - [ ] Implement global kill switch state halting new claims immediately across all workers and draining/cancelling in-flight targets according to policy.
- **Planned files & code to create**
  - `src/TenantForge.Application/Operations/` — `PauseRunHandler.cs`, `ResumeRunHandler.cs`, `AbortRunHandler.cs`, `RetryTargetHandler.cs`, `QuarantineTargetHandler.cs`, `KillSwitchService.cs`.
  - `src/TenantForge.Persistence/System/SystemControlRepository.cs` — global kill switch persistence checked by claims & heartbeats.
  - `tests/TenantForge.Tests/Integration/OperatorRecoveryAndKillSwitchTests.cs` — verifies abort leaves applied tenants intact (`[I8]`), resume re-checks gates, and kill switch stops claims immediately.
- **System impact & effect**
  - Gives on-call engineers deterministic, forward-only incident recovery levers and an emergency fleet-wide brake (`[I8]`).

### 4.5 Minimal API, Concurrency, RBAC & Audit Logging `[Must]` `Contracts` `Api` `Application` `Persistence` `Tests` `[I6][I7]`

- **What will be done**
  - [ ] Define versioned DTOs, commands, queries, and ProblemDetails responses in `TenantForge.Contracts`.
  - [ ] Implement ASP.NET Core Minimal API endpoints with OpenAPI documentation for hosts, tenants, plans (publish/lint/approve), runs (create/dry-run/canary-approve/pause/resume/abort), targets (retry/quarantine), drift (list/scan/waive), and kill switch.
  - [ ] Configure OIDC/JWT + CI workload identity authN and 5-role RBAC (`Viewer`, `Operator`, `Approver`, `Publisher`, `Admin`) plus four-eyes validation rejecting self-approval on `Contract` plans and `Blocking` drift waivers.
  - [ ] Enforce `ETag` / `If-Match` optimistic concurrency on run/target updates, `Idempotency-Key` deduplication for mutating commands, rate limiting, and manifest payload size limits.
  - [ ] Persist an append-only `audit_events` record in the **same transaction** as every operator or system mutation.
- **Planned files & code to create**
  - `src/TenantForge.Contracts/` — `Hosts/`, `Tenants/`, `Plans/`, `Runs/`, `Targets/`, `Drift/`, `Events/` DTOs.
  - `src/TenantForge.Api/Endpoints/` — `HostEndpoints.cs`, `TenantEndpoints.cs`, `PlanEndpoints.cs`, `RunEndpoints.cs`, `TargetEndpoints.cs`, `DriftEndpoints.cs`, `SystemEndpoints.cs`.
  - `src/TenantForge.Api/Auth/` — `RbacPolicies.cs`, `FourEyesAuthorizationHandler.cs`.
  - `src/TenantForge.Api/Middleware/` — `ETagPreconditionFilter.cs`, `IdempotencyFilter.cs`, `ProblemDetailsExceptionHandler.cs`.
  - `src/TenantForge.Persistence/Audit/AuditEventWriter.cs` + idempotency key store.
  - `tests/TenantForge.Tests/Integration/ApiAuthAndConcurrencyTests.cs`
- **System impact & effect**
  - Exposes a hardened, auditable, concurrency-safe control-plane API where no unauthenticated, unauthorized, or un-audited mutation can occur (`[I6]`, `[I7]`).

### 4.6 `TenantForge.Cli` `[Must]` `Cli` `Tests`

- **What will be done**
  - [ ] Build the operator/CI CLI client invoking `TenantForge.Api` over HTTP using `TenantForge.Contracts` (`plan lint`, `plan publish`, `plan approve`, `run create`, `run dry-run`, `run status`, `run pause`, `run resume`, `run abort`, `target retry`, `target quarantine`, `drift list`, `drift waive`, `host pause`, `kill-switch`).
  - [ ] Support OIDC/token auth, `If-Match` ETag passing, automatic `Idempotency-Key` generation on retries, and structured JSON/table output.
  - [ ] Verify CLI has zero direct database references and never bypasses API RBAC/audit controls.
- **Planned files & code to create**
  - `src/TenantForge.Cli/Program.cs`
  - `src/TenantForge.Cli/Client/TenantForgeApiClient.cs`
  - `src/TenantForge.Cli/Commands/` — `PlanCommands.cs`, `RunCommands.cs`, `TargetCommands.cs`, `DriftCommands.cs`, `HostCommands.cs`, `KillSwitchCommand.cs`.
  - `tests/TenantForge.Tests/Unit/Cli/CliCommandTests.cs`
- **System impact & effect**
  - Gives CI pipelines and on-call operators a scriptable interface while guaranteeing every mutation passes through API authZ, validation, ETag checks, and audit logging.

---

## Phase 5: Observability, Outbox & Security Hardening (Weeks 19–21)

Goal: Instrument production-grade telemetry, durable eventing, secret management, error redaction, and security verification.

### 5.1 OpenTelemetry Metrics, Traces & Alerts `[Must]` `Api` `Worker` `Postgres` `Infra/Docs` `[I7]`

- **What will be done**
  - [ ] Instrument OTEL `ActivitySource` spans across API requests, claim, heartbeat, preflight, tenant execution, verification, and run gate transitions, propagating `correlation_id`.
  - [ ] Instrument OTEL `Meter` metrics (`runs.active`, `targets.by_status`, `claims.total`, `reclaims.total`, `fenced_writes.zero_rows`, `tenant.lock_wait_ms`, `tenant.query_stall_ms`, `errors.by_class`, `breaker.trips`, `host.connections_used`) strictly excluding `tenant_id` / `slug` from metric labels (`[I7]`).
  - [ ] Document alert rules/SLOs (e.g., `fenced_writes.zero_rows > 0`, breaker trip, Resource pause, sustained `55P03`, reclaimer backlog).
- **Planned files & code to create**
  - `src/TenantForge.Application/Telemetry/TenantForgeTelemetry.cs` — centralized `ActivitySource` & `Meter` definitions with label-safety guards.
  - `src/TenantForge.Api/Telemetry/OpenTelemetryRegistration.cs` & `src/TenantForge.Worker/Telemetry/OpenTelemetryRegistration.cs`.
  - `docs/operations/alerts.md` — alert definitions and triage links to [runbook.md](../operations/runbook.md).
  - `tests/TenantForge.Tests/Unit/Telemetry/MetricLabelSafetyTests.cs` — asserts no tenant ID/slug tags appear on metric instruments.
- **System impact & effect**
  - Makes fleet stalls, lock contention, and zombie-worker fencing incidents immediately visible without causing metric cardinality explosions or leaking tenant identifiers (`[I7]`).

### 5.2 Outbox Dispatcher, SSE Progress Stream & Webhooks `[Must]`/`[Should]`/`[Could]` `Persistence` `Api` `Worker` `Tests`

- **What will be done**
  - [ ] Write sanitized `outbox_messages` rows atomically inside control-plane state-transition transactions and implement an at-least-once background dispatcher polling `WHERE dispatched_at IS NULL` `[Should]`.
  - [ ] Implement an API Server-Sent Events (SSE) endpoint streaming live run/target progress updates `[Must]`/`[Should]`.
  - [ ] If webhook delivery is added `[Could]`: enforce HTTPS-only, HMAC-SHA256 + timestamp signature, replay protection, allowlisted destinations, and SSRF IP/DNS-rebinding defenses.
- **Planned files & code to create**
  - `src/TenantForge.Persistence/Outbox/OutboxWriter.cs` & `OutboxRepository.cs`.
  - `src/TenantForge.Worker/Loops/OutboxDispatcherWorker.cs`
  - `src/TenantForge.Api/Endpoints/RunStreamEndpoints.cs` — SSE endpoint (`/runs/{id}/events`).
  - `src/TenantForge.Worker/Webhooks/SafeWebhookSender.cs` `[Could]` — SSRF-hardened HTTP handler + HMAC signer.
  - `tests/TenantForge.Tests/Integration/OutboxAndSseTests.cs` + `WebhookSsrfTests.cs` `[Could]`.
- **System impact & effect**
  - Delivers live operator progress visibility and durable event notifications (`event_id` idempotency) without risking lost events on process crashes or SSRF vulnerabilities.

### 5.3 Secret Provider & Error/Telemetry Sanitization `[Must]` `Application` `Postgres` `Api` `Worker` `Tests` `[I7]`

- **What will be done**
  - [ ] Implement `ISecretProvider` resolving `tenants.connection_ref` to in-memory short-lived/dynamic database credentials at execution time, never caching to disk or logging connection strings.
  - [ ] Implement `ISecretRedactor` and PostgreSQL exception sanitizer extracting only safe `SQLSTATE`, sanitized object names, and normalized error templates/signatures while stripping raw `DETAIL`, row PII (emails, tokens, values), SQL parameters, and credentials across `sanitized_error_message`, ProblemDetails, logs, traces, and outbox payloads.
- **Planned files & code to create**
  - `src/TenantForge.Application/Abstractions/ISecretProvider.cs` & `ISecretRedactor.cs`.
  - `src/TenantForge.Postgres/Secrets/EnvironmentOrVaultSecretProvider.cs`
  - `src/TenantForge.Application/Security/RegexAndFieldSecretRedactor.cs`
  - `src/TenantForge.Postgres/Errors/PostgresErrorSanitizer.cs`
  - `tests/TenantForge.Tests/Unit/Security/PostgresErrorSanitizerTests.cs`
- **System impact & effect**
  - Guarantees tenant data and database credentials cannot leak out of tenant databases through error messages, support payloads, logs, or telemetry (`[I7]`).

### 5.4 Least-Privilege Roles & Security Test Suite `[Must]` `Infra/Docs` `Tests` `[I6][I7]`

- **What will be done**
  - [ ] Author least-privilege PostgreSQL role SQL scripts & docs separating API, worker, publisher, operator, non-superuser tenant DDL role, and dedicated `pg_terminate_backend` ops role, plus network egress allowlist guidance.
  - [ ] Build comprehensive security regression tests: hostile tenant slug/schema SQL injection attempts, PII-bearing `PostgresException` sanitization across DB/API/logs/events, **unique canary-secret scan** across all output surfaces, post-publish manifest tampering rejected at claim, RBAC + four-eyes self-approval rejection, and private/link-local IP webhook rejection (if webhooks exist).
- **Planned files & code to create**
  - `infra/postgres/least-privilege-roles.sql` & `docs/architecture/postgres-privileges.md`.
  - `tests/TenantForge.Tests/Security/HostileIdentifierTests.cs`
  - `tests/TenantForge.Tests/Security/CanarySecretLeakTests.cs` — injects unique canary secret into `ISecretProvider` and PII-laden error triggers, then scans DB tables, API responses, captured logs, OTEL spans, and outbox payloads asserting zero matches.
  - `tests/TenantForge.Tests/Security/RbacAndFourEyesTests.cs`
  - `tests/TenantForge.Tests/Security/ManifestTamperDetectionTests.cs`
- **System impact & effect**
  - Enforces defense in depth at the database privilege boundary and provides automated regression proof that secrets, PII, unauthorized commands, and tampered manifests cannot slip through (`[I6]`, `[I7]`).

---

## Phase 6: Chaos, Performance, ADRs & Release Polish (Weeks 22–24)

Goal: Validate resilience under continuous fault injection, benchmark fleet behavior with measured stall probes, complete ADRs and runbooks, and verify product acceptance.

### 6.1 Nightly Chaos Suite & PostgreSQL Matrix `[Must]` `Tests` `Infra/Docs` `[I1]`–`[I8]`

- **What will be done**
  - [ ] Implement chaos test suite exercising Toxiproxy latency/disconnects, worker `SIGKILL` crashes mid-DDL and post-commit, primary DB restarts/failovers, orphan session accumulation, and connection-pool exhaustion across multiple worker replicas.
  - [ ] Configure CI workflows running unit, property, and integration tests on every change across the PostgreSQL version matrix (PostgreSQL 16 oldest supported + newest stable) and scheduling the full chaos suite nightly and pre-release.
- **Planned files & code to create**
  - `tests/TenantForge.Tests/Chaos/FleetChaosTests.cs` & `WorkerProcessKillTests.cs`.
  - `.github/workflows/ci.yml` — build, analyzers, format check, unit + property + integration matrix (PG 16 & latest stable).
  - `.github/workflows/nightly-chaos.yml` — full Toxiproxy/kill/failover chaos suite.
- **System impact & effect**
  - Continuously exercises rare distributed failure modes so lease fencing, history reconciliation, and pool isolation remain verified across PostgreSQL releases (`[I1]`–`[I8]`).

### 6.2 Performance Benchmarks & Stall Probes `[Must]` `Tests` `Infra/Docs` `[I4]`

- **What will be done**
  - [ ] Build repeatable benchmark harness migrating at least `200` tenant schemas across `4` worker replicas plus a representative `DatabasePerTenant` sample while concurrent application probe queries run continuously.
  - [ ] Measure and export environment specs, dataset shape, concurrency settings, p50/p95 application-query stall, total duration, retry rate, lease reclaim time, throughput, and explicit limits (no unverified zero-downtime claims).
- **Planned files & code to create**
  - `tests/TenantForge.Benchmarks/FleetMigrationBenchmark.cs` (and `ProbeLatencyTracker.cs`).
  - `docs/development/benchmarks.md` — reproducible command instructions and measured baseline template/results.
- **System impact & effect**
  - Quantifies real fleet throughput and application-facing lock stall under load (`[I4]`), replacing guesswork with measured operational bounds.

### 6.3 Architecture Decision Records & Operational Docs `[Must]` `Infra/Docs`

- **What will be done**
  - [ ] Complete `ADR-000` through `ADR-011` following the template in [docs/decisions/README.md](../decisions/README.md), ensuring every `Accepted` ADR matches implemented code and tests.
  - [ ] Update [docs/operations/runbook.md](../operations/runbook.md) with verified `TenantForge.Cli` / API commands for every operational state (`BlockedByLock`, `BlockedByDrift`, `Failed`, `Quarantined`, `Paused`, `CompletedWithExceptions`, zombie reclaim, host resource incident, abort, global kill switch).
  - [ ] Write an end-to-end architecture walkthrough and finalize `README.md` with verified build, test, and local Compose demo instructions.
- **Planned files & code to create**
  - `docs/decisions/ADR-000-positioning.md` through `docs/decisions/ADR-011-isolation-and-connections.md` (12 ADR files).
  - `docs/architecture/walkthrough.md` — step-by-step code & data-flow walkthrough.
  - `docs/operations/runbook.md` (updated with verified commands/endpoints).
  - `README.md` (updated with verified commands and current implementation status).
- **System impact & effect**
  - Ensures future maintainers and on-call operators understand *why* every safety boundary exists and have tested, copy-paste-ready recovery procedures.

### 6.4 Final Product Acceptance Audit `[Must]` `Tests` `Infra/Docs` `[I1]`–`[I8]`

- **What will be done**
  - [ ] Execute full validation (`dotnet format --verify-no-changes`, build with analyzers, unit/property/integration/security/chaos suites) and verify cold Docker Compose boot without manual repair.
  - [ ] Audit traceability of invariants `I1`–`I8` to passing tests, lock-stall probe evidence, zero canary-secret findings, immutable/linted plans, benchmark artifacts, `ADR-000`–`ADR-011`, and runbook completeness against [definition-of-done.md](definition-of-done.md).
- **Planned files & code to create**
  - `docs/development/acceptance-report.md` (or release checklist artifact recording exact command outputs, invariant-to-test matrix, and benchmark summary).
- **System impact & effect**
  - Prevents premature production-readiness claims by requiring reproducible, end-to-end evidence across safety, security, performance, and operations before release sign-off.
