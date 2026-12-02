namespace TenantForge.Application.Security;

/// <summary>
/// Owned abstraction for redacting secrets, connection strings, credentials, and sensitive
/// PostgreSQL diagnostic details before persistence or telemetry emission (Invariant I7).
/// </summary>
public interface ISecretRedactor
{
    /// <summary>
    /// Redacts secrets, credentials, and sensitive tokens from arbitrary diagnostic text.
    /// </summary>
    string Redact(string? input);

    /// <summary>
    /// Produces a bounded, sanitized error message safe for control-plane storage and operator APIs.
    /// </summary>
    string SanitizePostgresError(string? sqlState, string? message);
}
