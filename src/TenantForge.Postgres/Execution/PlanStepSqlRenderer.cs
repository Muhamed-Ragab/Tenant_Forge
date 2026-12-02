using System.Security.Cryptography;
using System.Text;
using TenantForge.Contracts.Plans;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Postgres.Execution;

public sealed record RenderedPlanStep(
    string StepKey,
    string Sql,
    string RenderedSqlHash,
    bool Transactional);

/// <summary>
/// Renders <see cref="PlanStepDto"/> instances into identifier-safe PostgreSQL SQL and computes
/// deterministic <c>rendered_sql_hash</c> values (Invariants I6, I7).
/// </summary>
public static class PlanStepSqlRenderer
{
    public static RenderedPlanStep Render(PlanStepDto step, string? schemaName)
    {
        ArgumentNullException.ThrowIfNull(step);

        var rawSql = step switch
        {
            RawSqlStep raw => raw.Sql,
            AddColumnStep addCol => BuildAddColumnSql(addCol),
            AddIndexConcurrentlyStep addIdx => addIdx.Sql,
            AddConstraintNotValidStep addConstraint =>
                $"ALTER TABLE {addConstraint.Table} ADD CONSTRAINT {PostgresIdentifierQuoter.ValidateAndQuote(addConstraint.ConstraintName)} {addConstraint.ConstraintDefinition} NOT VALID;",
            ValidateConstraintStep valConstraint =>
                $"ALTER TABLE {valConstraint.Table} VALIDATE CONSTRAINT {PostgresIdentifierQuoter.ValidateAndQuote(valConstraint.ConstraintName)};",
            SetNotNullStep setNotNull =>
                $"ALTER TABLE {setNotNull.Table} ALTER COLUMN {PostgresIdentifierQuoter.ValidateAndQuote(setNotNull.Column)} SET NOT NULL;",
            DropColumnStep dropCol =>
                $"ALTER TABLE {dropCol.Table} DROP COLUMN IF EXISTS {PostgresIdentifierQuoter.ValidateAndQuote(dropCol.Column)};",
            DropTableStep dropTable =>
                $"DROP TABLE IF EXISTS {dropTable.Table};",
            BackfillStep backfill => backfill.SqlTemplate,
            _ => throw new NotSupportedException($"Unsupported plan step type: {step.GetType().Name}")
        };

        var renderedSql = string.IsNullOrWhiteSpace(schemaName)
            ? rawSql
            : rawSql.Replace("{{schema}}", PostgresIdentifierQuoter.ValidateAndQuote(schemaName), StringComparison.Ordinal);

        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(renderedSql)));
        return new RenderedPlanStep(step.Key, renderedSql, hash, step.Transactional);
    }

    private static string BuildAddColumnSql(AddColumnStep step)
    {
        var col = PostgresIdentifierQuoter.ValidateAndQuote(step.Column);
        var nullability = step.Nullable ? string.Empty : " NOT NULL";
        var defaultClause = string.IsNullOrWhiteSpace(step.DefaultExpression)
            ? string.Empty
            : $" DEFAULT {step.DefaultExpression}";
        return $"ALTER TABLE {step.Table} ADD COLUMN IF NOT EXISTS {col} {step.SqlType}{defaultClause}{nullability};";
    }
}
