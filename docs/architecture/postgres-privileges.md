# PostgreSQL Least-Privilege Role Model

Per [security.md](security.md) and Invariants `I6` and `I7`, TenantForge separates database privileges across four non-superuser roles:

| Role | Scope | Allowed | Forbidden |
|---|---|---|---|
| `tf_control_api` | Control-plane DB | `SELECT`/`INSERT` on plans, approvals, audit; `SELECT`/`INSERT`/`UPDATE` on runs, targets, hosts, drift, system_control | `UPDATE`/`DELETE` on `migration_plans`, `plan_approvals`, `audit_events`; any tenant DB access |
| `tf_control_worker` | Control-plane DB | Claim/heartbeat/fenced updates on `tenant_migration_targets`, `target_step_progress`, `outbox_messages` | `UPDATE`/`DELETE` on `migration_plans`, `audit_events`; DDL on control plane |
| `tf_tenant_ddl` | Tenant DB/Schema | Schema DDL + `__tenantforge_history` read/write | `SUPERUSER`, cross-tenant schema access when scoped per-schema |
| `tf_tenant_ops` | Tenant Host | `pg_stat_activity` read + `pg_terminate_backend(pid)` via `pg_signal_backend` | Reading/modifying tenant table rows |

See [least-privilege-roles.sql](../../infra/postgres/least-privilege-roles.sql) for the reference SQL script.
