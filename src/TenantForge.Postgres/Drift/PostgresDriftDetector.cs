using System.Data.Common;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Enums;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Postgres.Drift;

/// <summary>
/// Implements L0, L1, and L2 drift detection against PostgreSQL <c>pg_catalog</c> and
/// <c>__tenantforge_history</c> (Invariant I1).
/// </summary>
public sealed class PostgresDriftDetector(CatalogFingerprintReader? fingerprintReader = null) : IDriftDetector
{
    private readonly CatalogFingerprintReader _reader = fingerprintReader ?? new CatalogFingerprintReader();

    public async Task<DriftCheckResult> CheckL0HistoryAsync(
        string connectionString,
        string? schemaName,
        long? expectedPreviousSequence,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        if (expectedPreviousSequence is null)
        {
            return new DriftCheckResult(false, []);
        }

        var tableRef = string.IsNullOrWhiteSpace(schemaName)
            ? "__tenantforge_history"
            : $"{PostgresIdentifierQuoter.ValidateAndQuote(schemaName)}.__tenantforge_history";

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        long? maxSequence = null;
        try
        {
            await using var cmd = new NpgsqlCommand($"SELECT MAX(plan_sequence) FROM {tableRef};", connection);
            var scalar = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (scalar is long seq)
            {
                maxSequence = seq;
            }
        }
        catch (PostgresException ex) when (ex.SqlState == "42P01")
        {
            maxSequence = null;
        }

        if (maxSequence is null || maxSequence.Value < expectedPreviousSequence.Value)
        {
            var finding = new DriftCheckFinding(
                DriftLayer.L0,
                DriftSeverity.Blocking,
                "__tenantforge_history",
                $"Tenant history sequence ({maxSequence?.ToString() ?? "none"}) is behind required sequence {expectedPreviousSequence.Value}.");
            return new DriftCheckResult(true, [finding]);
        }

        return new DriftCheckResult(false, []);
    }

