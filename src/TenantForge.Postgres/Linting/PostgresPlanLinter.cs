using System.Text.RegularExpressions;
using TenantForge.Application.Abstractions;
using TenantForge.Contracts.Plans;

namespace TenantForge.Postgres.Linting;

/// <summary>
/// Evaluates plan manifests against PostgreSQL lock-safety and phase rules.
/// </summary>
public sealed partial class PostgresPlanLinter : IPlanLinter
{
    public PlanLintReport Lint(PlanManifestDto manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var findings = new List<PlanLintFinding>();
        var maxRisk = LockRiskLevelDto.Low;
        var seenTablesOrder = new List<string>();
        var validatedConstraints = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var constraintDefinitions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (manifest.Steps.Count == 0)
        {
            findings.Add(new PlanLintFinding(
                "TF000",
                LintSeverityDto.Error,
                "*",
                "Plan manifest must contain at least one step."));
        }

        foreach (var step in manifest.Steps)
        {
            switch (step)
            {
                case AddColumnStep addCol:
                    EvaluateAddColumn(addCol, findings, ref maxRisk);
                    break;
                case AddIndexConcurrentlyStep addIdx:
                    EvaluateAddIndex(addIdx, findings);
                    break;
                case AddConstraintNotValidStep addConstraint:
                    constraintDefinitions[$"{addConstraint.Table}:{addConstraint.ConstraintName}"] = addConstraint.ConstraintDefinition;
                    EvaluateAddConstraint(addConstraint, findings, ref maxRisk);
                    break;
                case ValidateConstraintStep validateConstraint:
                    validatedConstraints.Add($"{validateConstraint.Table}:{validateConstraint.ConstraintName}");
                    RaiseRisk(ref maxRisk, LockRiskLevelDto.Medium);
                    break;
                case SetNotNullStep setNotNull:
                    EvaluateSetNotNull(setNotNull, validatedConstraints, constraintDefinitions, findings, ref maxRisk);
                    break;
                case BackfillStep backfill:
                    EvaluateBackfill(backfill, findings);
                    break;
                case DropColumnStep or DropTableStep:
                    if (manifest.Phase != PlanPhaseDto.Contract)
                    {
                        findings.Add(new PlanLintFinding(
                            "TF007",
                            LintSeverityDto.Error,
                            step.Key,
                            $"Destructive drop step is prohibited outside Contract phase (current phase: {manifest.Phase})."));
                    }

                    RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
                    break;
                case RawSqlStep rawSql:
                    EvaluateRawSql(rawSql, manifest.Phase, findings, ref maxRisk);
                    break;
            }

            if (!step.Transactional && !step.Idempotent)
            {
                findings.Add(new PlanLintFinding(
                    "TF009",
                    LintSeverityDto.Error,
                    step.Key,
                    "Non-transactional step must declare idempotent behavior."));
            }

            if (!string.IsNullOrWhiteSpace(step.Table))
            {
                RecordTableOrder(step.Key, step.Table, seenTablesOrder, findings);
            }
        }

        var passed = !findings.Any(f => f.Severity == LintSeverityDto.Error);
        return new PlanLintReport(passed, maxRisk, findings);
    }

