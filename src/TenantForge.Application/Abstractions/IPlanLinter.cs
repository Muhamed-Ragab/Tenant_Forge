using TenantForge.Contracts.Plans;

namespace TenantForge.Application.Abstractions;

public sealed record PlanLintFinding(
    string RuleId,
    LintSeverityDto Severity,
    string StepKey,
    string Message);

public sealed record PlanLintReport(
    bool Passed,
    LockRiskLevelDto EstimatedLockRisk,
    IReadOnlyList<PlanLintFinding> Findings)
{
    public bool RequiresApproval => Findings.Any(f =>
        f.RuleId.Equals("TF010", StringComparison.OrdinalIgnoreCase) ||
        f.RuleId.Equals("TF008", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Evaluates a migration plan manifest against PostgreSQL safety and lock-risk rules.
/// </summary>
public interface IPlanLinter
{
    PlanLintReport Lint(PlanManifestDto manifest);
}
