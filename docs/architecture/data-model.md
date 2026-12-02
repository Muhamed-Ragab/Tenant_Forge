# Data Model

This document describes the intended control-plane and tenant-side model. Exact table names, column names, SQL types, and EF Core migrations must be verified against the implementation.

## Control-plane entities

### `db_hosts`

Represents physical PostgreSQL hosts or clusters and owns host-level concurrency and connection budgets.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `host_key` | `text` (PK) | Stable logical identifier for a physical PostgreSQL host or cluster. | Decouples logical routing and concurrency accounting from mutable hostnames or secret references, and acts as the lock/filter key during worker claims. |
| `max_concurrent_migrations` | `int` (`> 0`) | Maximum number of simultaneous in-flight tenant migrations allowed on this host across all runs and worker replicas. | Protects physical database I/O, CPU, and catalog lock throughput from fleet-wide storms when many tenants share one host. |
| `connection_budget` | `int` (`> 0`) | Total connections TenantForge may open against this host across pooled and dedicated non-pooled sessions. | Preserves connection headroom for live application traffic so migration workers never exhaust `max_connections`. |
| `paused` | `boolean` (default `false`) | Whether new migration claims and non-draining execution on this host are halted. | Allows operators or automated Resource-error handlers (disk full `53100`, OOM `53200`, failover) to isolate an unhealthy host immediately without aborting runs on healthy hosts. |
| `pause_reason` | `text` (nullable) | Sanitized reason the host was paused (operator action or automated protection trigger). | Gives on-call operators immediate context during incident triage and runbook execution. |
| `replica_lag_threshold_ms` | `bigint` (nullable, `> 0`) | Optional maximum acceptable replication lag in milliseconds before claims on this host pause or throttle. | Prevents migration write/DDL pressure from pushing read replicas past application staleness SLOs. |
| `created_at` | `timestamptz` | Control-plane timestamp when the host was registered. | Supports inventory auditing and operational diagnostics. |
| `updated_at` | `timestamptz` | Control-plane timestamp of the last host configuration or pause-state change. | Helps operators correlate host state changes with run incidents. |

### `tenants`

Represents an onboarded tenant database or schema managed by the control plane.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `id` | `uuid` (PK) | Immutable surrogate tenant identifier. | Serves as the stable foreign key across runs, targets, drift findings, and advisory lock derivation, avoiding mutable or hostile string slugs in internal keys. (Never emitted in metric labels.) |
| `slug` | `text` (unique) | Human- and CLI-friendly tenant identifier validated against strict character rules. | Gives operators and CI readable tenant targeting without exposing internal UUIDs or raw schema names everywhere. |
| `tier` | `text` / enum | Logical tenant classification (for example, `Standard`, `Enterprise`, `Internal`). | Drives ring assignment, rollout ordering, and optional per-tier concurrency or canary selection rules. |
| `isolation_mode` | `text` / enum (`SchemaPerTenant` \| `DatabasePerTenant`) | Physical multi-tenancy strategy for this tenant. | Tells `ITenantConnectionFactory` whether to share a host/database `NpgsqlDataSource` with `SET LOCAL search_path` or route to a dedicated database pool. |
| `status` | `text` / enum (`Active` \| `Suspended` \| `Decommissioned` \| `Adopting`) | Operational lifecycle status of the tenant in the fleet. | Enforces fleet rules: suspended tenants skip runs and block reactivation until catch-up; decommissioned tenants stop safely at step boundaries; adopting tenants undergo baseline fingerprinting without executing DDL. |
| `connection_ref` | `text` | Non-secret logical reference passed to `ISecretProvider` at execution time. | Satisfies Invariant I7 by ensuring the control plane never persists database passwords, raw connection strings, or tenant credentials. |
| `schema_name` | `text` (nullable) | Target PostgreSQL schema name for `SchemaPerTenant` tenants (validated and identifier-quoted at every use site). | Identifies which schema receives `search_path` scoping and DDL template rendering; strict validation and quoting block SQL injection from hostile schema names. |
| `host_key` | `text` (FK -> `db_hosts.host_key`) | Physical host currently hosting this tenant. | Enables global host-level concurrency caps and host pause checks during worker target claiming. |
| `maintenance_window` | `jsonb` (nullable) | Optional allowed execution schedule (window start, duration, timezone). | Supports scheduling disruptive or lock-sensitive migrations during low-traffic tenant hours (`Could` scope). |
| `estimated_size_bytes` | `bigint` (nullable, `>= 0`) | Optional approximate tenant data/table footprint. | Feeds dry-run duration estimates and helps operators order large tenants into controlled batches. |
| `last_applied_sequence` | `bigint` (nullable) | Cached highest `migration_plans.sequence` known to the control plane. | Speeds up API status views and run prerequisite pre-checks; strictly a cache because tenant-side `__tenantforge_history` remains authoritative (Invariant I1). |
| `created_at` | `timestamptz` | Control-plane timestamp when the tenant was registered. | Supports fleet onboarding auditing and late-tenant inclusion checks (`include_new_tenants`). |
| `updated_at` | `timestamptz` | Control-plane timestamp of the last tenant metadata or status update. | Tracks lifecycle transitions (suspension, host moves, sequence cache updates). |

