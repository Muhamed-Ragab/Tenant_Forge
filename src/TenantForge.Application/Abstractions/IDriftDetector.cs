using System.Data.Common;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Enums;

namespace TenantForge.Application.Abstractions;

public sealed record DriftCheckFinding(
    DriftLayer Layer,
    DriftSeverity Severity,
    string ObjectName,
    string Summary,
    string? ExpectedJson = null,
    string? ActualJson = null);

public sealed record DriftCheckResult(
    bool HasBlockingDrift,
    IReadOnlyList<DriftCheckFinding> Findings);

/// <summary>
/// Three-layer tenant schema drift detector: L0 history head, L1 scoped <c>pg_catalog</c> preconditions
/// (including in-transaction TOCTOU checks), and L2 full-catalog canonical comparison (Invariant I1).
/// </summary>
public interface IDriftDetector
{
    Task<DriftCheckResult> CheckL0HistoryAsync(
        string connectionString,
        string? schemaName,
        long? expectedPreviousSequence,
        CancellationToken cancellationToken = default);

    Task<DriftCheckResult> CheckL1PreconditionsAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string? schemaName,
        IReadOnlyList<PlanStepDto> steps,
        CancellationToken cancellationToken = default);

    Task<DriftCheckResult> CompareL2CatalogAsync(
        string tenantConnectionString,
        string tenantSchema,
        string referenceConnectionString,
        string referenceSchema,
        CancellationToken cancellationToken = default);
}
