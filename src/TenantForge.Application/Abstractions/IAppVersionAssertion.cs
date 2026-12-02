namespace TenantForge.Application.Abstractions;

/// <summary>
/// Configurable check before launching a <c>Contract</c> phase rollout confirming no legacy
/// application version remains active (Invariant I8).
/// </summary>
public interface IAppVersionAssertion
{
    Task<bool> AreLegacyAppVersionsRetiredAsync(string planVersion, CancellationToken cancellationToken = default);
}