### `migration_plans`

Immutable, versioned, canonical-checksummed migration definitions published from trusted CI. Once published, rows are protected against mutation via database permissions and a defensive trigger (Invariant I6).

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `id` | `uuid` (PK) | Immutable surrogate identifier for the published plan. | Provides a compact FK target for `migration_runs` while allowing readable `version` strings. |
| `version` | `text` (unique) | Human-readable semantic or release version of the migration plan. | Gives operators, CLI commands, and tenant `__tenantforge_history` a clear, unambiguous release label. |
| `sequence` | `bigint` (unique, monotonic) | Strictly increasing integer sequence number across all plans. | Establishes total ordering for prerequisite validation, catch-up detection, and `last_applied_sequence` comparisons. |
| `requires_sequence` | `bigint` (nullable) | Optional prerequisite `sequence` that every in-scope tenant must already have applied. | Prevents out-of-order execution (for example, running a Backfill or Contract plan on a tenant that skipped the corresponding Expand plan). |
| `checksum` | `char(64)` | SHA-256 hex digest of the canonicalized full manifest (step types, SQL, timeouts, flags, order). | Guarantees integrity beyond SQL text alone; workers recompute and verify this checksum at claim time to reject tampered manifests (Invariant I6). |
| `phase` | `text` / enum (`Expand` \| `Backfill` \| `Contract`) | Migration safety classification. | Enforces phase-specific gates: destructive drops are blocked outside `Contract`, and `Contract` requires independent approval plus fleet-wide prerequisite completion. |
| `manifest_json` | `jsonb` | Canonical serialized plan manifest containing ordered typed steps and any acknowledged raw SQL steps. | Serves as the single immutable execution specification read by linters, dry-runs, and workers. |
| `lint_report_json` | `jsonb` | Persisted output from `IPlanLinter` generated at publish time (findings, lock/rewrite risks, raw SQL flags). | Preserves an immutable record of what safety checks passed or required acknowledgement when the plan was published. |
| `expected_fingerprints_json` | `jsonb` (nullable) | Optional expected catalog fingerprints or post-state assertions. | Enables post-execution verification (`Verifying` stage) and drift baseline alignment without inspecting an external database at runtime. |
| `source_provenance` | `jsonb` / `text` | Source metadata such as repository, Git commit SHA, CI pipeline run, and PR identifier. | Establishes end-to-end audit traceability from database change back to reviewed source code (Invariant I6). |
| `published_by` | `text` | Authenticated CI workload or publisher identity that created the plan. | Enforces RBAC (`Publisher`) and four-eyes separation of duties (the publisher cannot approve their own `Contract` plan). |
| `published_at` | `timestamptz` | Timestamp when the plan was published and locked immutable. | Records publication timeline and enforces strict immutability after this point. |
| `approved_by` | `text` (nullable) | Independent `Approver` identity when the plan requires approval (mandatory for `Contract` or unsafe raw SQL). | Enforces four-eyes control (`approved_by != published_by`) before destructive or unlinted operations can start a run. |
| `approved_at` | `timestamptz` (nullable) | Timestamp when independent plan approval was granted. | Provides auditable proof that approval preceded `CanaryRunning`. |

### `migration_runs`