    public async Task<DriftCheckResult> CheckL1PreconditionsAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string? schemaName,
        IReadOnlyList<PlanStepDto> steps,
        CancellationToken cancellationToken = default)
    {
        if (connection is not NpgsqlConnection npgsqlConn)
        {
            throw new InvalidOperationException("Expected NpgsqlConnection for L1 precondition check.");
        }

        var npgsqlTx = transaction as NpgsqlTransaction;
        var targetSchema = string.IsNullOrWhiteSpace(schemaName) ? "public" : schemaName;
        var snapshot = await _reader.ReadSchemaAsync(npgsqlConn, npgsqlTx, targetSchema, cancellationToken)
            .ConfigureAwait(false);

        var findings = new List<DriftCheckFinding>();

        foreach (var step in steps)
        {
            var tableName = ExtractUnqualifiedName(step.Table);
            switch (step)
            {
                case AddColumnStep or AddIndexConcurrentlyStep or AddConstraintNotValidStep or BackfillStep or DropColumnStep:
                    if (!string.IsNullOrWhiteSpace(tableName) && !snapshot.Tables.ContainsKey(tableName))
                    {
                        findings.Add(new DriftCheckFinding(
                            DriftLayer.L1,
                            DriftSeverity.Blocking,
                            tableName,
                            $"Required table '{tableName}' does not exist in schema '{targetSchema}'."));
                    }

                    break;

                case ValidateConstraintStep valStep:
                    if (!snapshot.Tables.TryGetValue(tableName!, out var valTable) ||
                        !valTable.Constraints.ContainsKey(valStep.ConstraintName))
                    {
                        findings.Add(new DriftCheckFinding(
                            DriftLayer.L1,
                            DriftSeverity.Blocking,
                            $"{tableName}.{valStep.ConstraintName}",
                            $"Constraint '{valStep.ConstraintName}' missing on '{tableName}' for VALIDATE CONSTRAINT."));
                    }

                    break;

                case SetNotNullStep nnStep:
                    if (!snapshot.Tables.TryGetValue(tableName!, out var nnTable) ||
                        !nnTable.Columns.ContainsKey(nnStep.Column))
                    {
                        findings.Add(new DriftCheckFinding(
                            DriftLayer.L1,
                            DriftSeverity.Blocking,
                            $"{tableName}.{nnStep.Column}",
                            $"Column '{nnStep.Column}' missing on '{tableName}' for SET NOT NULL."));
                    }

                    break;
            }
        }

        var hasBlocking = findings.Any(f => f.Severity == DriftSeverity.Blocking);
        return new DriftCheckResult(hasBlocking, findings);
    }

    public async Task<DriftCheckResult> CompareL2CatalogAsync(
        string tenantConnectionString,
        string tenantSchema,
        string referenceConnectionString,
        string referenceSchema,
        CancellationToken cancellationToken = default)
    {
        await using var tenantConn = new NpgsqlConnection(tenantConnectionString);
        await tenantConn.OpenAsync(cancellationToken).ConfigureAwait(false);
        var tenantSnap = await _reader.ReadSchemaAsync(tenantConn, null, tenantSchema, cancellationToken)
            .ConfigureAwait(false);

        await using var refConn = new NpgsqlConnection(referenceConnectionString);
        await refConn.OpenAsync(cancellationToken).ConfigureAwait(false);
        var refSnap = await _reader.ReadSchemaAsync(refConn, null, referenceSchema, cancellationToken)
            .ConfigureAwait(false);

        var findings = CompareSnapshots(refSnap, tenantSnap);
        return new DriftCheckResult(findings.Any(f => f.Severity == DriftSeverity.Blocking), findings);
    }

    public static List<DriftCheckFinding> CompareSnapshots(
        SchemaCatalogSnapshot reference,
        SchemaCatalogSnapshot tenant)
    {
        var findings = new List<DriftCheckFinding>();

        foreach (var (tableName, refTable) in reference.Tables)
        {
            if (!tenant.Tables.TryGetValue(tableName, out var tenantTable))
            {
                findings.Add(new DriftCheckFinding(
                    DriftLayer.L2,
                    DriftSeverity.Blocking,
                    tableName,
                    $"Missing table '{tableName}' compared to reference schema."));
                continue;
            }

            foreach (var (colName, refCol) in refTable.Columns)
            {
                if (!tenantTable.Columns.TryGetValue(colName, out var tenantCol))
                {
                    findings.Add(new DriftCheckFinding(
                        DriftLayer.L2,
                        DriftSeverity.Blocking,
                        $"{tableName}.{colName}",
                        $"Missing column '{colName}' on '{tableName}'."));
                }
                else if (!string.Equals(refCol.DataType, tenantCol.DataType, StringComparison.Ordinal) ||
                         refCol.NotNull != tenantCol.NotNull)
                {
                    findings.Add(new DriftCheckFinding(
                        DriftLayer.L2,
                        DriftSeverity.Blocking,
                        $"{tableName}.{colName}",
                        $"Column '{colName}' definition mismatch (expected {refCol.DataType} notNull={refCol.NotNull}, actual {tenantCol.DataType} notNull={tenantCol.NotNull})."));
                }
            }

            foreach (var extraCol in tenantTable.Columns.Keys.Where(k => !refTable.Columns.ContainsKey(k)))
            {
                findings.Add(new DriftCheckFinding(
                    DriftLayer.L2,
                    DriftSeverity.Warning,
                    $"{tableName}.{extraCol}",
                    $"Extra column '{extraCol}' present on '{tableName}'."));
            }

            foreach (var extraIdx in tenantTable.Indexes.Keys.Where(k => !refTable.Indexes.ContainsKey(k)))
            {
                findings.Add(new DriftCheckFinding(
                    DriftLayer.L2,
                    DriftSeverity.Warning,
                    $"{tableName}.{extraIdx}",
                    $"Extra index '{extraIdx}' present on '{tableName}'."));
            }
        }

        return findings;
    }

    private static string? ExtractUnqualifiedName(string? table)
    {
        if (string.IsNullOrWhiteSpace(table))
        {
            return null;
        }

        var dotIdx = table.LastIndexOf('.');
        var name = dotIdx >= 0 ? table[(dotIdx + 1)..] : table;
        return name.Trim().Trim('"');
    }
}
