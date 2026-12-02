# ADR-003: Distributed Leases, Epoch Fencing & Self-Fencing

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariants:** `I2`, `I3`

## Decision
Workers claim targets atomically via `FOR UPDATE SKIP LOCKED` in `PostgresTargetLeaseStore` using canonical lock ordering (`migration_runs` -> `db_hosts`). Every claim increments `lease_epoch` and assigns `current_attempt_id`. All worker mutations are fenced by `(target_id, lease_owner, lease_epoch)`. `TargetLeaseHeartbeat` renews active leases in batches and self-fences locally on 0-row renewal or monotonic deadline expiry.
