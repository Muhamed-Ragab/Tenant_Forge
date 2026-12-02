# ADR-005: SQLSTATE Classification & Circuit Breaker Separation

- **Status:** Accepted
- **Date:** 2026-12-02
- **Invariant:** `I5`

## Decision
`PostgresSqlStateClassifier` classifies `55P03`, `40P01`, `40001`, `57014`, `08xxx`, `57P01`–`57P03`, `53300` as `Transient`; `53100`/`53200` as `Resource` (pausing `db_hosts`); `42501`/`28xxx`/`3D000`/`3F000` as `Config`; and `42xxx`/`23xxx`/`22xxx`/unknown as `Deterministic`. `CircuitBreakerEvaluator` evaluates deterministic/config failures and repeated signatures separately from transient lock contention.
