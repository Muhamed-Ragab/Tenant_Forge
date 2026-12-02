# Operator Runbook

This runbook describes intended operational responses. Adapt exact commands/endpoints to the implemented API and CLI; never invent command names in production procedures.

## First response

1. Identify run, ring, target, tenant, host, plan version, step, and correlation ID.
2. Inspect sanitized error class, SQLSTATE, retry history, lease epoch, and tenant history.
3. Check host health, connection budget, replica lag, and active PostgreSQL sessions.
4. Do not manually edit control-plane target state to force progress.
5. Record operator action and reason through the authorized API so the audit event is persisted.

## Common states

### BlockedByLock

- Check active transactions and lock holders on the tenant host.
- Confirm the configured `lock_timeout` and `statement_timeout`.
- Reschedule/retry with backoff or a quieter maintenance window.
- Do not increase lock timeout reflexively; it directly increases worst-case application stall.

### BlockedByDrift

- Inspect the finding, object reference, severity, and tenant history.
- Prefer correcting the tenant schema or publishing a repair/compensating plan.
- Waive only with a reason and expiry; blocking findings require independent approval.
- Re-run scoped checks before resuming.

### Failed

- Distinguish deterministic SQL error, tenant configuration, and exhausted transient retries.
- Fix the cause first. Retry only after verifying whether tenant history records a committed step.
- Never manually delete history rows to make a target retry.

### Quarantined

- Treat as excluded from normal rollout until investigated.
- Check repeated lease loss, poison-pill steps, host health, and orphan sessions.
- Retry only after cause is understood and a new attempt is safe.

### Paused

- Identify whether pause came from circuit breaker, operator, host protection, or global kill switch.
- Ensure in-flight work has drained to safe step/batch boundaries.
- Re-evaluate canary, soak, approval, host, and dependency gates before resume.

### CompletedWithExceptions

- Review all failed, quarantined, blocked, and skipped targets.
- Resolve or explicitly accept exceptions.
- Reopen/retry only through supported operator workflows; preserve the audit trail.

## Zombie worker / lease reclaim

- Verify lease expiry using database time.
- Check worker heartbeat and fencing epoch.
- Terminate orphan tenant backend using the dedicated operations privilege.
- Read tenant history before requeue.
- If history proves commit, reconcile as succeeded; otherwise requeue with a new epoch.
- Investigate any non-zero fenced-write metric.

## Host resource incident

For disk-full, memory exhaustion, connection exhaustion, failover, or replica lag:
- Pause the affected host where required.
- Reduce effective concurrency and protect application connection headroom.
- Alert database operations.
- Resume only after health checks and a controlled canary.

## Abort semantics

Abort stops further rollout and drains in-flight work safely. It does not undo tenants that already committed the plan. Any repair is a new forward-only compensating plan.

## Global kill switch

The kill switch must prevent new claims immediately. In-flight work must follow the documented drain/cancel policy; never kill arbitrary database sessions without matching the target/epoch and understanding transaction outcome.
