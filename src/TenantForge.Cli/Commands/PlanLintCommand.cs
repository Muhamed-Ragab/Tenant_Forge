using System.Net.Http.Json;
using System.Text.Json;
using TenantForge.Contracts.Plans;

namespace TenantForge.Cli.Commands;

/// <summary>
/// Calls the TenantForge API to lint a migration plan manifest file.
/// </summary>
public static class PlanLintCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken = default)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("Usage: tenantforge plan lint <manifest.json> [--api-url <url>]");
            return 2;
        }

        var manifestPath = args[0];
        if (!File.Exists(manifestPath))
        {
            Console.Error.WriteLine($"Manifest file not found: {manifestPath}");
            return 2;
        }

        var apiUrl = Environment.GetEnvironmentVariable("TENANTFORGE_API_URL") ?? "http://localhost:5000";
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--api-url", StringComparison.OrdinalIgnoreCase))
            {
                apiUrl = args[i + 1];
            }
        }

        var json = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
        var manifest = JsonSerializer.Deserialize<PlanManifestDto>(json, JsonOptions);
        if (manifest is null)
        {
            Console.Error.WriteLine("Failed to deserialize plan manifest.");
            return 2;
        }

        using var http = new HttpClient { BaseAddress = new Uri(apiUrl.TrimEnd('/') + "/") };
        var response = await http.PostAsJsonAsync(
            "api/v1/plans/lint",
            new PlanLintRequest(manifest),
            JsonOptions,
            cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            Console.Error.WriteLine($"API returned {(int)response.StatusCode} ({response.ReasonPhrase}).");
            return 1;
        }

        var result = await response.Content.ReadFromJsonAsync<PlanLintResponse>(JsonOptions, cancellationToken)
            .ConfigureAwait(false);

        if (result is null)
        {
            Console.Error.WriteLine("Empty response from API.");
            return 1;
        }

        Console.WriteLine($"Checksum: {result.CanonicalChecksum}");
        Console.WriteLine($"Passed: {result.Passed} | Estimated Lock Risk: {result.EstimatedLockRisk}");
        foreach (var finding in result.Findings)
        {
            Console.WriteLine($"  [{finding.Severity}] {finding.RuleId} ({finding.StepKey}): {finding.Message}");
        }

        return result.Passed ? 0 : 1;
    }
}
