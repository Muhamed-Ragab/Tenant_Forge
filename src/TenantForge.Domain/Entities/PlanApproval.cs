using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

public sealed class PlanApproval
{
    private PlanApproval()
    {
    }

    private PlanApproval(PlanId planId, string approvedBy, DateTimeOffset approvedAt)
    {
        PlanId = planId;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
    }

    public PlanId PlanId { get; private set; }
    public string ApprovedBy { get; private set; } = null!;
    public DateTimeOffset ApprovedAt { get; private set; }

    public static PlanApproval Create(MigrationPlan plan, string approver, DateTimeOffset approvedAt)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (string.IsNullOrWhiteSpace(approver))
        {
            throw new DomainInvariantException("Approver identity is required.");
        }

        var normalizedApprover = approver.Trim();
        if (string.Equals(normalizedApprover, plan.PublishedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainInvariantException(
                "Four-eyes separation of duties violated: publisher cannot approve their own plan.");
        }

        return new PlanApproval(plan.Id, normalizedApprover, approvedAt);
    }
}
