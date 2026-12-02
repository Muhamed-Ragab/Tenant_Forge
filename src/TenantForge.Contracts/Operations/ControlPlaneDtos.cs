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

public sealed record KillSwitchDto(
    bool Active,
    string? Reason,
    string? UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record SetKillSwitchRequest(bool Active, string Reason);
