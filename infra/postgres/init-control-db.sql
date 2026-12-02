-- Control-plane PostgreSQL initialization for local development.
-- Production deployments must provision least-privilege roles externally.

CREATE EXTENSION IF NOT EXISTS pgcrypto;
