# ADR-006: Immutable Plans, Canonical Checksums & Separate Approvals

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariant:** `I6`

## Decision
`migration_plans` is protected by `BEFORE UPDATE OR DELETE` PostgreSQL triggers and `REVOKE UPDATE, DELETE`. Four-eyes approvals are stored in an append-only `plan_approvals` table (also protected by an immutability trigger). Workers recompute `PlanChecksumCalculator.Compute` against `manifest_json` outside the claim lock before executing DDL.
