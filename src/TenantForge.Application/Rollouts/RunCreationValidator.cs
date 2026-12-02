using TenantForge.Application.Abstractions;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;

namespace TenantForge.Application.Rollouts;

public sealed record RunLaunchValidationResult(bool IsValid, string? ErrorMessage = null);

/// <summary>
/// Validates prerequisite sequence satisfaction, plan approval, and legacy application version
/// retirement before launching a rollout (Invariants I6, I8).
/// </summary>
public sealed class RunCreationValidator(IAppVersionAssertion appVersionAssertion)
{
    public async Task<RunLaunchValidationResult> ValidateAsync(
        MigrationPlan plan,
        bool hasPlanApproval,
        bool lintPassed,
        IReadOnlyList<Tenant> inScopeTenants,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(inScopeTenants);

        if (!lintPassed)
        {
            return new RunLaunchValidationResult(false, "Plan lint did not pass.");
        }

        if (plan.RequiresApproval && !hasPlanApproval)
        {
            return new RunLaunchValidationResult(false, $"Plan '{plan.Version}' requires independent four-eyes approval before launch.");
        }

        if (inScopeTenants.Count == 0)
        {
            return new RunLaunchValidationResult(false, "At least one in-scope tenant is required.");
        }

        if (plan.RequiresSequence is not null)
        {
            var unready = inScopeTenants
                .Where(t => t.LastAppliedSequence is null || t.LastAppliedSequence.Value.Value < plan.RequiresSequence.Value.Value)
                .Select(t => t.Slug.Value)
                .ToList();

            if (unready.Count > 0)
            {
                return new RunLaunchValidationResult(
                    false,
                    $"Prerequisite sequence {plan.RequiresSequence.Value} not satisfied for {unready.Count} tenant(s): {string.Join(", ", unready.Take(5))}.");
            }
        }

        if (plan.Phase == MigrationPhase.Contract)
        {
            var retired = await appVersionAssertion
                .AreLegacyAppVersionsRetiredAsync(plan.Version.Value, cancellationToken)
                .ConfigureAwait(false);

            if (!retired)
            {
                return new RunLaunchValidationResult(
                    false,
                    "Contract phase rollout blocked: legacy application versions are still active.");
            }
        }

        return new RunLaunchValidationResult(true);
    }
}
