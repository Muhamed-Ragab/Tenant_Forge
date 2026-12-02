# ADR-001: Modular Monolith Boundaries and AstraFlow Verification

- Status: Accepted
- Date: 2026-12-02
- Owners: TenantForge Maintainers

## Context

TenantForge requires strict architectural isolation between pure domain state machines, application ports, control-plane persistence, tenant-side PostgreSQL execution, and hosting boundaries (`Api`, `Worker`, `Cli`). Prior planning documents also referenced `AstraFlow` packages (`AstraFlow`, `AstraFlow.Security`, `AstraFlow.Assertions`) as unverified dependencies requiring NuGet metadata verification before pinning.

## NuGet Verification Findings

Verified against `https://api.nuget.org/v3/index.json` on `2026-12-02`:

| Package ID | Latest Stable | Target Frameworks | Notes |
|---|---|---|---|
| `AstraFlow` | `2.4.7` | `net10.0`, `net8.0`, `net9.0`, `netstandard2.0` | Meta-package for `AstraFlow.Mediator` + `AstraFlow.Mapper` |
| `AstraFlow.Contracts` | `2.4.7` | `net10.0`, `net8.0`, `net9.0`, `netstandard2.0` | Mediator/request/notification contracts |
| `AstraFlow.Mediator` | `2.4.7` | `net10.0`, `net8.0`, `net9.0`, `netstandard2.0` | Explicit mediator dispatch and pipeline behaviors |
| `AstraFlow.Mapper` | `2.4.7` | `net10.0`, `net8.0`, `net9.0`, `netstandard2.0` | Explicit object mapping catalogs |
| `AstraFlow.Security` | `2.4.7` | `net10.0`, `net8.0`, `net9.0`, `netstandard2.0` | DTO governance and redaction policy primitives (zero dependencies) |
| `AstraFlow.Assertions` | `2.4.7` | `net10.0`, `net8.0`, `net9.0`, `netstandard2.0` | Framework-neutral test assertion library (zero dependencies) |

## Options

1. **Adopt AstraFlow across all layers** — use `AstraFlow.Mediator` in both API and Worker, and `AstraFlow.Security` directly in Domain/Application.
2. **Boundary-only AstraFlow + owned core abstractions (Selected)** — keep `TenantForge.Domain` and `TenantForge.Application` free of third-party framework dependencies, define owned ports (such as `ISecretRedactor`), keep `TenantForge.Worker` hot paths direct, and allow `AstraFlow` only at the `TenantForge.Api` boundary if needed.

## Decision

We adopt **Option 2**:

1. `TenantForge.Domain` has **zero** dependencies on `AstraFlow`, `EntityFrameworkCore`, or `Npgsql`, enforced by `DependencyBoundaryTests` and `BannedApiAnalyzers`.
2. `TenantForge.Application` defines owned abstractions (`ISecretRedactor`, `ITenantExecutor`, etc.) without taking a hard dependency on `AstraFlow.Security`.
3. `TenantForge.Worker` executes claim, heartbeat, reclaim, and tenant DDL loops directly without mediator indirection on lease-sensitive hot paths.
4. `TenantForge.Tests` uses standard `xunit` (`2.9.3`), `FsCheck.Xunit` (`3.6.0`), `Testcontainers.PostgreSql` (`4.17.0`), and `Microsoft.Extensions.TimeProvider.Testing` (`10.1.0`), avoiding unnecessary test assertion dependencies.
5. `AstraFlow` (`2.4.7`) is verified `.NET 10`-compatible and may be introduced strictly at `TenantForge.Api` if endpoint mediator/mapping ergonomics warrant it.

## Consequences

- Zero vendor lock-in in core domain and execution layers.
- Worker hot paths remain transparent, debuggable, and free of reflection/mediator overhead.
- All packages are centrally managed via `Directory.Packages.props` with deterministic NuGet lock files (`packages.lock.json`).

## Revisit trigger

Revisit if `TenantForge.Api` grows complex cross-cutting endpoint pipelines that benefit from `AstraFlow.Mediator`/`AstraFlow.Security` adoption at the API boundary, or if an AstraFlow major release introduces breaking changes.
