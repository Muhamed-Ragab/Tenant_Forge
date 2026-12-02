namespace TenantForge.Application.Abstractions;

public sealed record LockBlockerInfo(
    int BlockingPid,
    string? LockMode,
    string? RelationName,
    TimeSpan WaitDuration);

/// <summary>
/// Advisory-only PostgreSQL lock-blocker inspector. <c>lock_timeout</c> remains the actual stall bound.
/// </summary>
public interface ILockInspector
{
    Task<IReadOnlyList<LockBlockerInfo>> InspectBlockingLocksAsync(
        string connectionString,
        string? schemaName,
        CancellationToken cancellationToken = default);
}
