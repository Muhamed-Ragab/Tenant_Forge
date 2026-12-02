# Architecture Decision Records

Keep each ADR short: **Context → Options → Decision → Consequences → Revisit trigger**. Create/update the ADR when implementing the relevant architectural slice.

| ADR | Decision |
|---|---|
| ADR-000 | Build vs adopt and product positioning |
| ADR-001 | Modular monolith and AstraFlow boundary |
| ADR-002 | PostgreSQL leases, SKIP LOCKED, and fencing |
| ADR-003 | Lock timeout and transactional/non-transactional execution |
| ADR-004 | Tenant history as source of truth |
| ADR-005 | Drift layers and reference schema |
| ADR-006 | Forward-only recovery and Contract gating |
| ADR-007 | Circuit breaker and adaptive throttling |
| ADR-008 | Typed steps and plan linter |
| ADR-009 | At-least-once outbox and idempotent consumers |
| ADR-010 | Security, RBAC, secrets, and error sanitization |
| ADR-011 | Isolation modes and connection management |

## ADR template

```markdown
# ADR-NNN: Title

- Status: Proposed | Accepted | Superseded
- Date:
- Owners:

## Context
What problem or constraint requires a decision?

## Options
What realistic alternatives were considered?

## Decision
What is selected, and why?

## Consequences
Benefits, costs, risks, and migration implications.

## Revisit trigger
What measurable change would justify reconsidering this?
```

Do not mark an ADR Accepted until the decision is reflected in code, tests, or an explicit implementation plan.
