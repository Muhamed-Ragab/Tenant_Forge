namespace TenantForge.Domain.Exceptions;

/// <summary>
/// Raised when a domain value object invariant or entity state-machine guard is violated.
/// </summary>
public sealed class DomainInvariantException : Exception
{
    public DomainInvariantException(string message)
        : base(message)
    {
    }

    public DomainInvariantException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
