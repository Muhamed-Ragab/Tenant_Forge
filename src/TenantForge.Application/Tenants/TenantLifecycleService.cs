using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Application.Tenants;

/// <summary>
/// Coordinates mid-run tenant lifecycle transitions: suspension, reactivation catch-up validation,
/// and decommission boundary handling (Invariant I8).
/// </summary>
public sealed class TenantLifecycleService(TimeProvider timeProvider)
{
    public void Suspend(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        tenant.Suspend(timeProvider.GetUtcNow());
    }

    public bool CanReactivateForRun(Tenant tenant, long? runTargetSequence)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (runTargetSequence is null)
        {
            return true;
        }

        return tenant.LastAppliedSequence is not null &&
               tenant.LastAppliedSequence.Value.Value >= runTargetSequence.Value;
    }

    public void Reactivate(Tenant tenant, PlanSequence? requiredSequence = null)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        tenant.Reactivate(requiredSequence, timeProvider.GetUtcNow());
    }

    public void Decommission(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        tenant.Decommission(timeProvider.GetUtcNow());
    }

    public TenantMigrationTarget? EnrollLateTenantIfEligible(
        MigrationRun run,
        Tenant tenant,
        int defaultRing = 1,
        int defaultBatch = 0)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(tenant);

        if (!run.IncludeNewTenants || run.IsTerminal || tenant.Status != TenantStatus.Active)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        return new TenantMigrationTarget(
            TargetId.New(),
            run.Id,
            tenant.Id,
            tenant.HostKey,
            defaultRing,
            defaultBatch,
            now,
            now);
    }
}