Coordinates the rollout of a single immutable `migration_plans` record across a scoped fleet of tenants.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `id` | `uuid` (PK) | Unique run identifier. | Links targets, audit events, and tenant `application_name` / `__tenantforge_history` entries back to a specific rollout attempt. |
| `migration_plan_id` | `uuid` (FK -> `migration_plans.id`) | Plan being rolled out by this run. | Binds all targets in the run to one immutable, checksummed plan version. |
| `created_by` | `text` | Authenticated operator or automation identity that initiated the run. | Establishes accountability for rollout creation and operator audit trails. |
| `row_version` | `bigint` (concurrency token) | Optimistically incremented version exposed as HTTP `ETag` and validated via `If-Match`. | Prevents lost updates during concurrent operator commands (pause, resume, abort, canary approval) and run gate transitions. |
| `status` | `text` / enum (`Draft` \| `CanaryRunning` \| `RollingOut` \| `Paused` \| `Aborted` \| `Completed` \| `CompletedWithExceptions`) | Current lifecycle state of the rollout. | Drives claim eligibility, ring progression, soak evaluation, and terminal completion semantics (ensuring partial failures resolve to `CompletedWithExceptions` rather than hanging). |
| `pause_reason` | `text` (nullable) | Explanation when `status = Paused` (circuit breaker trip, operator pause, host protection, or kill switch). | Tells operators why rollout stopped and what gates must be re-evaluated before resuming. |
| `include_new_tenants` | `boolean` (default `false`) | Whether tenants onboarded while the run is active should have late targets added automatically. | Controls fleet consistency between mid-run tenant provisioning and active rollout waves. |
| `max_parallelism` | `int` (`> 0`) | Global cap on simultaneously in-flight targets for this run across all workers. | Bounds fleet-wide blast radius and database load independently of per-host caps. |
| `timeout_policy_json` | `jsonb` | Configured `lock_timeout`, `statement_timeout`, `idle_in_transaction_session_timeout`, and overall attempt budget. | Enforces Invariant I4 by bounding worst-case application query stall and orphaned transaction lifetimes per run. |
| `breaker_policy_json` | `jsonb` | Sliding window size, minimum sample size, deterministic/drift and transient failure thresholds, and repeated-signature rules. | Prevents a bad migration from cascading across the whole fleet while avoiding false trips on isolated transient noise (Invariant I5). |
| `rollout_policy_json` | `jsonb` | Canary tenant selection, soak duration, ring/batch sizing, strict vs rolling batch mode, and manual approval requirements. | Controls blast-radius progression and ensures canary stability before broad rollout. |
| `canary_soak_until` | `timestamptz` (nullable) | Control-plane timestamp when the canary soak period finishes. | Enforces an observation window after canary success before promoting to broader rings. |
| `canary_approved_by` | `text` (nullable) | Identity of the `Approver` who promoted the run past canary when manual approval is configured. | Enforces human sign-off gates between canary validation and fleet rollout. |
| `canary_approved_at` | `timestamptz` (nullable) | Timestamp of canary promotion approval. | Audits gate timing against soak completion. |
| `created_at` | `timestamptz` | When the run was created in `Draft`. | Tracks run age and scheduling latency. |
| `started_at` | `timestamptz` (nullable) | When the run first transitioned out of `Draft` into `CanaryRunning`. | Marks rollout start for duration metrics and SLA reporting. |
| `completed_at` | `timestamptz` (nullable) | When the run entered a terminal state (`Completed`, `CompletedWithExceptions`, or `Aborted`). | Marks rollout finish and enables historical run duration queries. |

### `tenant_migration_targets`

