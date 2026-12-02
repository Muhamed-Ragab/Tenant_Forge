using TenantForge.Application.Telemetry;

namespace TenantForge.Tests.Unit.Telemetry;

public sealed class MetricLabelSafetyTests
{
    [Theory]
    [InlineData("tenant_id")]
    [InlineData("slug")]
    [InlineData("tenant_slug")]
    [InlineData("schema_name")]
    [InlineData("connection_string")]
    public void ValidateMetricTags_RejectsTenantIdentifyingLabels_InvariantI7(string forbiddenTag)
    {
        Assert.Throws<InvalidOperationException>(() =>
            TenantForgeTelemetry.ValidateMetricTags(new KeyValuePair<string, object?>(forbiddenTag, "val")));
    }

    [Fact]
    public void ValidateMetricTags_AllowsSafeOperationalLabels()
    {
        var tags = TenantForgeTelemetry.ValidateMetricTags(
            new KeyValuePair<string, object?>("error_class", "Transient"),
            new KeyValuePair<string, object?>("sqlstate", "55P03"));

        Assert.Equal(2, tags.Length);
    }
}
