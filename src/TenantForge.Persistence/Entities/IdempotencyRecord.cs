namespace TenantForge.Persistence.Entities;

public sealed class IdempotencyRecord
{
    public string IdempotencyKey { get; set; } = null!;
    public string RouteKey { get; set; } = null!;
    public int StatusCode { get; set; }
    public string ResponseBodyJson { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
}
