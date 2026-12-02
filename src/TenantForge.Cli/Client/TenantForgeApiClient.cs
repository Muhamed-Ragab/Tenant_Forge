using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TenantForge.Cli.Client;

/// <summary>
/// Thin HTTP-only client for <c>TenantForge.Api</c>. Never accesses the control-plane database
/// directly, preserving API RBAC, ETag concurrency, and audit logging.
/// </summary>
public sealed class TenantForgeApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly HttpClient _http;

    public TenantForgeApiClient(HttpClient http, string? bearerToken = null)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }
    }

    public async Task<(int StatusCode, string Body)> GetAsync(string path, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync(path, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ((int)response.StatusCode, body);
    }

    public async Task<(int StatusCode, string Body)> PostAsync<TBody>(
        string path,
        TBody payload,
        string? ifMatchETag = null,
        string? idempotencyKey = null,
        CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(payload, options: JsonOptions)
        };

        request.Headers.TryAddWithoutValidation(
            "Idempotency-Key",
            string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.NewGuid().ToString("N") : idempotencyKey);

        if (!string.IsNullOrWhiteSpace(ifMatchETag))
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatchETag);
        }

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ((int)response.StatusCode, body);
    }
}
