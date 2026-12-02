using Microsoft.Extensions.Time.Testing;
using TenantForge.Application.Drift;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Unit.Drift;

public sealed class DriftWaiverServiceTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GrantWaiver_EnforcesFourEyes_AndReblocksAfterExpiry()
    {
        var time = new FakeTimeProvider(BaseTime);
        var service = new DriftWaiverService(time);

        var finding = new DriftFinding(
            DriftFindingId.New(),
            TenantId.New(),
            DriftLayer.L2,
            "MissingColumn",
            DriftSeverity.Blocking,
            "orders.status_v2",
            "{}",
            BaseTime);

        Assert.True(service.IsBlockingAt(finding));

        // Self-approval must fail four-eyes check.
        Assert.Throws<DomainInvariantException>(() =>
            service.GrantWaiver(finding, "alice", "hotfix", BaseTime.AddHours(2), "alice"));

        // Independent approver succeeds.
        service.GrantWaiver(finding, "alice", "hotfix", BaseTime.AddHours(2), "bob");
        Assert.False(service.IsBlockingAt(finding));

        // Past expiry: automatically treated as blocking again.
        time.Advance(TimeSpan.FromHours(2));
        Assert.True(service.IsBlockingAt(finding));
    }
}
