# ADR-008: Three-Layer Drift Detection & Expiring Waivers

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariant:** `I1`

## Decision
`PostgresDriftDetector` checks L0 (`__tenantforge_history`), L1 (`pg_catalog` preconditions, including in-transaction `Migrating -> BlockedByDrift` TOCTOU checks), and L2 (canonical catalog diff). `Blocking` drift waivers require four-eyes approval (`WaiverApprovedBy != WaivedBy`) and an explicit expiry evaluated inline.
