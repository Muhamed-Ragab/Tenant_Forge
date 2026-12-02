# ADR-009: Non-Transactional Concurrent Indexes & Resumable Backfills

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariants:** `I1`, `I2`, `I4`

## Decision
`TenantNonTransactionalExecutor` executes `CREATE INDEX CONCURRENTLY` on dedicated non-pooled connections, inspects `pg_index.indisvalid`/`indisready` via `IndexStateInspector`, and drops invalid leftover indexes before rebuilding. `BackfillStepExecutor` runs keyset-paginated batches with fenced `StepProgressRepository` checkpoints and a mandatory final verification sweep.
