# Definition of Done

## Feature-level

- Behavior is implemented in the correct layer.
- Relevant invariant IDs are identified.
- Unit/property/integration/fault tests cover success, failure, concurrency, and recovery as applicable.
- Cancellation and lease loss are handled.
- SQL is parameterized; identifiers are quoted.
- Secrets and tenant PII are not exposed in errors, logs, traces, API payloads, or events.
- Operator mutations are authorized, concurrency-safe, idempotent where appropriate, and audited.
- Documentation and ADRs are updated when behavior or operational policy changes.
- Build, formatter, analyzers, and relevant tests pass; results are reported accurately.

## Product-level acceptance

- Unit, property, integration, and chaos suites run through `dotnet test`/CI.
- Compose environment boots API, multiple workers, control-plane DB, multiple tenant hosts, Toxiproxy, and telemetry viewer without manual repair.
- Every invariant I1–I8 has passing evidence.
- Lock-contention probe confirms maximum query stall within configured `lock_timeout` plus tolerance.
- Canary-secret scan finds no secret/PII leakage.
- Plan linter flags/rejects documented unsafe patterns; published plans are immutable.
- Benchmark covers 200 schemas × 4 workers and a representative database-per-tenant sample, with measured results and stated limits.
- ADR-000 through ADR-011 and architecture walkthrough exist.
- Operator runbook covers blocked, failed, paused, quarantined, and exception states plus global kill switch.

Do not mark the product production-ready solely because the API returns success or the happy-path integration test passes.
