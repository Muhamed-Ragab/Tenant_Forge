# Tenant Execution Protocol

## Transactional execution

For each transactional unit:

1. Open tenant connection and begin an explicit transaction.
2. Apply `SET LOCAL lock_timeout`, `statement_timeout`, and `idle_in_transaction_session_timeout`.
3. Set a bounded `application_name` identifying run, target, and lease epoch.
4. For schema isolation, set a safely quoted tenant `search_path` followed by `pg_catalog`.
5. Acquire `pg_try_advisory_xact_lock` for the tenant key. If unavailable, defer as lock contention.
6. Re-read tenant history and evaluate scoped preconditions inside the transaction. Pre-flight inspection alone is vulnerable to TOCTOU.
7. Execute the steps.
8. Insert the tenant history row in the same transaction.
9. Commit.

`SET LOCAL` outside a transaction has no effect. Tests must read back settings to prove the configured timeout is active.

`statement_timeout` bounds each statement, not total plan duration. Also bind execution cancellation to lease loss and an overall operation budget.

## Non-transactional execution

Required for commands such as `CREATE INDEX CONCURRENTLY`.

- Use a dedicated non-pooled connection for session-level settings and session advisory lock.
- Execute one step at a time.
- Persist a history row for each completed step.
- Require idempotency and inspect current object state before retry.
- Detect invalid indexes left by failed concurrent index creation; drop invalid artifacts concurrently and rebuild.
- Resume from the first step without a completed history row.

Do not return a session with altered state to a shared pool. Session-level settings and advisory locks are incompatible with PgBouncer transaction pooling.

## Lease and fencing

- Claim increments `lease_epoch` and sets owner/expiry using the control-plane database clock.
- Heartbeat runs independently using a dedicated control-plane connection.
- Every worker update includes target ID, lease owner, and epoch.
- Zero updated rows means lease lost. Cancel tenant work and discard results.
- Tenant advisory locks are a second line of defense; a control-plane lease by itself cannot stop a paused zombie worker.
- On reclaim, identify and terminate orphan tenant backends for that target/epoch before handing work to a new worker.
- Check tenant history before requeueing. If history proves commit, reconcile target as succeeded rather than executing again.

## Error classification

| Class | Examples | Behavior |
|---|---|---|
| Transient | lock unavailable `55P03`, deadlock `40P01`, serialization `40001`, statement timeout `57014`, connection `08xxx`, server shutdown `57P01`–`57P03`, too many connections `53300` | Roll back, back off with full jitter, retry within policy. Do not count each retry as deterministic failure. |
| Deterministic | syntax/undefined object `42xxx`, integrity `23xxx`, data exception `22xxx` | Fail target and feed deterministic breaker accounting. |
| Config | insufficient privilege `42501`, auth `28xxx`, missing DB/schema `3D000`/`3F000` | Fail target as tenant configuration problem. |
| Resource | disk full `53100`, out of memory `53200` | Pause affected host and alert. |

Classification must be explicit and tested. Unknown SQLSTATEs must not silently become success.

## Drift checks

- L0: history head, plan sequence, and checksum checks. Run at pre-flight and again in transaction.
- L1: scoped preconditions for objects touched or depended on by the plan. Evaluate inside the migration transaction.
- L2: scheduled/on-demand full catalog fingerprint against a reference schema.

Use `pg_catalog`, not privilege-filtered `information_schema`, for canonical fingerprints. Ignore unstable values such as OIDs and statistics; compare columns by name; normalize generated names where policy permits. Findings have `Blocking`, `Warning`, or `Info` severity. Waivers are scoped, reasoned, expiring, and require a second approver for blocking findings.

## Backfills

Use indexed keyset pagination, one short transaction per batch, idempotent predicates, and persisted cursors. Pause/abort at batch boundaries. A final sweep must prove no rows remain unprocessed, including rows inserted while the cursor advanced.
