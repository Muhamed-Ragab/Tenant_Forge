namespace TenantForge.Application.Abstractions;

public sealed record TenantHistoryRecord(
    long PlanSequence,
    string StepKey,
    string PlanVersion,
    string PlanChecksum,
    Guid RunId,
    Guid AttemptId,
    long LeaseEpoch);

/// <summary>
/// Reads authoritative tenant-side <c>__tenantforge_history</c> rows for crash reconciliation (Invariant I1).
/// </summary>
public interface ITenantHistoryReader
{
    Task<TenantHistoryRecord?> FindAppliedAsync(
        string connectionString,
        string? schemaName,
        long planSequence,
        Guid attemptId,
        CancellationToken cancellationToken = default);
}
