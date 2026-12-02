# Security Model

TenantForge is a high-value component because it can execute DDL across many tenant databases. Treat it as privileged infrastructure.

## Identity and authorization

Use OIDC/JWT for human users and workload identity or scoped API credentials for CI.

| Role | Permissions |
|---|---|
| Viewer | Read runs, targets, and drift |
| Operator | Pause, resume, retry, quarantine |
| Approver | Approve canary/Contract plans and blocking drift waivers |
| Publisher | Publish plans from trusted CI |
| Admin | Manage hosts, tenants, and roles |

Separation of duties:
- A publisher cannot approve their own Contract plan.
- A requester cannot approve their own blocking drift waiver.

## Secrets and network

- Store secret references in the control plane, not credentials.
- Resolve credentials at execution time through `ISecretProvider`.
- Keep resolved secrets in memory only; never log or persist them.
- Prefer short-lived dynamic credentials.
- Restrict control-plane egress to known tenant PostgreSQL hosts.
- Use a separate operations role for orphan backend termination where possible.

## Database privileges

Use dedicated tenant migration roles with DDL permissions scoped to the tenant schema/database. Do not use superuser credentials for routine execution. Keep control-plane roles separated by API, worker, publisher, and operator responsibilities.

## Plan integrity

- Publish only from authenticated CI identity.
- Canonicalize and checksum the entire manifest, including step types, SQL, timeouts, and flags.
- Record source commit/PR and publisher identity.
- Make published plans immutable using database permissions and a trigger as defense in depth.
- Recompute checksum at worker claim time.
- Require approval for Contract plans and unsafe raw SQL.

## Error and telemetry sanitization

PostgreSQL `DETAIL` may include row values such as emails. Persist only SQLSTATE, safe object identifiers, and normalized message templates. Raw diagnostic logs, if enabled, must be opt-in, access-controlled, and short-retention.

Never put tenant IDs in metric labels. Use trace attributes/log fields with appropriate access controls and retention.

## API controls

- Idempotency keys for mutating commands.
- ETags / `If-Match` for concurrent run and target updates.
- Rate limits and manifest size limits.
- Strict input validation and identifier quoting.
- Append-only audit event in the same transaction as every operator mutation.

If webhooks are introduced: HTTPS only, HMAC-SHA256 signature plus timestamp, replay protection, destination allowlist, and SSRF protections including private/link-local IP blocking and DNS rebinding defense.

## Required security tests

- Hostile tenant slug/schema identifier.
- PII-bearing PostgreSQL error sanitization across DB/API/logs/events.
- Unique canary secret scanned across all output surfaces.
- Published manifest tampering rejected at claim.
- RBAC and four-eyes self-approval attempts rejected.
- Private IP / non-HTTPS webhook target rejected if webhook delivery exists.
