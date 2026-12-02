using TenantForge.Domain.Enums;
using TenantForge.Domain.Policies;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Unit.Domain;

public sealed class CircuitBreakerTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly CircuitBreakerEvaluator _evaluator = new();

    [Fact]
    public void Evaluate_RespectsMinSampleSize_AndExcludesQuarantined()
    {
        var policy = new BreakerPolicy(slidingWindowSize: 10, minimumSampleSize: 5, deterministicFailureThreshold: 0.5, transientFailureThreshold: 0.8, repeatedSignatureTripCount: 3, zeroToleranceCanary: true);

        // Only 2 samples (below MinSampleSize=5) + 1 quarantined deterministic failure -> should NOT trip.
        var samples = new List<BreakerTargetSample>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), 1, TargetStatus.Failed, ErrorClass.Deterministic, "sig-1", BaseTime),
            new(Guid.NewGuid(), Guid.NewGuid(), 1, TargetStatus.Succeeded, null, null, BaseTime),
            new(Guid.NewGuid(), Guid.NewGuid(), 0, TargetStatus.Quarantined, ErrorClass.Deterministic, "sig-q", BaseTime)
        };

        var decision = _evaluator.Evaluate(policy, samples);
        Assert.False(decision.ShouldTrip);
    }

    [Fact]
    public void Evaluate_TripsImmediatelyOnCanaryDeterministicFailure()
    {
        var policy = BreakerPolicy.Default;
        var samples = new List<BreakerTargetSample>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), 0, TargetStatus.Failed, ErrorClass.Deterministic, "42601", BaseTime)
        };

        var decision = _evaluator.Evaluate(policy, samples);
        Assert.True(decision.ShouldTrip);
        Assert.Contains("Canary", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Evaluate_TripsOnRepeatedErrorSignatureAcrossDistinctTenants()
    {
        var policy = new BreakerPolicy(slidingWindowSize: 20, minimumSampleSize: 10, deterministicFailureThreshold: 0.9, transientFailureThreshold: 0.9, repeatedSignatureTripCount: 3, zeroToleranceCanary: false);

        var samples = new List<BreakerTargetSample>
        {
            new(Guid.NewGuid(), Guid.NewGuid(), 1, TargetStatus.Failed, ErrorClass.Deterministic, "42P01:missing_orders", BaseTime),
            new(Guid.NewGuid(), Guid.NewGuid(), 1, TargetStatus.Failed, ErrorClass.Deterministic, "42P01:missing_orders", BaseTime),
            new(Guid.NewGuid(), Guid.NewGuid(), 1, TargetStatus.Failed, ErrorClass.Deterministic, "42P01:missing_orders", BaseTime)
        };

        var decision = _evaluator.Evaluate(policy, samples);
        Assert.True(decision.ShouldTrip);
        Assert.Contains("42P01:missing_orders", decision.Reason, StringComparison.Ordinal);
    }
}
