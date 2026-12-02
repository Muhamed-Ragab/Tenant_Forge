# ADR-004: Bounded Execution Timeouts & Advisory Locks

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariants:** `I2`, `I4`

## Decision
Transactional execution applies `SET LOCAL lock_timeout`, `statement_timeout`, `idle_in_transaction_session_timeout`, `application_name = tf:{attemptId:N}`, and identifier-quoted `search_path`, then acquires `pg_try_advisory_xact_lock`. Non-transactional execution uses dedicated non-pooled connections, session-level timeouts, and `pg_try_advisory_lock`.
