# Architecture Overview

## System boundary

TenantForge is a control plane that executes immutable, pre-authored migration plans against tenant PostgreSQL targets. It coordinates many independent tenant migrations; it does not provide cross-tenant transactions.

## Logical components

```text
CI / Publisher ──> API ──> Control-plane PostgreSQL
                      ▲             ▲
Operator / CLI ───────┘             │
                                    │ claim / heartbeat / state
                              Worker replicas
                                    │
                       Tenant connection factory
                                    │
                 ┌──────────────────┴──────────────────┐
             Tenant Host A                         Tenant Host B
          Tenant schemas / DBs                  Tenant schemas / DBs
          __tenantforge_history                 __tenantforge_history
```

The API handles authentication, authorization, validation, plan publication, operator commands, and read models. Workers claim targets, heartbeat leases, execute tenant-side steps, reconcile outcomes, and advance runs.

### Control-plane providers & stage configuration

Control-plane persistence supports three configurable providers—**PostgreSQL**, **SQL Server**, and **SQLite**—selected via `Persistence:Provider` in stage-specific configuration files:

- **Development** (`appsettings.Development.json`): `SQLite` by default for fast local iteration.
- **Testing** (`appsettings.Testing.json`): `SQLite` by default for fast, isolated unit/integration runs (alongside Testcontainers PostgreSQL for real PostgreSQL semantics).
- **Production** (`appsettings.Production.json`): `PostgreSQL` by default for durable `FOR UPDATE SKIP LOCKED` coordination and production scale.

## Dependency boundaries

| Layer | Owns | Must not own |
|---|---|---|
| Contracts | Transport shapes and stable messages | Domain behavior |
| Domain | State transitions, policies, invariants | Framework, database, transport concerns |
| Application | Use cases, orchestration, ports | Concrete Npgsql/EF implementation |
| Persistence | Control-plane schema and repositories | Tenant DDL execution |
| Postgres | Tenant connections, DDL, history, drift, locks | HTTP/API concerns |
| API | HTTP, auth, validation, composition | Worker execution hot path |
| Worker | Durable background loops | User-facing transport logic |
| CLI | API client | Direct privileged database mutations |

## Why a modular monolith

The control plane and worker share a transactional state model. A modular monolith keeps deployment and consistency simpler while preserving explicit boundaries. Microservices would add network failure modes without a demonstrated need.

Split into services only when measured throughput, independent scaling, team ownership, or availability requirements justify the operational cost.

## Isolation modes

- `SchemaPerTenant`: MVP. Share an `NpgsqlDataSource` per host/database/role; set tenant schema with safely quoted `SET LOCAL search_path`. Do not create one pool per schema.
- `DatabasePerTenant`: behind `ITenantConnectionFactory`. Requires careful pool/data-source lifecycle management and host-level connection budgets. Do not claim fully hardened support until tested.

## Work coordination

Use PostgreSQL row locks and `SKIP LOCKED` to claim targets. Leases make work recoverable; fencing epochs reject stale control-plane writes. Tenant advisory locks prevent concurrent tenant execution even if a lease is incorrectly reclaimed.

A broker or workflow engine may become appropriate at substantially higher scale, multi-region requirements, or when durable timers become central. See ADR-002.

## AstraFlow boundary

AstraFlow is a candidate dependency, not an architectural foundation. Verify package existence and versions. Keep it at the API boundary; domain and worker hot paths should not depend on it.
