using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Security;

public sealed class RbacAndManifestTamperTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PlanApproval_RejectsSelfApproval_AndChecksumDetectsTampering_InvariantI6()
    {
        var manifest = new PlanManifestDto(
            "1.0.0",
            PlanPhaseDto.Contract,
            RequiresSequence: 1,
            [new DropColumnStep("001-drop", "{{schema}}.orders", "legacy_col")]);

        var canonicalJson = CanonicalManifestSerializer.Serialize(manifest);
        var publishedChecksum = PlanChecksumCalculator.Compute(manifest);

        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("1.0.0"),
            new PlanSequence(2),
            publishedChecksum,
            MigrationPhase.Contract,
            canonicalJson,
            "{}",
            "{}",
            "publisher-alice",
            BaseTime,
            requiresSequence: new PlanSequence(1));

        // Four-eyes self-approval must be rejected.
        Assert.Throws<DomainInvariantException>(() =>
            PlanApproval.Create(plan, "publisher-alice", BaseTime.AddMinutes(1)));

        // Tampered manifest must fail checksum verification at claim time.
        var tampered = manifest with
        {
            Steps = [new DropColumnStep("001-drop", "{{schema}}.orders", "different_col")]
        };
        var tamperedChecksum = PlanChecksumCalculator.Compute(tampered);
        Assert.NotEqual(publishedChecksum.Value, tamperedChecksum.Value);
    }
}
