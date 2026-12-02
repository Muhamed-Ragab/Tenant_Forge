using System.Text;
using Npgsql;

namespace TenantForge.Postgres.Identifiers;

/// <summary>
/// Validates and quotes PostgreSQL identifiers so schema names can never be interpolated raw into SQL.
/// </summary>
public static class PostgresIdentifierQuoter
{
    private const int MaxIdentifierBytes = 63;

    public static string ValidateAndQuote(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);

        if (identifier.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("PostgreSQL identifier cannot contain null characters.", nameof(identifier));
        }

        if (Encoding.UTF8.GetByteCount(identifier) > MaxIdentifierBytes)
        {
            throw new ArgumentException(
                $"PostgreSQL identifier exceeds {MaxIdentifierBytes} UTF-8 bytes.",
                nameof(identifier));
        }

        return new NpgsqlCommandBuilder().QuoteIdentifier(identifier);
    }
}