Per-tenant execution state machine and durable PostgreSQL work queue item within a run.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `id` | `uuid` (PK) | Unique target identifier. | Primary key used in `FOR UPDATE SKIP LOCKED` claims and as the first element of the fencing tuple `(target_id, lease_owner, lease_epoch)`. |
| `migration_run_id` | `uuid` (FK -> `migration_runs.id`) | Parent run. | Groups targets for run-level parallelism caps, ring gates, breaker accounting, and completion checks; part of unique `(migration_run_id, tenant_id)`. |
| `tenant_id` | `uuid` (FK -> `tenants.id`) | Target tenant. | Identifies which tenant is migrated; part of unique `(migration_run_id, tenant_id)` and the partial unique index allowing at most one in-flight execution per tenant across all runs (Invariant I2 defense in depth). |
| `host_key` | `text` (FK -> `db_hosts.host_key`) | Host key snapshotted/pinned for target scheduling. | Allows the claim query to enforce host concurrency caps and host pause state directly in the claim transaction. |
| `ring` | `int` (`>= 0`) | Rollout ring number (`0` = Canary, `1..N` = subsequent waves). | Ensures lower-risk canary or early-tier tenants succeed and soak before later rings become claimable. |
| `batch_number` | `int` (`>= 0`) | Batch ordinal within the ring. | Enables strict or rolling batch progression to limit concurrent blast radius inside large rings. |
| `status` | `text` / enum (`Pending` \| `BlockedByLock` \| `PreflightChecking` \| `Migrating` \| `Verifying` \| `Succeeded` \| `BlockedByDrift` \| `Failed` \| `Quarantined` \| `Skipped` \| `Cancelled`) | Current state of this tenant's migration within the run. | Drives claim/reclaim predicates, breaker calculations (quarantined targets are excluded), and operator triage. |
| `attempt_count` | `int` (`>= 0`) | Number of execution attempts started for this target. | Enforces max retry limits for transient/lock failures and informs operator diagnosis. |
| `next_eligible_at` | `timestamptz` | Earliest control-plane DB clock time when a claimable target may be picked up. | Implements exponential backoff with full jitter and lock-contention deferral without busy-looping workers. |
| `lease_owner` | `text` (nullable) | Identifier of the worker replica currently holding the active lease. | Part of the fencing tuple `(target_id, lease_owner, lease_epoch)` so only the active owner can update progress or terminal state (Invariant I3). |
| `lease_expires_at` | `timestamptz` (nullable) | Control-plane DB timestamp when the current lease expires if not renewed by heartbeats. | Enables the reclaimer to recover crashed or partitioned workers using the DB clock alone, immune to worker clock skew. |
| `lease_epoch` | `bigint` (default `0`, monotonic) | Strictly increasing counter incremented on every claim and reclaim. | Core fencing token preventing a paused zombie worker from writing stale outcomes after its lease was reclaimed (Invariant I3). |
| `current_attempt_id` | `uuid` (nullable) | Unique ID generated on each claim for the current execution attempt. | Embedded in tenant `application_name` and `__tenantforge_history` so orphan session termination and crash reconciliation can distinguish attempts unambiguously. |
| `last_error_class` | `text` / enum (nullable: `Transient` \| `Deterministic` \| `Config` \| `Resource`) | SQLSTATE-derived classification of the latest failure. | Separates retryable contention/network errors from deterministic DDL failures, tenant config errors, and host resource emergencies (Invariant I5). |
| `last_sqlstate` | `varchar(5)` (nullable) | Five-character PostgreSQL `SQLSTATE` from the latest failure (for example, `55P03`, `40P01`, `42501`). | Enables precise diagnostic triage and deterministic classification verification without exposing raw row data. |
| `last_error_signature` | `text` (nullable) | Normalized structural hash/template of the error (SQLSTATE + sanitized object/template, free of PII). | Allows the circuit breaker to trip immediately when the same structural failure hits multiple distinct tenants. |
| `sanitized_error_message` | `text` (nullable) | Redacted, safe error summary with PostgreSQL `DETAIL`, row values, and credentials stripped. | Gives operators actionable error context in API/CLI/logs while upholding Invariant I7. |
| `started_at` | `timestamptz` (nullable) | When the target first entered execution. | Tracks per-tenant migration duration and SLA outliers. |
| `completed_at` | `timestamptz` (nullable) | When the target reached a terminal status (`Succeeded`, `Failed`, `Skipped`, `Cancelled`). | Supports run completion metrics and audit timelines. |
| `updated_at` | `timestamptz` | Control-plane timestamp of the most recent fenced or operator update. | Assists stale-target detection and operational debugging. |

### `target_step_progress`

Tracks per-step execution progress for multi-step non-transactional plans and resumable batch backfills.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `target_id` | `uuid` (PK part 1, FK -> `tenant_migration_targets.id`) | Parent target being executed. | Associates step checkpoints with the exact run and tenant target. |
| `step_key` | `text` (PK part 2) | Stable unique step key from `migration_plans.manifest_json`. | Identifies which step in the ordered manifest owns this checkpoint. |
| `status` | `text` / enum (`Pending` \| `Running` \| `Completed` \| `Failed` \| `Skipped`) | Execution state of the individual step. | Enables non-transactional plans and backfills to resume from the first incomplete step after crash or pause. |
| `cursor_json` | `jsonb` (nullable) | Last committed keyset pagination cursor for `Backfill` steps. | Allows large backfills to pause/abort cleanly at batch boundaries and resume without re-scanning already processed rows. |
| `rows_processed` | `bigint` (`>= 0`, default `0`) | Cumulative count of rows updated/backfilled across completed batches. | Provides progress visibility (percentage/rate) for long-running backfills without querying tenant tables directly from the API. |
| `attempt_id` | `uuid` (nullable) | `current_attempt_id` of the worker that last persisted this step row. | Aids forensic diagnosis if a step fails or is reclaimed mid-backfill. |
| `updated_at` | `timestamptz` | Control-plane timestamp of the last checkpoint update. | Detects stalled backfills and tracks batch throughput. |

