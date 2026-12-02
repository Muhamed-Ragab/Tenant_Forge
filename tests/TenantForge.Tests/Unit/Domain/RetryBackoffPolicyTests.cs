using TenantForge.Domain.Policies;

namespace TenantForge.Tests.Unit.Domain;

public sealed class RetryBackoffPolicyTests
{
    [Fact]
    public void ComputeDelay_RespectsFullJitterAndCap()
    {
        var policy = new RetryBackoffPolicy(
            baseDelay: TimeSpan.FromSeconds(5),
            maxDelay: TimeSpan.FromSeconds(60),
            randomNextDouble: () => 0.5);

        Assert.Equal(TimeSpan.FromSeconds(2.5), policy.ComputeDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(5), policy.ComputeDelay(2));
        Assert.Equal(TimeSpan.FromSeconds(10), policy.ComputeDelay(3));
        Assert.Equal(TimeSpan.FromSeconds(30), policy.ComputeDelay(10));
    }

    [Fact]
    public void ComputeNextEligibleAt_AddsJitteredDelayToNow()
    {
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var policy = new RetryBackoffPolicy(
            baseDelay: TimeSpan.FromSeconds(10),
            maxDelay: TimeSpan.FromSeconds(60),
            randomNextDouble: () => 1.0);

        var next = policy.ComputeNextEligibleAt(1, now);
        Assert.Equal(now.AddSeconds(10), next);
    }

    [Fact]
    public void InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryBackoffPolicy(TimeSpan.Zero, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryBackoffPolicy(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5)));

        var policy = new RetryBackoffPolicy();
        Assert.Throws<ArgumentOutOfRangeException>(() => policy.ComputeDelay(0));
    }
}
