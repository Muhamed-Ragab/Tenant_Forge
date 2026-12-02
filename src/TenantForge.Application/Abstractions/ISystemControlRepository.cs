namespace TenantForge.Application.Abstractions;

public sealed record KillSwitchStatus(
    bool Active,
    string? Reason,
    string? UpdatedBy,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Persists and queries the global emergency kill switch state checked by worker claims and operators.
/// </summary>
public interface ISystemControlRepository
{
    Task<KillSwitchStatus> GetKillSwitchAsync(CancellationToken cancellationToken = default);
    Task SetKillSwitchAsync(bool active, string reason, string updatedBy, CancellationToken cancellationToken = default);
}
