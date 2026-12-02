using System.Text.RegularExpressions;
using TenantForge.Application.Security;

namespace TenantForge.Application.Security;

/// <summary>
/// Redacts connection strings, passwords, bearer tokens, emails, and PostgreSQL <c>DETAIL</c>/<c>WHERE</c>/<c>HINT</c>
/// fragments before persistence, ProblemDetails, logs, or outbox emission (Invariant I7).
/// </summary>
public sealed partial class RegexAndFieldSecretRedactor : ISecretRedactor
{
    private const string Redacted = "[REDACTED]";
    private const int MaxErrorLength = 512;

    public string Redact(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var result = input;
        result = ConnectionStringKvRegex().Replace(result, $"$1={Redacted}");
        result = PostgresUriRegex().Replace(result, $"postgres://$1:{Redacted}@");
        result = BearerTokenRegex().Replace(result, $"Bearer {Redacted}");
        result = EmailRegex().Replace(result, Redacted);
        result = PgDetailLineRegex().Replace(result, string.Empty);

        return result.Trim();
    }

    public string SanitizePostgresError(string? sqlState, string? message)
    {
        var safeState = string.IsNullOrWhiteSpace(sqlState) ? "UNKNOWN" : sqlState.Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            return $"PostgreSQL error {safeState}";
        }

        // Strip anything after DETAIL:/WHERE:/HINT:/CONTEXT: before redacting.
        var firstLine = message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0];
        var detailIdx = firstLine.IndexOf("DETAIL:", StringComparison.OrdinalIgnoreCase);
        if (detailIdx >= 0)
        {
            firstLine = firstLine[..detailIdx];
        }

        var redacted = Redact(firstLine);
        if (redacted.Length > MaxErrorLength)
        {
            redacted = redacted[..MaxErrorLength];
        }

        return string.IsNullOrWhiteSpace(redacted)
            ? $"PostgreSQL error {safeState}"
            : $"PostgreSQL error {safeState}: {redacted}";
    }

    [GeneratedRegex(@"(?i)\b(password|pwd|secret|token|apikey|api_key|passphrase)\s*=\s*([^;\s""']+)", RegexOptions.CultureInvariant)]
    private static partial Regex ConnectionStringKvRegex();

    [GeneratedRegex(@"(?i)postgres(?:ql)?://([^:/\s]+):([^@/\s]+)@", RegexOptions.CultureInvariant)]
    private static partial Regex PostgresUriRegex();

    [GeneratedRegex(@"(?i)Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?im)^\s*(DETAIL|WHERE|HINT|CONTEXT)\s*:.*$", RegexOptions.CultureInvariant)]
    private static partial Regex PgDetailLineRegex();
}
