# ADR-011: Isolation Modes & Bounded Connection Pools

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariants:** `I2`, `I4`, `I7`

## Decision
`TenantConnectionFactory` shares one `NpgsqlDataSource` per `(hostKey, database, role)` for `SchemaPerTenant`, bounds `DatabasePerTenant` pools by `db_hosts.connection_budget`, and opens dedicated `Pooling=false` connections for non-transactional DDL. Schema names are always quoted via `PostgresIdentifierQuoter.ValidateAndQuote`.