### `drift_findings`

Records schema, history, or precondition divergences detected at L0 (history), L1 (scoped preconditions), or L2 (catalog fingerprint), along with scoped waiver governance.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `id` | `uuid` (PK) | Unique drift finding identifier. | Allows API, CLI, and waiver approvals to reference a specific finding unambiguously. |
| `tenant_id` | `uuid` (FK -> `tenants.id`) | Tenant where drift was observed. | Isolates drift findings to the affected tenant so unrelated healthy tenants are not blocked. |
| `migration_run_id` | `uuid` (nullable, FK -> `migration_runs.id`) | Run during which L0/L1 drift was detected (null for scheduled/on-demand L2 scans). | Connects preflight/in-transaction blockers to the run they paused or blocked. |
| `target_id` | `uuid` (nullable, FK -> `tenant_migration_targets.id`) | Target blocked by this finding, if triggered during target execution. | Links `BlockedByDrift` targets to the exact finding requiring remediation or waiver. |
| `layer` | `text` / enum (`L0` \| `L1` \| `L2`) | Verification layer that produced the finding. | Distinguishes history mismatches (`L0`), plan-scoped precondition failures (`L1`), and full catalog fingerprint divergences (`L2`). |
| `finding_type` | `text` | Categorized mismatch type (for example, `MissingObject`, `ColumnMismatch`, `UnexpectedIndex`, `InvalidIndex`, `HistoryGap`). | Drives policy severity rules (for example, unexpected extra index as `Warning` vs missing target column as `Blocking`). |
| `severity` | `text` / enum (`Blocking` \| `Warning` \| `Info`) | Operational impact level of the finding. | Determines whether target execution must halt (`Blocking`) or proceed with visibility (`Warning`/`Info`). |
| `object_reference` | `text` | Safely formatted schema-qualified database object identifier (no row data). | Pinpoints the exact table, column, constraint, or index for operator remediation. |
| `details_json` | `jsonb` | Sanitized structural comparison metadata (expected vs observed `pg_catalog` attributes). | Explains what drifted without leaking tenant data or credentials (Invariant I7). |
| `resolution_status` | `text` / enum (`Open` \| `Waived` \| `Resolved` \| `Expired`) | Current disposition of the finding. | Controls whether the finding still blocks claims; expired waivers automatically cease to permit execution. |
| `waiver_reason` | `text` (nullable) | Operator justification for waiving a drift finding. | Ensures temporary exceptions are explicitly reasoned and auditable. |
| `waived_by` | `text` (nullable) | Identity of the operator who requested/recorded the waiver. | Enforces separation of duties (`waiver_approved_by != waived_by` for `Blocking` findings). |
| `waiver_approved_by` | `text` (nullable) | Identity of an independent `Approver` required when waiving a `Blocking` finding. | Prevents unilateral bypass of safety-critical schema checks. |
| `waiver_expires_at` | `timestamptz` (nullable) | Mandatory expiration timestamp for any waiver. | Guarantees waivers are time-bounded and re-block automatically once expired. |
| `detected_at` | `timestamptz` | When the drift check recorded the finding. | Tracks drift age and detection source. |
| `resolved_at` | `timestamptz` (nullable) | When the finding was resolved by schema repair or compensating plan. | Closes the drift lifecycle for fleet compliance reporting. |

### `audit_events`

