namespace TenantForge.Application.Abstractions;

/// <summary>
/// Result of a bounded, read-only database connectivity probe for a tenant <c>connection_ref</c>.
/// </summary>
public sealed record TenantConnectionCheckResult(
    bool Reachable,
    long? LatencyMs,
    string? ServerVersion,
    bool? SchemaExists,
    string? SanitizedError);

/// <summary>
/// Probes PostgreSQL connectivity for a tenant secret reference without persisting credentials (Invariant I7).
/// </summary>
public interface ITenantConnectionProbe
{
    Task<TenantConnectionCheckResult> CheckAsync(
        string connectionRef,
        string isolationMode,
        string? schemaName,
        CancellationToken cancellationToken = default);
}
