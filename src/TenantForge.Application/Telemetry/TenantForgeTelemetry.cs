using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace TenantForge.Application.Telemetry;

/// <summary>
/// Centralized OpenTelemetry <see cref="ActivitySource"/> and <see cref="Meter"/> definitions
/// with strict label-safety guards prohibiting <c>tenant_id</c>, <c>slug</c>, or <c>schema_name</c>
/// on metric instruments (Invariant I7).
/// </summary>
public static class TenantForgeTelemetry
{
    public const string ServiceName = "TenantForge";
    public const string Version = "0.1.0";

    private static readonly string[] ForbiddenMetricTags =
    [
        "tenant_id",
        "tenantid",
        "slug",
        "tenant_slug",
        "schema_name",
        "connection_string"
    ];

    public static readonly ActivitySource ActivitySource = new(ServiceName, Version);
    public static readonly Meter Meter = new(ServiceName, Version);

    public static readonly Counter<long> ClaimsTotal = Meter.CreateCounter<long>("tenantforge.claims.total");
    public static readonly Counter<long> ReclaimsTotal = Meter.CreateCounter<long>("tenantforge.reclaims.total");
    public static readonly Counter<long> FencedWritesZeroRows = Meter.CreateCounter<long>("tenantforge.fenced_writes.zero_rows");
    public static readonly Counter<long> ErrorsByClass = Meter.CreateCounter<long>("tenantforge.errors.by_class");
    public static readonly Counter<long> BreakerTrips = Meter.CreateCounter<long>("tenantforge.breaker.trips");
    public static readonly Histogram<double> TenantLockWaitMs = Meter.CreateHistogram<double>("tenantforge.tenant.lock_wait_ms", "ms");
    public static readonly Histogram<double> TenantQueryStallMs = Meter.CreateHistogram<double>("tenantforge.tenant.query_stall_ms", "ms");

    public static KeyValuePair<string, object?>[] ValidateMetricTags(params KeyValuePair<string, object?>[] tags)
    {
        foreach (var tag in tags)
        {
            if (ForbiddenMetricTags.Contains(tag.Key, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Metric tag '{tag.Key}' is forbidden by Invariant I7 (high-cardinality/tenant-identifying).");
            }
        }

        return tags;
    }
}
