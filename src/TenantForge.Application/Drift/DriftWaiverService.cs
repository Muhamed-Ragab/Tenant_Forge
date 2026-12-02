using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;

namespace TenantForge.Application.Drift;

/// <summary>
/// Evaluates active vs expired drift waivers and enforces four-eyes approval via <see cref="DriftFinding.Waive"/>.
/// </summary>
public sealed class DriftWaiverService(TimeProvider timeProvider)
{
    public bool IsBlockingAt(DriftFinding finding, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(finding);

        if (finding.Severity != DriftSeverity.Blocking)
        {
            return false;
        }

        var now = at ?? timeProvider.GetUtcNow();
        return finding.ResolutionStatus switch
        {
            DriftResolutionStatus.Open => true,
            DriftResolutionStatus.Expired => true,
            DriftResolutionStatus.Waived => finding.WaiverExpiresAt is null || finding.WaiverExpiresAt.Value <= now,
            DriftResolutionStatus.Resolved => false,
            _ => true
        };
    }

    public void GrantWaiver(
        DriftFinding finding,
        string waivedBy,
        string waiverReason,
        DateTimeOffset expiresAt,
        string? approvedBy)
    {
        ArgumentNullException.ThrowIfNull(finding);
        finding.Waive(waiverReason, waivedBy, expiresAt, timeProvider.GetUtcNow(), approvedBy);
    }
}
