namespace TenantForge.Application.Abstractions;

public sealed record IdempotencyEntry(int StatusCode, string ResponseBodyJson);

/// <summary>
/// Stores API <c>Idempotency-Key</c> responses for mutating operator commands.
/// </summary>
public interface IIdempotencyStore
{
    Task<IdempotencyEntry?> TryGetAsync(string key, string routeKey, CancellationToken cancellationToken = default);
    Task SaveAsync(string key, string routeKey, int statusCode, string responseBodyJson, CancellationToken cancellationToken = default);
}
