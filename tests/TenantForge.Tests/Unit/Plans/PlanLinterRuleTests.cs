using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;
using TenantForge.Postgres.Linting;

namespace TenantForge.Tests.Unit.Plans;

public sealed class PlanLinterRuleTests
{
    private readonly PostgresPlanLinter _linter = new();

    [Fact]
    public void SafeExpandPlan_PassesLint()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [
                new AddColumnStep("001-col", "{{schema}}.orders", "status_v2", "text", Nullable: true),
                new AddIndexConcurrentlyStep(
                    "002-idx",
                    "{{schema}}.orders",
                    "ix_orders_status_v2",
                    "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_orders_status_v2 ON {{schema}}.orders (status_v2)")
            ]);

        var report = _linter.Lint(manifest);

        Assert.True(report.Passed);
        Assert.Empty(report.Findings);
    }

    [Fact]
    public void FlagsNonConcurrentIndexAndTransactionalIndex()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [
                new AddIndexConcurrentlyStep(
                    "001-bad-idx",
                    "{{schema}}.orders",
                    "ix_bad",
                    "CREATE INDEX ix_bad ON {{schema}}.orders (status_v2)",
                    Transactional: true)
            ]);

        var report = _linter.Lint(manifest);

        Assert.False(report.Passed);
        Assert.Contains(report.Findings, f => f.RuleId == "TF001");
        Assert.Contains(report.Findings, f => f.RuleId == "TF009");
    }

    [Fact]
    public void FlagsVolatileDefaultAndSetNotNullWithoutCheck()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [
                new AddColumnStep("001-volatile", "{{schema}}.orders", "created_at", "timestamptz", Nullable: false, DefaultExpression: "now()"),
                new SetNotNullStep("002-not-null", "{{schema}}.orders", "status_v2", HasValidatedCheckConstraint: false)
            ]);

        var report = _linter.Lint(manifest);

        Assert.False(report.Passed);
        Assert.Contains(report.Findings, f => f.RuleId == "TF002");
        Assert.Contains(report.Findings, f => f.RuleId == "TF004");
    }

    [Fact]
    public void FlagsDropOutsideContract_AndAllowsDropInContract()
    {
        var expandDrop = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [new DropColumnStep("001-drop", "{{schema}}.orders", "legacy_col")]);

        var expandReport = _linter.Lint(expandDrop);
        Assert.False(expandReport.Passed);
        Assert.Contains(expandReport.Findings, f => f.RuleId == "TF007");

        var contractDrop = expandDrop with { Phase = PlanPhaseDto.Contract };
        var contractReport = _linter.Lint(contractDrop);
        Assert.True(contractReport.Passed);
    }

    [Fact]
    public void FlagsRawSqlUnsafePatterns_AndRequiresAcknowledgement()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [
                new RawSqlStep(
                    "001-raw",
                    "ALTER TABLE {{schema}}.orders ALTER COLUMN total TYPE numeric(18,4); LOCK TABLE {{schema}}.orders IN ACCESS EXCLUSIVE MODE;",
                    Acknowledged: false)
            ]);

        var report = _linter.Lint(manifest);

        Assert.False(report.Passed);
        Assert.Contains(report.Findings, f => f.RuleId == "TF010");
        Assert.Contains(report.Findings, f => f.RuleId == "TF003");
        Assert.Contains(report.Findings, f => f.RuleId == "TF008");
    }

    [Fact]
    public void FlagsInconsistentTableLockOrdering()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [
                new AddColumnStep("001", "{{schema}}.orders", "c1", "text"),
                new AddColumnStep("002", "{{schema}}.invoices", "c1", "text"),
                new AddColumnStep("003", "{{schema}}.orders", "c2", "text")
            ]);

        var report = _linter.Lint(manifest);

        Assert.True(report.Passed);
        Assert.Contains(report.Findings, f => f.RuleId == "TF011" && f.Severity == LintSeverityDto.Warning);
    }

    [Fact]
    public void DryRunService_ReturnsExplicitlyLabeledEstimates()
    {
        var service = new DryRunService(_linter);
        var manifest = new PlanManifestDto(
            "1.1.0",
            PlanPhaseDto.Expand,
            RequiresSequence: 1,
            [new AddColumnStep("001", "{{schema}}.orders", "c1", "text")]);

        var estimate = service.Estimate(
            manifest,
            [
                new DryRunTargetInput(Guid.NewGuid(), "acme", TenantLastAppliedSequence: 1, HasOpenBlockingDrift: false, EstimatedSizeBytes: 50_000_000),
                new DryRunTargetInput(Guid.NewGuid(), "beta", TenantLastAppliedSequence: 0, HasOpenBlockingDrift: true, EstimatedSizeBytes: 100_000_000)
            ]);

        Assert.True(estimate.IsEstimate);
        Assert.Contains("ESTIMATE ONLY", estimate.Disclaimer, StringComparison.Ordinal);
        Assert.Equal(2, estimate.Targets.Count);
        Assert.True(estimate.Targets[0].L0HistoryOk);
        Assert.True(estimate.Targets[0].L1PreconditionsOk);
        Assert.False(estimate.Targets[1].L0HistoryOk);
        Assert.False(estimate.Targets[1].L1PreconditionsOk);
    }

    [Fact]
    public void SetNotNull_RequiresValidatedConstraintMatchingColumn()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            null,
            [
                new AddConstraintNotValidStep("001-chk", "{{schema}}.orders", "chk_other_col", "CHECK (other_col IS NOT NULL)"),
                new ValidateConstraintStep("002-val", "{{schema}}.orders", "chk_other_col"),
                new SetNotNullStep("003-nn", "{{schema}}.orders", "status_v2", HasValidatedCheckConstraint: false)
            ]);

        var report = _linter.Lint(manifest);

        Assert.False(report.Passed);
        Assert.Contains(report.Findings, f => f.RuleId == "TF004");
    }
}
