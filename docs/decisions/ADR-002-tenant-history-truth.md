# ADR-002: Tenant-Side History as Source of Truth

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariant:** `I1`

## Decision
Tenant-side `__tenantforge_history` is authoritative for applied plan/step state. Transactional steps insert history in the same transaction as DDL; non-transactional steps persist `(plan_sequence, step_key)` per completed step. Control-plane state is rebuildable coordination state, and `LeaseReclaimerWorker` reconciles from tenant history before requeueing.