Append-only security and operational audit log written in the same control-plane transaction as every operator or system-level governance mutation. `UPDATE` and `DELETE` are denied via database privileges and triggers.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `id` | `bigint` / `uuid` (PK) | Monotonic sequence or unique event ID. | Provides deterministic ordering and unambiguous audit record referencing. |
| `occurred_at` | `timestamptz` | Control-plane DB timestamp when the audited mutation committed. | Establishes an authoritative timeline immune to client/worker clock skew. |
| `actor_id` | `text` | Authenticated user, CI workload, or internal subsystem (`breaker`, `reclaimer`). | Identifies who or what performed the privileged action. |
| `actor_role` | `text` | Effective RBAC role (`Viewer`, `Operator`, `Approver`, `Publisher`, `Admin`, `System`) used for authorization. | Proves the action was permitted under the security model at the time it executed. |
| `action` | `text` | Standardized event verb (for example, `PlanPublished`, `ContractApproved`, `RunPaused`, `TargetQuarantined`, `DriftWaived`, `KillSwitchActivated`). | Enables filtering, alerting, and compliance queries over privileged mutations. |
| `subject_type` | `text` | Entity kind affected (`MigrationPlan`, `MigrationRun`, `TenantMigrationTarget`, `DriftFinding`, `DbHost`, `System`). | Normalizes audit queries across all control-plane resources. |
| `subject_id` | `text` | Primary identifier of the affected entity. | Ties every audit record to the exact mutated row. |
| `reason` | `text` (nullable) | Operator-supplied explanation (required for overrides, waivers, pauses, quarantines, and kill switch). | Captures operational intent for post-incident reviews and four-eyes audits. |
| `before_state_json` | `jsonb` (nullable) | Sanitized snapshot of relevant fields prior to the mutation. | Demonstrates exact state transition without leaking secrets or tenant PII. |
| `after_state_json` | `jsonb` (nullable) | Sanitized snapshot of relevant fields after the mutation. | Verifies the resulting state committed in the same transaction. |
| `correlation_id` | `text` | Request, CLI invocation, or distributed trace correlation ID. | Connects API/CLI logs and OpenTelemetry traces directly to persisted audit entries. |
| `idempotency_key` | `text` (nullable) | Client-supplied idempotency key for mutating API commands. | Links deduplicated retries to the single authoritative mutation that executed. |

### `outbox_messages`

Optional transactional outbox for publishing sanitized control-plane events (SSE streams, telemetry integrations, or webhooks). Delivery is strictly at-least-once; consumers must deduplicate using `event_id`.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `event_id` | `uuid` (PK) | Unique event identifier serving as the consumer idempotency key. | Allows downstream consumers to safely handle duplicate deliveries inherent to at-least-once outbox dispatch. |
| `event_type` | `text` | Versioned contract name defined in `TenantForge.Contracts`. | Enables typed deserialization and forward-compatible schema evolution for subscribers. |
| `aggregate_type` | `text` | Originating control-plane aggregate type (`MigrationRun`, `TenantMigrationTarget`, `DriftFinding`). | Supports topic routing and partitioned consumer ordering if needed. |
| `aggregate_id` | `uuid` / `text` | Identifier of the aggregate that emitted the event. | Enables per-run or per-target SSE stream filtering. |
| `payload_json` | `jsonb` | Sanitized integration event payload (no credentials, raw SQL `DETAIL`, or tenant PII). | Persists event state atomically alongside the control-plane mutation so state changes and notifications cannot diverge. |
| `occurred_at` | `timestamptz` | Control-plane timestamp when the originating transaction committed. | Preserves event chronology regardless of dispatch delay. |
| `attempt_count` | `int` (`>= 0`, default `0`) | Number of delivery attempts made by the outbox dispatcher. | Drives retry backoff and dead-letter alerting for chronically failing sinks. |
| `next_attempt_at` | `timestamptz` | Earliest timestamp the dispatcher should retry delivery. | Supports partial-index polling and exponential backoff for transient sink failures. |
| `dispatched_at` | `timestamptz` (nullable) | Timestamp when delivery succeeded (null while pending). | Separates pending outbox backlog from already-delivered history for fast partial-index scans. |
| `last_error` | `text` (nullable) | Sanitized delivery failure summary (never contains secrets or signed webhook tokens). | Aids debugging when SSE or webhook delivery stalls. |

## Tenant-side `__tenantforge_history`

One table lives inside **every** tenant schema (in `SchemaPerTenant` mode) or tenant database (in `DatabasePerTenant` mode). It is the authoritative source of truth for whether a plan or step has been applied (Invariant I1).

Transactional DDL and its `__tenantforge_history` row (`step_key = '*'`) commit in the same PostgreSQL transaction. Non-transactional work records one row per completed step using each step's `step_key`.

