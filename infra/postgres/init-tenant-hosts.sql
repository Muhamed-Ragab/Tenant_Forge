-- Tenant PostgreSQL host initialization for local development.
-- Creates initial sample schemas matching SchemaPerTenant topology.

CREATE SCHEMA IF NOT EXISTS tenant_alpha;
CREATE SCHEMA IF NOT EXISTS tenant_beta;
CREATE SCHEMA IF NOT EXISTS tenant_gamma;
