using TenantForge.Application.Abstractions;
using TenantForge.Contracts.Plans;

namespace TenantForge.Application.Plans;

public sealed record DryRunTargetInput(
    Guid TenantId,
    string TenantSlug,
    long? TenantLastAppliedSequence,
    bool HasOpenBlockingDrift,
    long? EstimatedSizeBytes);

/// <summary>
/// Performs read-only L0/L1 precheck estimation and lock-risk classification.
/// All outputs are strictly labeled as estimates (never guaranteeing future lock availability).
/// </summary>
public sealed class DryRunService(IPlanLinter linter)
{
    public const string EstimateDisclaimer =
        "ESTIMATE ONLY: Lock-risk classification and durations are heuristics based on plan metadata and tenant size. " +
        "They do not guarantee future lock availability; execution remains bounded by lock_timeout and statement_timeout.";

    public DryRunEstimateDto Estimate(
        PlanManifestDto manifest,
        IReadOnlyList<DryRunTargetInput> targets)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(targets);

        var checksum = PlanChecksumCalculator.Compute(manifest);
        var lintReport = linter.Lint(manifest);

        var targetEstimates = new List<DryRunTargetEstimateDto>(targets.Count);
        foreach (var target in targets)
        {
            var blockers = new List<string>();
            var l0Ok = !manifest.RequiresSequence.HasValue ||
                       (target.TenantLastAppliedSequence.HasValue &&
                        target.TenantLastAppliedSequence.Value >= manifest.RequiresSequence.Value);

            if (!l0Ok)
            {
                blockers.Add($"Missing prerequisite sequence {manifest.RequiresSequence}.");
            }

            var l1Ok = !target.HasOpenBlockingDrift;
            if (!l1Ok)
            {
                blockers.Add("Open blocking drift finding exists.");
            }

            if (!lintReport.Passed)
            {
                blockers.Add("Plan failed safety lint checks.");
            }

            var estimatedSeconds = Math.Max(
                1,
                manifest.Steps.Count * 2 + (target.EstimatedSizeBytes ?? 0) / (100 * 1024 * 1024));

            targetEstimates.Add(new DryRunTargetEstimateDto(
                target.TenantId,
                target.TenantSlug,
                l0Ok,
                l1Ok,
                lintReport.EstimatedLockRisk,
                TimeSpan.FromSeconds(estimatedSeconds),
                blockers));
        }

        return new DryRunEstimateDto(
            manifest.Version,
            checksum.Value,
            IsEstimate: true,
            EstimateDisclaimer,
            targetEstimates);
    }
}
