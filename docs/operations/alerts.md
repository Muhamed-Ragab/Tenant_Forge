# Operational Alerts & SLOs

All alert rules reference [runbook.md](runbook.md) for triage and recovery commands. Per Invariant `I7`, metric labels strictly exclude `tenant_id`, `slug`, and `schema_name`.

| Alert | Metric / Signal | Threshold | Severity | Runbook Action |
|---|---|---|---|---|
| **Fenced Write Detected** | `tenantforge.fenced_writes.zero_rows > 0` | Any occurrence | Warning / Page if sustained | Inspect worker lease TTL vs GC/network pauses; verify `LeaseReclaimerWorker` |
| **Circuit Breaker Tripped** | `tenantforge.breaker.trips > 0` | Any occurrence | Page | Inspect `GET /api/v1/runs/{id}` and failed targets; remediate before resuming |
| **Host Resource Exhaustion** | `tenantforge.errors.by_class{class="Resource"}` | Any occurrence (`53100`/`53200`) | Page | Host auto-paused; check disk/RAM on `db_hosts` before `host resume` |
| **Sustained Lock Contention** | `tenantforge.errors.by_class{class="Transient",sqlstate="55P03"}` | > 10/min for 5m | Warning | Check long-running app queries holding `ACCESS SHARE` locks |
| **Reclaimer Backlog** | `tenantforge.reclaims.total` | > 5/min for 5m | Warning | Check worker crashes, OOMs, or control-plane DB connectivity |
