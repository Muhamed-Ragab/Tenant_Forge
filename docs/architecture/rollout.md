# Rollout and State Machines

## Run lifecycle

| From | To | Guard |
|---|---|---|
| Draft | CanaryRunning | Lint passed; dependencies satisfied for all in-scope tenants; Contract approval present; no conflicting active run |
| CanaryRunning | RollingOut | All canaries succeeded, soak elapsed, and manual approval satisfied if required |
| Active | Paused | Breaker, operator pause, or kill switch; in-flight work drains at safe step/batch boundary |
| Paused | CanaryRunning / RollingOut | Resume command re-evaluates gates |
| Any non-terminal | Aborted | Pending work cancelled; in-flight work drains; already-applied tenants are not rolled back |
| RollingOut | Completed | All targets succeeded or intentionally skipped |
| RollingOut | CompletedWithExceptions | No work remains claimable/in-flight, but failures, quarantine, blocking drift, or suspended skips remain |

After target terminal transitions, evaluate run gates while locking the run row. A periodic idempotent reconciler is a safety net and must not create conflicting transitions.

## Target lifecycle

`Pending` / `BlockedByLock` → `PreflightChecking` → `Migrating` → `Verifying` → `Succeeded`.

Other outcomes include `BlockedByDrift`, `BlockedByLock`, `Failed`, `Quarantined`, `Skipped`, and `Cancelled`.

- Pre-flight drift blocks the target and records a finding.
- Lock contention defers with `next_eligible_at`.
- Transient SQL failures roll back and retry with jitter.
- Verification requires both expected post-state and tenant history.
- Lease expiry is reconciled from tenant history; it is not automatically treated as a migration failure.
- Quarantined targets are excluded from normal breaker/completion calculations until operator action.

## Claiming and concurrency

Claims must be atomic. Candidate selection uses `FOR UPDATE SKIP LOCKED`, then updates lease owner, expiry, incremented epoch, and attempt ID in the same transaction.

Enforce:
- Run-level parallelism cap.
- Host-level concurrency cap.
- Ring/batch gate.
- One in-flight target per tenant across runs.

A local `SemaphoreSlim` is insufficient because multiple worker replicas can exceed the global limit. Serialize strict cap accounting with a short run/host lock or explicitly document any permitted overshoot.

## Circuit breaker

Use a sliding window of completed targets, a minimum sample size, and separate deterministic/drift versus transient-exhausted rates. Transient retries do not count as deterministic failures. Repeated identical error signatures across distinct tenants can trip immediately. Canary deterministic failure is zero-tolerance by default.

## Fleet lifecycle

- New tenant during run: add a late target only if `include_new_tenants` is enabled; otherwise provision from the latest completed reference schema and baseline history.
- Suspended tenant: skip; block reactivation until catch-up completes.
- Decommissioned tenant: stop safely at a step boundary.
- Existing fleet adoption: drift scan and baseline history without executing DDL.

## Expand / Backfill / Contract

- Expand must remain compatible with both old and new application versions.
- Backfill is resumable and batch-oriented.
- Contract is destructive and requires independent approval, all prior sequence dependencies complete across the fleet, and an explicit assertion/integration that no old application version remains.
- No automatic down migration. Recovery is a compensating forward plan.
