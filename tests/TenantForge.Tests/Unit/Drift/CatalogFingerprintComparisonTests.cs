using TenantForge.Domain.Enums;
using TenantForge.Postgres.Drift;

namespace TenantForge.Tests.Unit.Drift;

public sealed class CatalogFingerprintComparisonTests
{
    [Fact]
    public void CompareSnapshots_FlagsMissingColumnAsBlocking_AndExtraIndexAsWarning()
    {
        var reference = new SchemaCatalogSnapshot(
            "ref",
            new Dictionary<string, TableFingerprint>
            {
                ["orders"] = new(
                    "orders",
                    new Dictionary<string, ColumnFingerprint>
                    {
                        ["id"] = new("id", "bigint", true),
                        ["total"] = new("total", "numeric", false)
                    },
                    new Dictionary<string, ConstraintFingerprint>(),
                    new Dictionary<string, IndexFingerprint>())
            });

        var tenant = new SchemaCatalogSnapshot(
            "tenant_a",
            new Dictionary<string, TableFingerprint>
            {
                ["orders"] = new(
                    "orders",
                    new Dictionary<string, ColumnFingerprint>
                    {
                        ["id"] = new("id", "bigint", true)
                    },
                    new Dictionary<string, ConstraintFingerprint>(),
                    new Dictionary<string, IndexFingerprint>
                    {
                        ["ix_extra"] = new("ix_extra", false, true)
                    })
            });

        var findings = PostgresDriftDetector.CompareSnapshots(reference, tenant);

        Assert.Contains(findings, f => f.Severity == DriftSeverity.Blocking && f.ObjectName == "orders.total");
        Assert.Contains(findings, f => f.Severity == DriftSeverity.Warning && f.ObjectName == "orders.ix_extra");
    }
}
