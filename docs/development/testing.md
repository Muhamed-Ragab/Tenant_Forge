# Testing Strategy

Testing is organized around invariants and real PostgreSQL behavior, not only handler-level mocks.

## Test layers

1. **Unit tests:** domain value objects, transitions, retry classification, breaker windows, ring gates.
2. **Property tests:** random command/event sequences never produce illegal transitions; terminal/completion invariants always hold.
3. **Integration tests:** Testcontainers PostgreSQL for constraints, claims, advisory locks, DDL, history, catalog inspection, and transaction behavior.
4. **Fault/chaos tests:** Toxiproxy latency/partition, worker termination, database failover, orphan sessions, pool exhaustion.
5. **Performance tests:** representative tenant count and schema/table sizes, with probe queries measuring actual application stall.

## Essential scenarios

### Coordination
- Multiple workers cannot claim the same target.
- Zombie worker resumes after lease reclaim: stale writes affect zero rows and its tenant session cannot continue.
- Crash after tenant commit but before control-plane success update reconciles from history.
- Crash mid-transaction rolls back and safely retries.
- Overlapping runs cannot execute on the same tenant.
- Run and host concurrency caps are globally enforced.
- Worker clock skew does not affect lease expiry.

### Database execution
- A lock blocker causes `55P03` within configured `lock_timeout`; probe-measured query stall stays within timeout plus tolerance.
- Deadlocks and connection failures are transient.
- Failed concurrent index build detects and cleans invalid index state.
- Session settings do not leak across pooled connections.
- Timeouts are read back from `current_setting` in tests.

### Drift and rollout
- Missing/changed object blocks only affected tenant.
- Unexpected extra index is warning when policy allows.
- Drift between preflight and execution is caught by in-transaction precondition.
- Expired waiver blocks again.
- Canary deterministic failure pauses rollout.
- Minimum breaker sample prevents a 1/1 false trip.
- Pause/resume/abort races are protected by optimistic concurrency.
- CompletedWithExceptions does not leave a run hanging.
- Contract gate rejects missing approval or incomplete prerequisites.

### Security and eventing
- Hostile schema names are rejected and identifiers are quoted.
- PII in PostgreSQL error details is sanitized.
- Canary secret does not appear in logs, traces, API responses, errors, or outbox.
- Manifest mutation after publish is rejected.
- RBAC and four-eyes rules reject self-approval.
- Outbox consumers deduplicate by event ID; duplicate delivery is expected.

## CI requirements

- Unit, property, and integration tests on every change.
- PostgreSQL version matrix for oldest supported and newest stable.
- Full chaos suite at least nightly and before release.
- Benchmark artifacts include environment, dataset, concurrency, p50/p95 lock stall, duration, retry rate, reclaim time, throughput, and limitations.
