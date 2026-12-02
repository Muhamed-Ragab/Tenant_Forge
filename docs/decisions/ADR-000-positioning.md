# ADR-000: Positioning — Migration Control Plane

- **Status:** Accepted
- **Date:** 2026-12-02

## Context
Fleet PostgreSQL schema/database migrations require coordination, lock bounding, drift isolation, and operator recovery without coupling to ORM schema-diffing or application deployment.

## Decision
TenantForge is strictly a **migration control plane** for PostgreSQL fleets. It does not generate ORM migrations, move tenant data, deploy applications, or coordinate distributed transactions.

## Consequences
All plans are explicit, canonical-checksummed manifests (`PlanManifestDto`) executed under bounded timeouts and tenant-side history (`__tenantforge_history`).
