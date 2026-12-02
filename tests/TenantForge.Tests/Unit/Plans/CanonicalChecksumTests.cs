using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;

namespace TenantForge.Tests.Unit.Plans;

public sealed class CanonicalChecksumTests
{
    [Fact]
    public void Compute_IsDeterministicForIdenticalManifests()
    {
        var m1 = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            RequiresSequence: null,
            Steps:
            [
                new AddColumnStep("001-add-col", "{{schema}}.orders", "status_v2", "text", Nullable: true),
                new AddIndexConcurrentlyStep(
                    "002-add-idx",
                    "{{schema}}.orders",
                    "ix_orders_status_v2",
                    "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_orders_status_v2 ON {{schema}}.orders (status_v2)")
            ],
            LockTimeoutMs: 2000,
            StatementTimeoutMs: 30000);

        var m2 = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Expand,
            RequiresSequence: null,
            Steps:
            [
                new AddColumnStep("001-add-col", "{{schema}}.orders", "status_v2", "text", Nullable: true),
                new AddIndexConcurrentlyStep(
                    "002-add-idx",
                    "{{schema}}.orders",
                    "ix_orders_status_v2",
                    "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_orders_status_v2 ON {{schema}}.orders (status_v2)")
            ],
            LockTimeoutMs: 2000,
            StatementTimeoutMs: 30000);

        var c1 = PlanChecksumCalculator.Compute(m1);
        var c2 = PlanChecksumCalculator.Compute(m2);

        Assert.Equal(c1, c2);
        Assert.Equal(64, c1.Value.Length);
    }

    [Fact]
    public void Compute_ChangesWhenTimeoutsFlagsOrStepOrderChange()
    {
        var stepA = new AddColumnStep("001", "{{schema}}.orders", "a", "text", Nullable: true);
        var stepB = new AddColumnStep("002", "{{schema}}.orders", "b", "text", Nullable: true);

        var baseline = new PlanManifestDto("1.0.0", PlanPhaseDto.Expand, null, [stepA, stepB], LockTimeoutMs: 2000);
        var differentTimeout = baseline with { LockTimeoutMs = 5000 };
        var reordered = baseline with { Steps = [stepB, stepA] };
        var differentFlag = baseline with
        {
            Steps = [stepA with { Idempotent = false }, stepB]
        };

        var cBase = PlanChecksumCalculator.Compute(baseline);
        Assert.NotEqual(cBase, PlanChecksumCalculator.Compute(differentTimeout));
        Assert.NotEqual(cBase, PlanChecksumCalculator.Compute(reordered));
        Assert.NotEqual(cBase, PlanChecksumCalculator.Compute(differentFlag));
    }
}
