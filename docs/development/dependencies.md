# Dependency Verification Policy

## AstraFlow is not yet a verified assumption

The implementation plan flags uncertainty in the earlier package/version references. Before adding AstraFlow dependencies:

1. Query NuGet for every exact package ID.
2. Confirm latest stable version, target frameworks, transitive dependencies, and API surface.
3. Confirm whether `AstraFlow.Security` and `AstraFlow.Assertions` actually exist.
4. Pin only verified packages in `Directory.Packages.props`.
5. Record the verification date and source in the dependency decision/ADR.
6. Keep replaceable abstractions around mediator and mapper usage.

If a package does not exist, do not create a fictional reference. Use an owned `ISecretRedactor` and existing verified testing/assertion libraries as appropriate.

## General dependency rules

- Central Package Management.
- Lock package versions and commit the lock file where supported.
- Prefer maintained packages with compatible .NET target frameworks.
- Review licenses, advisories, release cadence, and transitive dependencies.
- Avoid adding a dependency for functionality already supplied by .NET or Npgsql.
- Do not upgrade framework/database major versions without CI matrix coverage.

## Baseline stack to verify against the actual repository

- .NET 10 / ASP.NET Core
- EF Core and Npgsql
- PostgreSQL 16+
- xUnit
- Testcontainers for .NET
- Toxiproxy integration
- FsCheck
- OpenTelemetry

Do not infer exact package versions from this document.
