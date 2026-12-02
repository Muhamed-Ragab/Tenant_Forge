using TenantForge.Application.Abstractions;
using TenantForge.Application.Rollouts;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Unit.Rollouts;

public sealed class RunCreationValidatorTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ValidateAsync_BlocksContractRollout_WhenLegacyAppVersionsActiveOrUnapproved()
    {
        var validator = new RunCreationValidator(new StubVersionAssertion(retired: false));
        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("2.0.0"),
            new PlanSequence(2),
            new CanonicalChecksum(new string('a', 64)),
            MigrationPhase.Contract,
            "{}",
            "{}",
            "{}",
            "ci",
            BaseTime,
            requiresSequence: new PlanSequence(1));

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("acme"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "ref",
            new HostKey("host-1"),
            BaseTime,
            new SchemaName("tenant_acme"));
        tenant.UpdateLastAppliedSequence(new PlanSequence(1), BaseTime);

        var unapproved = await validator.ValidateAsync(plan, hasPlanApproval: false, lintPassed: true, [tenant]);
        Assert.False(unapproved.IsValid);

        var legacyActive = await validator.ValidateAsync(plan, hasPlanApproval: true, lintPassed: true, [tenant]);
        Assert.False(legacyActive.IsValid);
        Assert.Contains("legacy", legacyActive.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        var okValidator = new RunCreationValidator(new StubVersionAssertion(retired: true));
        var valid = await okValidator.ValidateAsync(plan, hasPlanApproval: true, lintPassed: true, [tenant]);
        Assert.True(valid.IsValid);
    }

    private sealed class StubVersionAssertion(bool retired) : IAppVersionAssertion
    {
        public Task<bool> AreLegacyAppVersionsRetiredAsync(string planVersion, CancellationToken cancellationToken = default)
            => Task.FromResult(retired);
    }
}
