# TenantForge Product Acceptance Report

## Invariant-to-Test Traceability (`I1`–`I8`)

| Invariant | Test Coverage |
|---|---|
| `I1` (Tenant history truth & drift) | `WalkingSkeletonExecutionTests`, `WorkerCoordinationAndFencingTests.Reclaimer_ReconcilesCommittedAttemptFromHistory_InvariantI1`, `Phase3ExecutorAndDriftTests`, `DriftWaiverServiceTests` |
| `I2` (Single execution per tenant) | `PersistenceSchemaConstraintTests.PartialUniqueInFlightIndex_RejectsConcurrentInFlightTargetForSameTenant`, `WorkerCoordinationAndFencingTests`, `FleetChaosTests` |
| `I3` (Epoch-fenced writes & self-fencing) | `StateMachinePropertyTests`, `TargetLeaseHeartbeatTests`, `WorkerCoordinationAndFencingTests`, `FleetChaosTests` |
| `I4` (Bounded lock/statement timeouts & pool isolation) | `LockBlockerProbeTests`, `Phase3ExecutorAndDriftTests.PooledSchemaConnections_DoNotLeakLocalSearchPathOrTimeouts`, `FleetMigrationBenchmark` |
| `I5` (SQLSTATE classification & breaker separation) | `SqlStateClassifierTests`, `RetryBackoffPolicyTests`, `CircuitBreakerTests` |
| `I6` (Immutable plans, checksums & four-eyes) | `CanonicalChecksumTests`, `PlanLinterRuleTests`, `PersistenceSchemaConstraintTests`, `RbacAndManifestTamperTests` |
| `I7` (No tenant data/secrets in control plane) | `PostgresIdentifierQuoterTests`, `PlanStepSqlRendererTests`, `PostgresErrorSanitizerTests`, `CanarySecretLeakTests`, `MetricLabelSafetyTests` |
| `I8` (Forward-only execution & Contract gates) | `MigrationRunStateMachineTests`, `TargetStateMachineTests`, `RunCreationValidatorTests`, `EfCoreOperationsService` |

## Verification Status

- `dotnet format TenantForge.slnx --verify-no-changes`: **Pass**
- `dotnet build TenantForge.slnx --configuration Release`: **Pass (0 errors)**
- `dotnet test TenantForge.slnx --configuration Release` (Unit + Testcontainers Integration + Toxiproxy Chaos): **124 passed, 0 failed, 0 skipped** (`57s`)
- `tests/TenantForge.Benchmarks` (200 schemas, 4 workers, `postgres:16-alpine` / PostgreSQL 16.16): **Pass** (`3.29s`; probe `samples=120`, `p50=0.83ms`, `p95=1.99ms`, `max=56.08ms`)
- Cold Docker Compose boot (`docker compose down -v && docker compose up -d --wait`): **Pass** (`control-db`, `tenant-host-a`, `tenant-host-b`, `toxiproxy` all healthy; `otel-viewer` up)
