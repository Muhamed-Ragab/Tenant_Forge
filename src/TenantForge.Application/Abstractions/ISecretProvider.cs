namespace TenantForge.Application.Abstractions;

/// <summary>
/// Resolves tenant <c>connection_ref</c> identifiers into short-lived connection strings in memory
/// without persisting credentials in the control plane (Invariant I7).
/// </summary>
public interface ISecretProvider
{
    Task<string> ResolveConnectionStringAsync(string connectionRef, CancellationToken cancellationToken = default);
}
