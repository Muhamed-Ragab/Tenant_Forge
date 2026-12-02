# AGENTS.md — TenantForge

## Mission

Build TenantForge as a safe, resumable PostgreSQL migration control plane for fleets of tenant schemas or databases. The product coordinates migrations; it is not an ORM migration generator, schema-diff authoring tool, application deployer, tenant data mover, or distributed transaction coordinator.

The approved product and architecture baseline is `README.md` and the documents under `docs/`. The uploaded implementation plan is the source specification. If implementation reality conflicts with the plan, inspect the code and tests, report the conflict, and do not silently rewrite the design.

## Mandatory working rules

1. **Inspect before changing.** Read the relevant project files, tests, package versions, and nearby patterns before editing. Never assume a project, namespace, package, command, endpoint, or type exists.
2. **Keep the solution buildable.** Make small vertical changes. Run the narrowest relevant tests, then the full required validation when practical. Report commands and outcomes honestly.
3. **Do not invent dependency APIs.** Verify AstraFlow package IDs, versions, target frameworks, and APIs from the actual NuGet metadata/package source before using them. The plan explicitly marks this as an unresolved verification item. Do not assume `AstraFlow.Security` or `AstraFlow.Assertions` exists.
4. **Preserve dependency direction.** `Domain` has no dependency on AstraFlow, EF Core, or Npgsql. `Application` owns use cases and ports. `Persistence` owns control-plane persistence. `Postgres` owns tenant-side PostgreSQL mechanics. API and Worker are composition/hosting boundaries.
5. **Protect invariants.** Every behavior change must preserve the invariants in `docs/architecture/invariants.md`. Add or update tests mapping behavior to invariant IDs and the chaos matrix.
6. **No unsafe DDL shortcuts.** Tenant DDL must use the safe execution protocol. Never execute tenant DDL through EF migrations or an unbounded generic SQL runner.
7. **No automatic down migrations.** Recovery is forward-only: abort rollout, repair or compensate with a new reviewed plan.
8. **No secret or tenant-data leakage.** Never log connection strings, credentials, raw tenant rows, SQL parameter values, unredacted PostgreSQL `DETAIL`, or tenant PII. Persist sanitized errors only.
9. **No hidden architectural changes.** Changes to isolation modes, lease semantics, fencing, source of truth, execution modes, rollout gates, retry classification, or security require an ADR update.
10. **No false completion claims.** Do not claim zero downtime, production readiness, scale, test coverage, or benchmark results unless demonstrated by reproducible evidence.

## Architecture map

- `TenantForge.Contracts`: public DTOs, commands, queries, integration-event contracts.
- `TenantForge.Domain`: aggregates, value objects, state machines, rollout/retry/breaker policies; time via `TimeProvider`.
- `TenantForge.Application`: handlers, validation, mapping, and ports including `ITenantExecutor`, `IDriftDetector`, `ILockInspector`, `ISecretProvider`, `IPlanLinter`.
- `TenantForge.Persistence`: control-plane EF Core context, repositories, claim/lease persistence, audit log.
- `TenantForge.Postgres`: Npgsql tenant connection factory, executor, history, drift, lock inspection, linter.
- `TenantForge.Api`: Minimal APIs, authN/authZ, ProblemDetails, OpenAPI.
- `TenantForge.Worker`: claim/heartbeat/execute/reclaim/reconcile loops.
- `TenantForge.Cli`: API client commands; do not bypass API authorization by writing directly to the database.
- `TenantForge.Tests`: unit, property, integration, and fault/chaos tests.

If the repository layout differs, document the actual layout and propose a deliberate migration rather than forcing this map blindly.

## Critical invariants

- Tenant-side `__tenantforge_history` is authoritative for applied plan/step state.
- At most one executor runs for a tenant, enforced tenant-side with PostgreSQL advisory locks.
- Every worker control-plane mutation is fenced by `(target_id, lease_owner, lease_epoch)`.
- Tenant statements are bounded by `lock_timeout` and `statement_timeout`; transactional mode also bounds idle transactions.
- Transient contention/availability errors are not deterministic migration failures.
- Published plans are immutable, canonical-checksummed, provenance-bearing, and re-verified at claim time.
- Control plane stores secret references, not tenant credentials or tenant data.
- Execution is forward-only; compensating changes are new plans.

## PostgreSQL execution rules

- Transactional mode: begin transaction, apply `SET LOCAL` settings, set `application_name`, set schema-safe `search_path`, acquire `pg_try_advisory_xact_lock`, re-check history and scoped preconditions inside the transaction, execute, write history in the same transaction, commit.
- Non-transactional mode: use a dedicated non-pooled connection, session-level settings and advisory lock, persist each completed step, and require idempotent step behavior. Detect and recover invalid indexes after failed `CREATE INDEX CONCURRENTLY`.
- Quote identifiers with PostgreSQL identifier-quoting APIs. Never interpolate tenant schema names directly into SQL.
- PgBouncer transaction-pooling mode is incompatible with session settings and session advisory locks used by non-transactional execution; reject or document unsupported configurations.
- `lock_timeout` is the tenant stall budget. Lock inspection is advisory only; the timeout is the actual bound.
- Heartbeats use a separate control-plane connection/task. Lease TTL must comfortably exceed heartbeat cadence.
- Use the control-plane database clock for leases. Use `TimeProvider` for domain time and tests.

## Coding and testing conventions

- Prefer explicit, cohesive types and small methods over generic frameworks.
- Organize `TenantForge.Api` using Minimal APIs grouped by feature in `Endpoints/<Feature>Endpoints.cs` via `IEndpointRouteBuilder` extension methods; never define route handlers inline in `Program.cs`. Use `TypedResults` for responses and `ProblemDetails` for errors.
- Keep worker hot paths direct; avoid mediator indirection in claim/heartbeat/execute.
- Use async APIs and propagate `CancellationToken` through I/O and execution.
- Do not use `DateTime.UtcNow` in domain logic; inject/use `TimeProvider`.
- Use parameterized SQL for values and quoted identifiers for identifiers.
- Use deterministic tests with fake time where possible.
- Use Testcontainers PostgreSQL for real PostgreSQL semantics; use Toxiproxy/process termination for network partitions and crash scenarios.
- Property-test state transitions and invariants, not only happy-path examples.
- Add regression tests for every fixed bug.
- Do not weaken/delete a failing test merely to make the suite green. Explain and prove any intentional expectation change.

## Required workflow for each task

1. State the intended behavior and affected invariant(s).
2. Inspect relevant code and existing tests.
3. Implement the smallest coherent change.
4. Add unit/property/integration/fault tests at the appropriate layer.
5. Run formatter/analyzers and relevant tests; run `dotnet test` for cross-cutting changes.
6. Review security, cancellation, retries, transaction boundaries, concurrency, and observability.
7. Update docs/ADR/runbook when behavior or operations change.
8. Summarize changed files, validation commands/results, known gaps, and risks.

## Definition of done

A task is not done until its behavior is tested, errors are sanitized, cancellation and lease loss are handled, the correct audit trail is written for operator actions, docs are current, and validation results are reported. The overall product DoD is in `docs/development/definition-of-done.md`.
