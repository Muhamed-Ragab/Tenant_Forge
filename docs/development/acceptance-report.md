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
- `dotnet test TenantForge.slnx --filter "FullyQualifiedName!~Integration&Category!=Chaos"`: **111 passed, 0 failed**
- **Known Environment Gap**: Testcontainers integration tests (`Integration` and `Category=Chaos`) and `tests/TenantForge.Benchmarks` require a running Docker daemon / PostgreSQL 16+ instance and were not executed in this environment where Docker is offline. Run `dotnet test TenantForge.slnx --configuration Release` in CI or with Docker running for full end-to-end execution.
