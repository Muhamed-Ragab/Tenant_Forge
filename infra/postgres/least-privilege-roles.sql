-- Least-privilege PostgreSQL role definitions for TenantForge (Invariants I6, I7)
-- Replace placeholder passwords via secret manager / Vault in non-local environments.

-- 1. Control-plane API role (no tenant DB access; cannot UPDATE/DELETE migration_plans or audit_events)
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tf_control_api') THEN
        CREATE ROLE tf_control_api LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tf_control_worker') THEN
        CREATE ROLE tf_control_worker LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tf_tenant_ddl') THEN
        CREATE ROLE tf_tenant_ddl LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tf_tenant_ops') THEN
        CREATE ROLE tf_tenant_ops LOGIN NOINHERIT NOSUPERUSER NOCREATEDB NOCREATEROLE;
    END IF;
END
$$;

-- Control-plane immutability guarantees (applied on control-plane DB):
-- REVOKE UPDATE, DELETE ON migration_plans, plan_approvals, audit_events FROM tf_control_api, tf_control_worker;
-- GRANT SELECT, INSERT ON migration_plans, plan_approvals, audit_events TO tf_control_api;

-- Tenant-side least-privilege grants (applied per tenant schema):
-- GRANT USAGE, CREATE ON SCHEMA tenant_schema TO tf_tenant_ddl;
-- GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA tenant_schema TO tf_tenant_ddl;
-- Operations role for orphan backend termination only (no tenant table SELECT/DML):
-- GRANT pg_signal_backend TO tf_tenant_ops;
