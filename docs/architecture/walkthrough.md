# TenantForge End-to-End Architecture Walkthrough

1. **Plan Lint & Publish (`Api` / `Cli` -> `Application` -> `Postgres` -> `Persistence`)**:
   - `PlanEndpoints` (`POST /api/v1/plans/lint`, `POST /api/v1/plans`) runs `PostgresPlanLinter` (`IPlanLinter`), canonicalizes via `CanonicalManifestSerializer`, hashes via `PlanChecksumCalculator`, and persists immutable `MigrationPlan` + `AuditEvent`.
   - `Contract` / `RawSql` plans require four-eyes approval (`POST /api/v1/plans/{id}/approve`) stored in append-only `plan_approvals` (`PlanApproval`).
2. **Run Launch (`Api` -> `Application` -> `Persistence`)**:
   - `POST /api/v1/runs` validates lint, `PlanApproval`, `requires_sequence`, and `IAppVersionAssertion` via `RunCreationValidator`, then creates `MigrationRun` (`CanaryRunning`, `ring=0` canary + `ring=1` fleet targets).
3. **Worker Claim, Heartbeat & Execution (`Worker` -> `Persistence` -> `Postgres`)**:
   - `TargetClaimWorker` calls `PostgresTargetLeaseStore.TryClaimNextAsync` (`FOR UPDATE SKIP LOCKED`, canonical lock order `migration_runs` -> `db_hosts`, global kill-switch check).
   - `TargetExecutionRunner` re-verifies `PlanChecksumCalculator.Compute(manifest) == PlanChecksum`, registers with `TargetLeaseHeartbeat` (batched renewal + monotonic local self-fencing), resolves `connection_ref` via `ISecretProvider`, and executes via `TenantTransactionalExecutor` (or `TenantNonTransactionalExecutor` / `BackfillStepExecutor`).
4. **Reclaim, Rollout Gates & Operator Recovery**:
   - `LeaseReclaimerWorker` terminates orphan sessions (`PostgresOrphanSessionTerminator`), waits for exit, and reconciles from `__tenantforge_history` (`TenantHistoryRepository.FindAppliedAsync`).
   - `RunReconcilerWorker` invokes `EfCoreRolloutOrchestrator` to evaluate `CircuitBreakerEvaluator`, advance `CanaryRunning -> RollingOut`, and finalize `Completed` / `CompletedWithExceptions`.
   - Operators control runs/targets/hosts/kill-switch via `TenantForge.Api` (`ETag` + `Idempotency-Key` + `AuditEvent`) or `TenantForge.Cli`.
