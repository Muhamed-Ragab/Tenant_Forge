using System.Globalization;
using System.Text.Json;
using TenantForge.Application.Abstractions;

namespace TenantForge.Api.Middleware;

public static class ETagHelper
{
    public static long? ParseIfMatchRowVersion(HttpRequest request)
    {
        var header = request.Headers.IfMatch.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        var trimmed = header.Trim();
        if (trimmed.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[2..].Trim();
        }

        trimmed = trimmed.Trim('"');
        return long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var version)
            ? version
            : null;
    }

    public static string FormatETag(long rowVersion) => $"\"{rowVersion}\"";
}

public sealed class IdempotencyEndpointFilter(IIdempotencyStore store) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key))
        {
            return await next(context).ConfigureAwait(false);
        }

        var routeKey = $"{http.Request.Method}:{http.Request.Path}";
        var existing = await store.TryGetAsync(key.Trim(), routeKey, http.RequestAborted).ConfigureAwait(false);
        if (existing is not null)
        {
            return Results.Content(existing.ResponseBodyJson, "application/json", statusCode: existing.StatusCode);
        }

        var result = await next(context).ConfigureAwait(false);
        if (result is IStatusCodeHttpResult { StatusCode: >= 200 and < 300 } statusResult &&
            result is IValueHttpResult valueResult)
        {
            var json = JsonSerializer.Serialize(valueResult.Value);
            await store.SaveAsync(
                key.Trim(),
                routeKey,
                statusResult.StatusCode ?? 200,
                json,
                http.RequestAborted).ConfigureAwait(false);
        }

        return result;
    }
}
