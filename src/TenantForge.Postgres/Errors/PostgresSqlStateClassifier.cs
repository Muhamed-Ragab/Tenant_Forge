using TenantForge.Application.Abstractions;
using TenantForge.Domain.Enums;

namespace TenantForge.Postgres.Errors;

/// <summary>
/// Maps PostgreSQL SQLSTATE codes to <see cref="ErrorClass"/> categories (Invariant I5).
/// Unknown SQLSTATEs are treated conservatively as <see cref="ErrorClass.Deterministic"/>.
/// </summary>
public sealed class PostgresSqlStateClassifier : ISqlStateClassifier
{
    public ErrorClass Classify(string? sqlState)
    {
        if (string.IsNullOrWhiteSpace(sqlState))
        {
            return ErrorClass.Deterministic;
        }

        var code = sqlState.Trim();

        // Resource exhaustion (disk full, out of memory) -> pause host & alert.
        if (code is "53100" or "53200")
        {
            return ErrorClass.Resource;
        }

        // Transient contention, serialization/deadlock, statement timeout, connection/availability.
        if (code is "55P03" or "40P01" or "40001" or "57014" or "57P01" or "57P02" or "57P03" or "53300" ||
            code.StartsWith("08", StringComparison.Ordinal))
        {
            return ErrorClass.Transient;
        }

        // Permission, authentication, or missing database/schema configuration errors.
        if (code is "42501" or "3D000" or "3F000" ||
            code.StartsWith("28", StringComparison.Ordinal))
        {
            return ErrorClass.Config;
        }

        // Syntax/schema/constraint/data exceptions (42xxx, 23xxx, 22xxx) and unknown codes.
        return ErrorClass.Deterministic;
    }
}
