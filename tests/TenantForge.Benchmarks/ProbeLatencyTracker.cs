using System.Collections.Concurrent;

namespace TenantForge.Benchmarks;

public sealed class ProbeLatencyTracker
{
    private readonly ConcurrentBag<double> _samplesMs = [];

    public void RecordMs(double elapsedMs) => _samplesMs.Add(elapsedMs);

    public (int Count, double P50Ms, double P95Ms, double MaxMs) Summarize()
    {
        var sorted = _samplesMs.ToArray();
        if (sorted.Length == 0)
        {
            return (0, 0, 0, 0);
        }

        Array.Sort(sorted);
        var p50 = sorted[(int)Math.Floor((sorted.Length - 1) * 0.50)];
        var p95 = sorted[(int)Math.Floor((sorted.Length - 1) * 0.95)];
        var max = sorted[^1];
        return (sorted.Length, p50, p95, max);
    }
}
