namespace TenantForge.Domain.Policies;

/// <summary>
/// Computes bounded exponential backoff with full jitter for transient and lock-contention retries (Invariant I5).
/// </summary>
public sealed class RetryBackoffPolicy
{
    private readonly TimeSpan _baseDelay;
    private readonly TimeSpan _maxDelay;
    private readonly Func<double> _randomNextDouble;

    public RetryBackoffPolicy(
        TimeSpan? baseDelay = null,
        TimeSpan? maxDelay = null,
        Func<double>? randomNextDouble = null)
    {
        _baseDelay = baseDelay ?? TimeSpan.FromSeconds(5);
        _maxDelay = maxDelay ?? TimeSpan.FromMinutes(5);

        if (_baseDelay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(baseDelay), "Base delay must be positive.");
        }

        if (_maxDelay < _baseDelay)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDelay), "Max delay must be >= base delay.");
        }

        _randomNextDouble = randomNextDouble ?? (() => Random.Shared.NextDouble());
    }

    public TimeSpan ComputeDelay(int attemptNumber)
    {
        if (attemptNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptNumber), "Attempt number must be >= 1.");
        }

        var exponent = Math.Min(attemptNumber - 1, 20);
        var uncappedMs = _baseDelay.TotalMilliseconds * Math.Pow(2, exponent);
        var cappedMs = Math.Min(uncappedMs, _maxDelay.TotalMilliseconds);
        var jitter = Math.Clamp(_randomNextDouble(), 0.0, 1.0);

        return TimeSpan.FromMilliseconds(cappedMs * jitter);
    }

    public DateTimeOffset ComputeNextEligibleAt(int attemptNumber, DateTimeOffset now)
        => now + ComputeDelay(attemptNumber);
}
