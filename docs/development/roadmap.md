# 24-Week Roadmap

The schedule is a planning baseline, not a promise. Drop Should/Could scope before delaying Must safety work.

| Phase | Weeks | Deliverables |
|---|---:|---|
| 0. Walking skeleton | 1–2 | Solution/tooling, dependency verification, Docker infrastructure, `TimeProvider`, vertical slice across three schemas, timeout/advisory-lock/history protocol, lock-blocker probe test |
| 1. Domain and persistence | 3–6 | Aggregates, state machines, property tests, control-plane schema/indexes, immutable plans, checksum, initial linter, `plan lint` |
| 2. Worker engine | 7–10 | Atomic claims, run/host caps, heartbeat, fencing, self-fencing, reclaimer, SQLSTATE classification, reconciler |
| 3. Executor and drift | 11–14 | Connection factory, schema mode, database mode smoke test, non-transactional steps, drift L0/L1/L2, resumable backfills |
| 4. Rollout and API | 15–18 | Canary/soak/approval, strict/rolling batches, breaker, throttle, operator workflows, audit, ETags, idempotency, RBAC, CLI |
| 5. Observability/security | 19–21 | Metrics/traces, alerts, SSE/outbox, secret provider, error sanitization, least-privilege docs |
| 6. Chaos and polish | 22–24 | Nightly chaos suite, PostgreSQL matrix, benchmarks, ADRs, README, demo stack, walkthrough |

## Sequencing principle

Prove the hardest risk first: a lock blocker must cause a bounded timeout, no unbounded application-query stall, and a safe retry. Do not spend weeks polishing API or dashboard surfaces before proving tenant-side execution and lease fencing.

## Scope priorities

- **Must:** schema-per-tenant, canary/batch rollout, leases/fencing, bounded DDL, tenant history, scoped drift, breaker, operator recovery, audit, API/CLI, core metrics, chaos tests.
- **Should:** database-per-tenant hardening, resumable backfills, non-transactional steps, full drift fingerprints, per-host pools, plan linter.
- **Could:** AIMD tuning, webhooks, external SLO gates, maintenance windows, React dashboard.

Dashboard is a stretch goal. CLI plus telemetry dashboard and SSE is sufficient for an initial operator experience.
