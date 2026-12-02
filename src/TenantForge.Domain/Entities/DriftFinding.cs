using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

public sealed class DriftFinding
{
    private DriftFinding() { }

    public DriftFinding(
        DriftFindingId id,
        TenantId tenantId,
        DriftLayer layer,
        string findingType,
        DriftSeverity severity,
        string objectReference,
        string detailsJson,
        DateTimeOffset detectedAt,
        RunId? migrationRunId = null,
        TargetId? targetId = null)
    {
        if (string.IsNullOrWhiteSpace(findingType))
        {
            throw new DomainInvariantException("FindingType is required.");
        }

        if (string.IsNullOrWhiteSpace(objectReference))
        {
            throw new DomainInvariantException("ObjectReference is required.");
        }

        if (string.IsNullOrWhiteSpace(detailsJson))
        {
            throw new DomainInvariantException("DetailsJson is required.");
        }

        Id = id;
        TenantId = tenantId;
        MigrationRunId = migrationRunId;
        TargetId = targetId;
        Layer = layer;
        FindingType = findingType.Trim();
        Severity = severity;
        ObjectReference = objectReference.Trim();
        DetailsJson = detailsJson;
        ResolutionStatus = DriftResolutionStatus.Open;
        DetectedAt = detectedAt;
    }

    public DriftFindingId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public RunId? MigrationRunId { get; private set; }
    public TargetId? TargetId { get; private set; }
    public DriftLayer Layer { get; private set; }
    public string FindingType { get; private set; } = null!;
    public DriftSeverity Severity { get; private set; }
    public string ObjectReference { get; private set; } = null!;
    public string DetailsJson { get; private set; } = null!;
    public DriftResolutionStatus ResolutionStatus { get; private set; }
    public string? WaiverReason { get; private set; }
    public string? WaivedBy { get; private set; }
    public string? WaiverApprovedBy { get; private set; }
    public DateTimeOffset? WaiverExpiresAt { get; private set; }
    public DateTimeOffset DetectedAt { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public void Waive(
        string reason,
        string waivedBy,
        DateTimeOffset expiresAt,
        DateTimeOffset now,
        string? approvedBy = null)
    {
        if (ResolutionStatus != DriftResolutionStatus.Open)
        {
            throw new DomainInvariantException($"Cannot waive drift finding in status {ResolutionStatus}.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainInvariantException("WaiverReason is required.");
        }

        if (string.IsNullOrWhiteSpace(waivedBy))
        {
            throw new DomainInvariantException("WaivedBy is required.");
        }

        if (expiresAt <= now)
        {
            throw new DomainInvariantException("WaiverExpiresAt must be in the future.");
        }

        var normalizedRequester = waivedBy.Trim();
        if (Severity == DriftSeverity.Blocking)
        {
            if (string.IsNullOrWhiteSpace(approvedBy))
            {
                throw new DomainInvariantException("WaiverApprovedBy is required for Blocking drift findings.");
            }

            if (string.Equals(approvedBy.Trim(), normalizedRequester, StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainInvariantException(
                    "Four-eyes separation of duties violated: requester cannot approve their own blocking drift waiver.");
            }

            WaiverApprovedBy = approvedBy.Trim();
        }

        ResolutionStatus = DriftResolutionStatus.Waived;
        WaiverReason = reason.Trim();
        WaivedBy = normalizedRequester;
        WaiverExpiresAt = expiresAt;
    }

    public void ExpireWaiverIfDue(DateTimeOffset now)
    {
        if (ResolutionStatus == DriftResolutionStatus.Waived &&
            WaiverExpiresAt.HasValue &&
            now >= WaiverExpiresAt.Value)
        {
            ResolutionStatus = DriftResolutionStatus.Expired;
        }
    }

    public void Resolve(DateTimeOffset now)
    {
        if (ResolutionStatus == DriftResolutionStatus.Resolved)
        {
            return;
        }

        ResolutionStatus = DriftResolutionStatus.Resolved;
        ResolvedAt = now;
    }
}
