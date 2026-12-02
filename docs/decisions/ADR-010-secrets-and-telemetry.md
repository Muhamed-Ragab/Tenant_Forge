# ADR-010: Secret References, Redaction & Telemetry Label Safety

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariant:** `I7`

## Decision
Control plane stores `connection_ref` only, resolved in memory via `ISecretProvider`. `RegexAndFieldSecretRedactor` strips PostgreSQL `DETAIL`/`WHERE`/`HINT`, credentials, tokens, and emails before persistence or telemetry. `TenantForgeTelemetry` enforces metric label safety by rejecting `tenant_id`, `slug`, and `schema_name`.