    private static void EvaluateAddColumn(
        AddColumnStep step,
        List<PlanLintFinding> findings,
        ref LockRiskLevelDto maxRisk)
    {
        if (!string.IsNullOrWhiteSpace(step.DefaultExpression) &&
            VolatileDefaultRegex().IsMatch(step.DefaultExpression))
        {
            findings.Add(new PlanLintFinding(
                "TF002",
                LintSeverityDto.Error,
                step.Key,
                $"Volatile default expression '{step.DefaultExpression}' causes a full table rewrite on existing tables."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        if (!step.Nullable && string.IsNullOrWhiteSpace(step.DefaultExpression))
        {
            findings.Add(new PlanLintFinding(
                "TF004",
                LintSeverityDto.Error,
                step.Key,
                "Adding a NOT NULL column without a safe constant default fails on non-empty tables; add nullable first."));
        }
    }

    private static void EvaluateAddIndex(AddIndexConcurrentlyStep step, List<PlanLintFinding> findings)
    {
        if (step.Transactional)
        {
            findings.Add(new PlanLintFinding(
                "TF001",
                LintSeverityDto.Error,
                step.Key,
                "CREATE INDEX CONCURRENTLY cannot execute inside a transaction block (transactional must be false)."));
        }

        if (!CreateIndexConcurrentlyRegex().IsMatch(step.Sql))
        {
            findings.Add(new PlanLintFinding(
                "TF001",
                LintSeverityDto.Error,
                step.Key,
                "Index creation on existing tables must use CREATE INDEX CONCURRENTLY."));
        }

        if (!step.Sql.Contains("IF NOT EXISTS", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new PlanLintFinding(
                "TF009",
                LintSeverityDto.Error,
                step.Key,
                "Non-transactional AddIndexConcurrently step SQL must include IF NOT EXISTS for idempotency."));
        }
    }

    private static void EvaluateAddConstraint(
        AddConstraintNotValidStep step,
        List<PlanLintFinding> findings,
        ref LockRiskLevelDto maxRisk)
    {
        if (!step.NotValid)
        {
            findings.Add(new PlanLintFinding(
                "TF005",
                LintSeverityDto.Error,
                step.Key,
                "Adding a constraint on an existing table must use NOT VALID followed by VALIDATE CONSTRAINT."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }
        else
        {
            RaiseRisk(ref maxRisk, LockRiskLevelDto.Medium);
        }
    }

    private static void EvaluateSetNotNull(
        SetNotNullStep step,
        HashSet<string> validatedConstraints,
        Dictionary<string, string> constraintDefinitions,
        List<PlanLintFinding> findings,
        ref LockRiskLevelDto maxRisk)
    {
        var tablePrefix = $"{step.Table}:";
        var hasMatchingValidatedConstraint = validatedConstraints.Any(k =>
        {
            if (!k.StartsWith(tablePrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (constraintDefinitions.TryGetValue(k, out var definition))
            {
                return definition.Contains(step.Column, StringComparison.OrdinalIgnoreCase);
            }

            var constraintName = k[tablePrefix.Length..];
            return constraintName.Contains(step.Column, StringComparison.OrdinalIgnoreCase);
        });

        if (!step.HasValidatedCheckConstraint && !hasMatchingValidatedConstraint)
        {
            findings.Add(new PlanLintFinding(
                "TF004",
                LintSeverityDto.Error,
                step.Key,
                "SET NOT NULL requires a preceding validated CHECK constraint to avoid full-table AccessExclusiveLock scan."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }
    }

    private static void EvaluateBackfill(BackfillStep step, List<PlanLintFinding> findings)
    {
        if (step.Transactional)
        {
            findings.Add(new PlanLintFinding(
                "TF009",
                LintSeverityDto.Warning,
                step.Key,
                "Backfill steps should be non-transactional and batch-oriented so progress checkpoints commit per batch."));
        }

        if (step.BatchSize <= 0)
        {
            findings.Add(new PlanLintFinding(
                "TF009",
                LintSeverityDto.Error,
                step.Key,
                "Backfill batchSize must be positive."));
        }
    }

    private static void EvaluateRawSql(
        RawSqlStep step,
        PlanPhaseDto phase,
        List<PlanLintFinding> findings,
        ref LockRiskLevelDto maxRisk)
    {
        if (!step.Acknowledged || string.IsNullOrWhiteSpace(step.AcknowledgementReason))
        {
            findings.Add(new PlanLintFinding(
                "TF010",
                LintSeverityDto.Error,
                step.Key,
                "RawSql steps require explicit acknowledgement and a non-empty acknowledgementReason."));
        }

        var sql = step.Sql;

        if (CreateIndexRegex().IsMatch(sql) && !CreateIndexConcurrentlyRegex().IsMatch(sql))
        {
            findings.Add(new PlanLintFinding(
                "TF001",
                LintSeverityDto.Error,
                step.Key,
                "Raw CREATE INDEX without CONCURRENTLY blocks concurrent writes."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        if (AlterColumnTypeRegex().IsMatch(sql))
        {
            findings.Add(new PlanLintFinding(
                "TF003",
                LintSeverityDto.Error,
                step.Key,
                "ALTER COLUMN ... TYPE is likely to rewrite the table under AccessExclusiveLock."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        if (RenameRegex().IsMatch(sql))
        {
            findings.Add(new PlanLintFinding(
                "TF006",
                LintSeverityDto.Error,
                step.Key,
                "RENAME operations break compatibility with running application versions."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        if (phase != PlanPhaseDto.Contract && DropRegex().IsMatch(sql))
        {
            findings.Add(new PlanLintFinding(
                "TF007",
                LintSeverityDto.Error,
                step.Key,
                $"Destructive DROP statement is prohibited outside Contract phase (current phase: {phase})."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        if (HeavyLockStatementRegex().IsMatch(sql) && !step.ExplicitApprovalForHeavyLock)
        {
            findings.Add(new PlanLintFinding(
                "TF008",
                LintSeverityDto.Error,
                step.Key,
                "LOCK TABLE, VACUUM FULL, and CLUSTER require explicit heavy-lock approval."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        if (VolatileDefaultRegex().IsMatch(sql) && sql.Contains("DEFAULT", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new PlanLintFinding(
                "TF002",
                LintSeverityDto.Error,
                step.Key,
                "Volatile DEFAULT in ALTER/CREATE statement can trigger a table rewrite."));
            RaiseRisk(ref maxRisk, LockRiskLevelDto.High);
        }

        RaiseRisk(ref maxRisk, LockRiskLevelDto.Medium);
    }

    private static void RecordTableOrder(
        string stepKey,
        string table,
        List<string> seenTablesOrder,
        List<PlanLintFinding> findings)
    {
        var normalized = table.Trim();
        var existingIndex = seenTablesOrder.FindIndex(t => string.Equals(t, normalized, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0 && existingIndex < seenTablesOrder.Count - 1)
        {
            findings.Add(new PlanLintFinding(
                "TF011",
                LintSeverityDto.Warning,
                stepKey,
                $"Inconsistent table lock ordering detected for '{normalized}'; lock tables in a consistent order to reduce deadlock risk."));
            return;
        }

        if (existingIndex < 0)
        {
            seenTablesOrder.Add(normalized);
        }
    }

    private static void RaiseRisk(ref LockRiskLevelDto current, LockRiskLevelDto candidate)
    {
        if (candidate > current)
        {
            current = candidate;
        }
    }

    [GeneratedRegex(@"\bCREATE\s+(?:UNIQUE\s+)?INDEX\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateIndexRegex();

    [GeneratedRegex(@"\bCREATE\s+(?:UNIQUE\s+)?INDEX\s+CONCURRENTLY\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateIndexConcurrentlyRegex();

    [GeneratedRegex(@"\b(now|clock_timestamp|statement_timestamp|timeofday|random|gen_random_uuid|uuid_generate_v4)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VolatileDefaultRegex();

    [GeneratedRegex(@"\bALTER\s+COLUMN\b.*\bTYPE\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex AlterColumnTypeRegex();

    [GeneratedRegex(@"\bRENAME\s+(?:COLUMN|TO)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RenameRegex();

    [GeneratedRegex(@"\bDROP\s+(?:TABLE|COLUMN)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DropRegex();

    [GeneratedRegex(@"\b(LOCK\s+TABLE|VACUUM\s+FULL|CLUSTER)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeavyLockStatementRegex();
}