| Property | Type / Constraints | Description | Why it exists |
|---|---|---|---|
| `plan_sequence` | `bigint` (PK part 1) | `migration_plans.sequence` of the applied plan. | Establishes linear applied-version order inside the tenant itself so L0 checks and crash reconciliation do not trust control-plane caches. |
| `step_key` | `text` (PK part 2) | `'*'` for an atomically committed transactional plan, or the individual manifest `step.key` for non-transactional steps. | Unifies transactional and step-wise non-transactional history under one composite PK `(plan_sequence, step_key)`, enabling step-level resume without re-running completed non-transactional steps. |
| `plan_version` | `text` | `migration_plans.version` applied to this tenant. | Makes direct tenant inspection human-readable during DBA troubleshooting. |
| `plan_checksum` | `char(64)` | SHA-256 canonical manifest checksum verified when execution ran. | Detects if a different manifest was ever executed under the same sequence/version (L0 integrity check). |
| `rendered_sql_hash` | `char(64)` (nullable) | SHA-256 hash of the rendered tenant-specific SQL statements executed (when applicable). | Records exact rendered statement provenance per tenant without storing full SQL blobs or sensitive literals. |
| `applied_at` | `timestamptz` | Tenant PostgreSQL database timestamp when the plan or step committed. | Provides authoritative commit timing directly inside the tenant database. |
| `run_id` | `uuid` | Control-plane `migration_runs.id` that executed this change. | Links tenant-side reality back to the originating rollout run during audits or incident analysis. |
| `attempt_id` | `uuid` | Control-plane `tenant_migration_targets.current_attempt_id` that performed the commit. | Lets the reclaimer prove unambiguously whether a crashed or timed-out attempt actually committed before requeueing. |
| `lease_epoch` | `bigint` | Control-plane `lease_epoch` under which the worker executed. | Provides forensic traceability if a stale-lease event or orphan backend investigation occurs. |
| `tool_version` | `text` | Version of the TenantForge worker/executor that applied the migration. | Helps diagnose whether a specific tool build introduced unexpected catalog behavior or history differences. |

## Indexing and constraints

At minimum, the control-plane schema must enforce the following constraints and indexes:

| Constraint / Index | Target Table | Definition / Predicate | Why it exists |
|---|---|---|---|
| Unique run/tenant target | `tenant_migration_targets` | `UNIQUE (migration_run_id, tenant_id)` | Prevents duplicate targets for the same tenant within a single run. |
| Partial unique in-flight per tenant | `tenant_migration_targets` | `UNIQUE (tenant_id) WHERE status IN ('PreflightChecking', 'Migrating', 'Verifying')` | Enforces Invariant I2 at the control-plane level as defense in depth alongside tenant-side PostgreSQL advisory locks, preventing overlapping runs on the same tenant. |
| Partial claim index | `tenant_migration_targets` | `(migration_run_id, ring, batch_number, next_eligible_at) WHERE status IN ('Pending', 'BlockedByLock')` | Keeps worker `FOR UPDATE SKIP LOCKED` claim queries fast over large fleets by indexing only claimable rows matching the actual claim predicate. |
| Partial reclaim index | `tenant_migration_targets` | `(lease_expires_at) WHERE status IN ('PreflightChecking', 'Migrating', 'Verifying')` | Allows the lease reclaimer to locate expired leases in $O(\text{expired})$ time without scanning completed targets. |
| Partial pending outbox index | `outbox_messages` | `(next_attempt_at) WHERE dispatched_at IS NULL` | Prevents outbox polling from scanning historical dispatched messages. |
| Drift lookup index | `drift_findings` | `(tenant_id, resolution_status)` | Accelerates preflight open-drift checks and operator triage per tenant. |
| Audit subject & time index | `audit_events` | `(subject_type, subject_id, occurred_at DESC)` | Supports rapid operator and compliance reconstruction of all actions taken on a run, target, plan, or host. |
| Immutable plan protection | `migration_plans` | Revoked `UPDATE`/`DELETE` grants + `BEFORE UPDATE OR DELETE` trigger | Enforces Invariant I6 in PostgreSQL so published manifests, checksums, and provenance cannot be silently altered even by application bugs. |
| Append-only audit protection | `audit_events` | Revoked `UPDATE`/`DELETE` grants + `BEFORE UPDATE OR DELETE` trigger | Guarantees tamper-evident operator and system audit trails. |

Use partial indexes that match the actual claim and reclaim predicates. Validate query plans with `EXPLAIN (ANALYZE, BUFFERS)` on representative fleet data before tuning.
