# Core Invariants

These properties must never be violated. Tests should reference invariant IDs.

| ID | Invariant | Primary protection / evidence |
|---|---|---|
| I1 | Tenant-side `__tenantforge_history` is authoritative for whether a plan/step was applied. Control-plane state is rebuildable coordination state. | History written with transactional DDL; reclaimer reconciles after crash. |
| I2 | At most one execution per tenant at a time. | Tenant-side advisory lock; one-in-flight control-plane constraint is defense in depth. |
| I3 | Every worker control-plane write is fenced by `(target_id, lease_owner, lease_epoch)`. A stale worker updates zero rows. | Epoch increments on claim; all writes include owner and epoch; self-fencing cancellation. |
| I4 | Tenant-side statements never wait indefinitely for locks or execution. | `lock_timeout`, `statement_timeout`, idle transaction timeout, cancellation tied to lease. |
| I5 | Transient contention/availability failures are not deterministic migration failures. | SQLSTATE classification and separate breaker accounting. |
| I6 | Published plans are immutable, canonical-checksummed, provenance-bearing, and re-verified by workers at claim time. | DB permissions/trigger, canonical manifest checksum, claim-time verification. |
| I7 | Control plane stores no tenant data and no tenant secrets, only secret references and sanitized error codes/details. | Secret provider, least privilege, canary-secret test. |
| I8 | Execution is forward-only. No automatic down migrations. Recovery is a new compensating plan. | Abort stops rollout; applied tenants remain applied. |

## Required test traceability

- I1: crash after tenant commit; crash mid-transaction; history reconciliation; precondition race.
- I2: concurrent workers; zombie worker; overlapping runs; advisory-lock contention.
- I3: expired lease and resumed stale worker; clock skew; zero-row fenced update.
- I4: lock blocker probe; timeout read-back; pooled-session setting isolation.
- I5: deadlock/lock timeout/connection failure vs deterministic SQL errors; breaker behavior.
- I6: manifest mutation after publish; checksum mismatch at claim.
- I7: PII-bearing database error; unique canary secret scanned across all output surfaces.
- I8: abort mid-run; verify no tenant is automatically reverted.

A feature that weakens an invariant requires an explicit ADR and a documented replacement guarantee.
