# ADR-007: Forward-Only Execution & Compensating Plans

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariant:** `I8`

## Decision
TenantForge never executes automatic down migrations. `AbortRunAsync` cancels only `Pending` and `BlockedByLock` targets; `Succeeded` targets remain applied. Recovery is always a new reviewed compensating plan.
