using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Unit.Domain;

public sealed class MigrationRunStateMachineTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static MigrationRun CreateDraftRun(RolloutPolicy? rolloutPolicy = null) =>
        new(
            RunId.New(),
            PlanId.New(),
            "operator@tenantforge.io",
            maxParallelism: 10,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            rolloutPolicy ?? new RolloutPolicy(1, TimeSpan.FromMinutes(5), 10, true, false),
            BaseTime);

    [Fact]
    public void StartCanary_RequiresAllGuards()
    {
        var run = CreateDraftRun();

        Assert.Throws<DomainInvariantException>(() => run.StartCanary(false, true, true, false, 1, BaseTime));
        Assert.Throws<DomainInvariantException>(() => run.StartCanary(true, false, true, false, 1, BaseTime));
        Assert.Throws<DomainInvariantException>(() => run.StartCanary(true, true, false, false, 1, BaseTime));
        Assert.Throws<DomainInvariantException>(() => run.StartCanary(true, true, true, true, 1, BaseTime));
        Assert.Throws<DomainInvariantException>(() => run.StartCanary(true, true, true, false, 0, BaseTime));

        run.StartCanary(true, true, true, false, 3, BaseTime);
        Assert.Equal(MigrationRunStatus.CanaryRunning, run.Status);
        Assert.Equal(2, run.RowVersion);
    }

    [Fact]
    public void PromoteToRollingOut_EnforcesCanarySuccessSoakAndManualApproval()
    {
        var policy = new RolloutPolicy(1, TimeSpan.FromMinutes(5), 10, true, requireManualCanaryApproval: true);
        var run = CreateDraftRun(policy);
        run.StartCanary(true, true, true, false, 2, BaseTime);

        Assert.Throws<DomainInvariantException>(() => run.PromoteToRollingOut(false, BaseTime.AddMinutes(10)));

        run.StartCanarySoak(BaseTime.AddMinutes(1));
        Assert.Throws<DomainInvariantException>(() => run.PromoteToRollingOut(true, BaseTime.AddMinutes(3)));
        Assert.Throws<DomainInvariantException>(() => run.PromoteToRollingOut(true, BaseTime.AddMinutes(6)));

        run.ApproveCanary("approver@tenantforge.io", BaseTime.AddMinutes(6));
        run.PromoteToRollingOut(true, BaseTime.AddMinutes(6));

        Assert.Equal(MigrationRunStatus.RollingOut, run.Status);
    }

    [Fact]
    public void PauseAndResume_RestoresPreviousActiveStatus()
    {
        var run = CreateDraftRun();
        run.StartCanary(true, true, true, false, 2, BaseTime);

        run.Pause("Breaker tripped", BaseTime.AddMinutes(1));
        Assert.Equal(MigrationRunStatus.Paused, run.Status);

        Assert.Throws<DomainInvariantException>(() => run.Resume(gatesSatisfied: false));
        run.Resume(gatesSatisfied: true);
        Assert.Equal(MigrationRunStatus.CanaryRunning, run.Status);
    }

    [Fact]
    public void TerminalStates_RejectFurtherTransitions()
    {
        var run = CreateDraftRun();
        run.Abort(BaseTime.AddMinutes(1));

        Assert.True(run.IsTerminal);
        Assert.Throws<DomainInvariantException>(() => run.Abort(BaseTime.AddMinutes(2)));
        Assert.Throws<DomainInvariantException>(() => run.Pause("x", BaseTime.AddMinutes(2)));
    }

    [Fact]
    public void MigrationPlan_EnforcesFourEyesApprovalForContract()
    {
        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("1.0.0"),
            new PlanSequence(1),
            new CanonicalChecksum(new string('a', 64)),
            MigrationPhase.Contract,
            "{}",
            "{}",
            "{}",
            "ci-publisher",
            BaseTime);

        Assert.True(plan.RequiresApproval);
        Assert.False(plan.IsApproved);

        Assert.Throws<DomainInvariantException>(() => plan.Approve("ci-publisher", BaseTime.AddMinutes(1)));

        plan.Approve("security-approver", BaseTime.AddMinutes(2));
        Assert.True(plan.IsApproved);
    }
}
