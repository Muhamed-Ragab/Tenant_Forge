using TenantForge.Contracts.Plans;

namespace TenantForge.Contracts.Operations;

public sealed record PublishPlanRequest(
    string Version,
    long Sequence,
    PlanManifestDto Manifest,
    string? SourceProvenanceJson = null,
    bool RequiresApproval = false);

public sealed record PublishPlanResponse(
    Guid PlanId,
    string Version,
    long Sequence,
    string Checksum,
    bool RequiresApproval);

public sealed record CreateRunRequest(
    Guid PlanId,
    int MaxParallelism = 5,
    bool IncludeNewTenants = false,
    IReadOnlyList<Guid>? TenantIds = null);

public sealed record RunStatusDto(
    Guid RunId,
    Guid PlanId,
    string Status,
    long RowVersion,
    int MaxParallelism,
    string? PauseReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int TotalTargets,
    int SucceededTargets,
    int FailedTargets,
    int BlockedByDriftTargets,
    int QuarantinedTargets);

public sealed record ReasonRequest(string Reason);

public sealed record HostDto(
    string HostKey,
    int MaxConcurrentMigrations,
    int ConnectionBudget,
    bool Paused,
    string? PauseReason);

public sealed record DriftFindingDto(
    Guid Id,
    Guid TenantId,
    string Layer,
    string Severity,
    string ObjectReference,
    string ResolutionStatus,
    DateTimeOffset? WaiverExpiresAt);

public sealed record WaiveDriftRequest(
    string Reason,
    DateTimeOffset ExpiresAt,
    string? ApprovedBy);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages)
{
    public static PagedResult<T> Create(IReadOnlyList<T> items, int page, int pageSize, int totalCount)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)normalizedPageSize);
        return new PagedResult<T>(items, normalizedPage, normalizedPageSize, totalCount, totalPages);
    }
}

public sealed record DriftScanResultDto(
    int TenantsScanned,
    int NewFindingsCount,
    int FailedTenantsCount);

public sealed record KillSwitchDto(
    bool Active,
    string? Reason,
    string? UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record SetKillSwitchRequest(bool Active, string Reason);

public sealed record PlanSummaryDto(
    Guid PlanId,
    string Version,
    long Sequence,
    long? RequiresSequence,
    string Checksum,
    string Phase,
    bool RequiresApproval,
    bool IsApproved,
    string PublishedBy,
    DateTimeOffset PublishedAt,
    bool LintPassed,
    string EstimatedLockRisk);

public sealed record RunTargetDto(
    Guid TargetId,
    Guid TenantId,
    string TenantSlug,
    string HostKey,
    int Ring,
    int BatchNumber,
    string Status,
    int AttemptCount,
    string? LeaseOwner,
    long LeaseEpoch,
    string? LastErrorClass,
    string? LastSqlState,
    string? SanitizedErrorMessage,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset UpdatedAt);

public sealed record TenantSummaryDto(
    Guid TenantId,
    string Slug,
    string Tier,
    string IsolationMode,
    string Status,
    string HostKey,
    string? SchemaName,
    long? LastAppliedSequence,
    DateTimeOffset UpdatedAt);

public sealed record AuditEventDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    string ActorId,
    string ActorRole,
    string Action,
    string SubjectType,
    string SubjectId,
    string CorrelationId,
    string? Reason);

public sealed record RegisterHostRequest(
    string HostKey,
    int MaxConcurrentMigrations = 4,
    int ConnectionBudget = 20,
    long? ReplicaLagThresholdMs = null);

public sealed record RegisterTenantRequest(
    string Slug,
    string Tier,
    string IsolationMode,
    string HostKey,
    string ConnectionRef,
    string? SchemaName = null,
    long? EstimatedSizeBytes = null);

public sealed record CheckTenantConnectionRequest(
    string ConnectionRef,
    string IsolationMode,
    string? SchemaName = null);

public sealed record CheckTenantConnectionResponse(
    bool Reachable,
    long? LatencyMs,
    string? ServerVersion,
    bool? SchemaExists,
    string? SanitizedError);

public sealed record PlanDetailDto(
    Guid PlanId,
    string Version,
    long Sequence,
    long? RequiresSequence,
    string Checksum,
    string Phase,
    bool RequiresApproval,
    bool IsApproved,
    string PublishedBy,
    DateTimeOffset PublishedAt,
    bool LintPassed,
    string EstimatedLockRisk,
    PlanManifestDto Manifest,
    PlanLintResponse? LintReport);
