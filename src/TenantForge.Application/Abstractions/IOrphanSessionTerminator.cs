namespace TenantForge.Application.Abstractions;

/// <summary>
/// Terminates orphaned tenant PostgreSQL sessions left by expired worker leases and waits for backend exit
/// before history reconciliation (Invariants I1, I2, I3).
/// </summary>
public interface IOrphanSessionTerminator
{
    Task<int> TerminateByAttemptAsync(
        string connectionString,
        Guid attemptId,
        CancellationToken cancellationToken = default);
}
