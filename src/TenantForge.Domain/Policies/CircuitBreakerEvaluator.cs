using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Policies;

public sealed record BreakerTargetSample(
    Guid TargetId,
    Guid TenantId,
    int Ring,
    TargetStatus Status,
    ErrorClass? LastErrorClass,
    string? LastErrorSignature,
    DateTimeOffset UpdatedAt);

public sealed record BreakerDecision(bool ShouldTrip, string? Reason);

/// <summary>
/// Evaluates circuit-breaker trip conditions over completed/failed rollout targets (Invariant I5).
/// Excludes <see cref="TargetStatus.Quarantined"/> targets and treats transient contention separately
/// from deterministic/drift failures.
/// </summary>
public sealed class CircuitBreakerEvaluator
{
    public BreakerDecision Evaluate(
        BreakerPolicy policy,
        IReadOnlyList<BreakerTargetSample> samples)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(samples);

        var activeSamples = samples
            .Where(s => s.Status != TargetStatus.Quarantined)
            .ToList();

        // Canary zero-tolerance on deterministic/config failures.
        var canaryDeterministicFailure = activeSamples.Any(s =>
            s.Ring == 0 &&
            s.Status == TargetStatus.Failed &&
            s.LastErrorClass is ErrorClass.Deterministic or ErrorClass.Config);

        if (canaryDeterministicFailure && policy.ZeroToleranceCanary)
        {
            return new BreakerDecision(true, "Canary deterministic failure triggered zero-tolerance circuit breaker.");
        }

        // Repeated identical error signature across distinct tenants.
        var repeatedSignature = activeSamples
            .Where(s => s.Status == TargetStatus.Failed && !string.IsNullOrWhiteSpace(s.LastErrorSignature))
            .GroupBy(s => s.LastErrorSignature!, StringComparer.Ordinal)
            .FirstOrDefault(g => g.Select(x => x.TenantId).Distinct().Count() >= policy.RepeatedSignatureTripCount);

        if (repeatedSignature is not null)
        {
            return new BreakerDecision(
                true,
                $"Repeated error signature '{repeatedSignature.Key}' across {repeatedSignature.Select(x => x.TenantId).Distinct().Count()} distinct tenants.");
        }

        var evaluated = activeSamples
            .Where(s => s.Status is TargetStatus.Succeeded or TargetStatus.Failed or TargetStatus.BlockedByDrift)
            .OrderByDescending(s => s.UpdatedAt)
            .Take(policy.SlidingWindowSize)
            .ToList();

        if (evaluated.Count < policy.MinimumSampleSize)
        {
            return new BreakerDecision(false, null);
        }

        var deterministicFailures = evaluated.Count(s =>
            s.Status == TargetStatus.Failed &&
            s.LastErrorClass is ErrorClass.Deterministic or ErrorClass.Config);

        var deterministicRate = (double)deterministicFailures / evaluated.Count;
        if (deterministicRate >= policy.DeterministicFailureThreshold)
        {
            return new BreakerDecision(
                true,
                $"Deterministic failure rate {deterministicRate:P1} ({deterministicFailures}/{evaluated.Count}) exceeded threshold {policy.DeterministicFailureThreshold:P1}.");
        }

        var transientFailures = evaluated.Count(s =>
            s.Status == TargetStatus.Failed &&
            s.LastErrorClass == ErrorClass.Transient);

        var transientRate = (double)transientFailures / evaluated.Count;
        if (transientRate >= policy.TransientFailureThreshold)
        {
            return new BreakerDecision(
                true,
                $"Transient failure rate {transientRate:P1} ({transientFailures}/{evaluated.Count}) exceeded threshold {policy.TransientFailureThreshold:P1}.");
        }

        return new BreakerDecision(false, null);
    }
}
