# Migration Plan Manifest

## Design goals

Plans are immutable, versioned, canonical-checksummed definitions. Typed steps are preferred because they enable automatic preconditions, safety linting, and idempotency rules. Raw SQL is supported only as an explicitly acknowledged escape hatch.

## Conceptual shape

```json
{
  "steps": [
    {
      "key": "001-add-status",
      "type": "AddColumn",
      "transactional": true,
      "table": "{{schema}}.orders",
      "column": "status_v2",
      "sqlType": "text",
      "nullable": true
    },
    {
      "key": "002-create-index",
      "type": "AddIndexConcurrently",
      "transactional": false,
      "sql": "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_orders_status_v2 ON {{schema}}.orders (status_v2)"
    }
  ]
}
```

This is an illustrative shape, not a guarantee that these exact DTOs or validators exist in the repository.

## Initial typed step candidates

- `AddColumn`
- `AddIndexConcurrently`
- `AddConstraintNotValid`
- `ValidateConstraint`
- `SetNotNull`
- `Backfill`
- `DropColumn` / `DropTable` for Contract phase only
- `RawSql` with mandatory acknowledgement and review

Every step has a stable unique key and explicit transactionality. Manifest order is execution order.

## Linter rules

Flag or reject:
- `CREATE INDEX` without `CONCURRENTLY` on an existing table.
- Volatile defaults added to existing large tables.
- Type changes likely to rewrite a table.
- `SET NOT NULL` without a validated `CHECK` where supported.
- Foreign key/check constraints without `NOT VALID` where appropriate.
- Rename operations that break old application versions.
- Destructive drops outside Contract.
- `LOCK TABLE`, `VACUUM FULL`, or `CLUSTER` without explicit approval.
- Non-transactional steps without idempotency and state checks.
- Inconsistent table lock ordering across steps.

Unknown SQL should be treated conservatively as raw/unsafe. Use a maintained PostgreSQL parser binding if a viable .NET option is verified; otherwise combine typed operations with conservative checks.

## Template and checksum safety

Render `{{schema}}` only through PostgreSQL identifier quoting APIs. Never interpolate schema names directly. Checksum the canonical manifest, not only raw SQL. Record a hash of rendered tenant-specific statements in execution history where applicable.

## Dry-run

A dry run performs read-only L0/L1 checks and lock heuristics for all targets, then reports expected blockers, lock-risk classification, and estimated duration. Estimates must be labeled as estimates and must not claim a lock inspection guarantees future lock availability.
