using TenantForge.Domain.Enums;

namespace TenantForge.Application.Abstractions;

/// <summary>
/// Classifies PostgreSQL SQLSTATE codes into retry/breaker error categories (Invariant I5).
/// </summary>
public interface ISqlStateClassifier
{
    ErrorClass Classify(string? sqlState);
}
