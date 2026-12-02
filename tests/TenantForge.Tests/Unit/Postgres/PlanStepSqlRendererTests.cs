using TenantForge.Contracts.Plans;
using TenantForge.Postgres.Execution;

namespace TenantForge.Tests.Unit.Postgres;

public sealed class PlanStepSqlRendererTests
{
    [Fact]
    public void Render_QuotesSchemaAndProducesDeterministicHash()
    {
        var step = new AddColumnStep("001-col", "{{schema}}.orders", "status_v2", "text", Nullable: true);

        var r1 = PlanStepSqlRenderer.Render(step, "tenant_alpha");
        var r2 = PlanStepSqlRenderer.Render(step, "tenant_alpha");

        Assert.Contains("\"tenant_alpha\".orders", r1.Sql, StringComparison.Ordinal);
        Assert.Equal(r1.RenderedSqlHash, r2.RenderedSqlHash);
        Assert.Equal(64, r1.RenderedSqlHash.Length);
    }

    [Fact]
    public void Render_QuotesHostileSchemaAndRejectsNullOrOverlongSchema()
    {
        var step = new AddColumnStep("001-col", "{{schema}}.orders", "status_v2", "text");

        var rendered = PlanStepSqlRenderer.Render(step, "tenant\"alpha; DROP TABLE users;");
        Assert.Contains("\"tenant\"\"alpha; DROP TABLE users;\".orders", rendered.Sql, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => PlanStepSqlRenderer.Render(step, "bad\0schema"));
        Assert.Throws<ArgumentException>(() => PlanStepSqlRenderer.Render(step, new string('a', 64)));
    }
}
