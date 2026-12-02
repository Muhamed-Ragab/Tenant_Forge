using TenantForge.Application.Abstractions;

namespace TenantForge.Postgres.Secrets;

/// <summary>
/// Resolves <c>connection_ref</c> values from environment variables (<c>env:VAR</c>) or
/// an optional host-provided configuration lookup delegate in memory (Invariant I7).
/// </summary>
public sealed class EnvironmentSecretProvider(Func<string, string?>? configLookup = null) : ISecretProvider
{
    private const string EnvPrefix = "env:";
    private const string ConfigPrefix = "config:";

    public Task<string> ResolveConnectionStringAsync(
        string connectionRef,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(connectionRef))
        {
            throw new ArgumentException("Connection reference cannot be empty.", nameof(connectionRef));
        }

        string? resolved;
        if (connectionRef.StartsWith(EnvPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var envVar = connectionRef[EnvPrefix.Length..];
            resolved = Environment.GetEnvironmentVariable(envVar);
        }
        else if (connectionRef.StartsWith(ConfigPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var key = connectionRef[ConfigPrefix.Length..];
            resolved = configLookup?.Invoke(key);
        }
        else
        {
            resolved = configLookup?.Invoke(connectionRef);
        }

        if (string.IsNullOrWhiteSpace(resolved))
        {
            throw new InvalidOperationException(
                $"Secret reference '{connectionRef}' could not be resolved.");
        }

        return Task.FromResult(resolved);
    }
}
