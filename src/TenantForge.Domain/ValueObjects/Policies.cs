using TenantForge.Domain.Exceptions;

namespace TenantForge.Domain.ValueObjects;

/// <summary>
/// Bounded execution timeouts enforcing Invariant I4.
/// </summary>
public sealed record TimeoutPolicy
{
    public TimeSpan LockTimeout { get; }
    public TimeSpan StatementTimeout { get; }
    public TimeSpan IdleInTransactionTimeout { get; }
    public TimeSpan AttemptBudget { get; }

    public TimeoutPolicy(
        TimeSpan lockTimeout,
        TimeSpan statementTimeout,
        TimeSpan idleInTransactionTimeout,
        TimeSpan attemptBudget)
    {
        if (lockTimeout <= TimeSpan.Zero)
        {
            throw new DomainInvariantException("LockTimeout must be positive.");
        }

        if (statementTimeout <= TimeSpan.Zero)
        {
            throw new DomainInvariantException("StatementTimeout must be positive.");
        }

        if (idleInTransactionTimeout <= TimeSpan.Zero)
        {
            throw new DomainInvariantException("IdleInTransactionTimeout must be positive.");
        }

        if (attemptBudget <= TimeSpan.Zero)
        {
            throw new DomainInvariantException("AttemptBudget must be positive.");
        }

        LockTimeout = lockTimeout;
        StatementTimeout = statementTimeout;
        IdleInTransactionTimeout = idleInTransactionTimeout;
        AttemptBudget = attemptBudget;
    }

    public static TimeoutPolicy Default => new(
        lockTimeout: TimeSpan.FromSeconds(2),
        statementTimeout: TimeSpan.FromSeconds(30),
        idleInTransactionTimeout: TimeSpan.FromSeconds(10),
        attemptBudget: TimeSpan.FromMinutes(2));
}

/// <summary>
/// Controls canary selection, soak duration, batch sizing, and manual approval gates.
/// </summary>
public sealed record RolloutPolicy
{
    public int CanaryCount { get; }
    public TimeSpan CanarySoakDuration { get; }
    public int BatchSize { get; }
    public bool StrictBatchGate { get; }
    public bool RequireManualCanaryApproval { get; }

    public RolloutPolicy(
        int canaryCount,
        TimeSpan canarySoakDuration,
        int batchSize,
        bool strictBatchGate,
        bool requireManualCanaryApproval)
    {
        if (canaryCount < 1)
        {
            throw new DomainInvariantException("CanaryCount must be at least 1.");
        }

        if (canarySoakDuration < TimeSpan.Zero)
        {
            throw new DomainInvariantException("CanarySoakDuration cannot be negative.");
        }

        if (batchSize < 1)
        {
            throw new DomainInvariantException("BatchSize must be at least 1.");
        }

        CanaryCount = canaryCount;
        CanarySoakDuration = canarySoakDuration;
        BatchSize = batchSize;
        StrictBatchGate = strictBatchGate;
        RequireManualCanaryApproval = requireManualCanaryApproval;
    }

    public static RolloutPolicy Default => new(
        canaryCount: 1,
        canarySoakDuration: TimeSpan.FromMinutes(5),
        batchSize: 25,
        strictBatchGate: true,
        requireManualCanaryApproval: false);
}

/// <summary>
/// Circuit breaker thresholds separating deterministic/drift failures from transient retries (Invariant I5).
/// </summary>
public sealed record BreakerPolicy
{
    public int SlidingWindowSize { get; }
    public int MinimumSampleSize { get; }
    public double DeterministicFailureThreshold { get; }
    public double TransientFailureThreshold { get; }
    public int RepeatedSignatureTripCount { get; }
    public bool ZeroToleranceCanary { get; }

    public BreakerPolicy(
        int slidingWindowSize,
        int minimumSampleSize,
        double deterministicFailureThreshold,
        double transientFailureThreshold,
        int repeatedSignatureTripCount,
        bool zeroToleranceCanary = true)
    {
        if (slidingWindowSize < 1)
        {
            throw new DomainInvariantException("SlidingWindowSize must be at least 1.");
        }

        if (minimumSampleSize < 1 || minimumSampleSize > slidingWindowSize)
        {
            throw new DomainInvariantException("MinimumSampleSize must be between 1 and SlidingWindowSize.");
        }

        if (deterministicFailureThreshold is <= 0 or > 1.0)
        {
            throw new DomainInvariantException("DeterministicFailureThreshold must be in (0, 1].");
        }

        if (transientFailureThreshold is <= 0 or > 1.0)
        {
            throw new DomainInvariantException("TransientFailureThreshold must be in (0, 1].");
        }

        if (repeatedSignatureTripCount < 1)
        {
            throw new DomainInvariantException("RepeatedSignatureTripCount must be at least 1.");
        }

        SlidingWindowSize = slidingWindowSize;
        MinimumSampleSize = minimumSampleSize;
        DeterministicFailureThreshold = deterministicFailureThreshold;
        TransientFailureThreshold = transientFailureThreshold;
        RepeatedSignatureTripCount = repeatedSignatureTripCount;
        ZeroToleranceCanary = zeroToleranceCanary;
    }

    public static BreakerPolicy Default => new(
        slidingWindowSize: 20,
        minimumSampleSize: 5,
        deterministicFailureThreshold: 0.15,
        transientFailureThreshold: 0.50,
        repeatedSignatureTripCount: 3,
        zeroToleranceCanary: true);
}
