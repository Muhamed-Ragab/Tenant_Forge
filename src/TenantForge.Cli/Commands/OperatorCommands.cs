using TenantForge.Cli.Client;
using TenantForge.Contracts.Operations;

namespace TenantForge.Cli.Commands;

public static class OperatorCommands
{
    public static async Task<int> ExecuteAsync(
        string[] args,
        TenantForgeApiClient? clientOverride = null,
        TextWriter? stdout = null,
        TextWriter? stderr = null)
    {
        var outWriter = stdout ?? Console.Out;
        var errWriter = stderr ?? Console.Error;

        if (args.Length == 0)
        {
            await errWriter.WriteLineAsync("Usage: tenantforge <plan|run|target|drift|host|kill-switch> <subcommand> [options]")
                .ConfigureAwait(false);
            return 2;
        }

        if (args.Length == 1 && IsHelpFlag(args[0]))
        {
            await outWriter.WriteLineAsync(HelpText).ConfigureAwait(false);
            return 0;
        }

        var apiUrl = GetOption(args, "--api-url")
            ?? Environment.GetEnvironmentVariable("TENANTFORGE_API_URL")
            ?? "http://localhost:5000";
        var token = GetOption(args, "--token") ?? Environment.GetEnvironmentVariable("TENANTFORGE_TOKEN");
        var etag = GetOption(args, "--if-match");
        var reason = GetOption(args, "--reason") ?? "Operator CLI action";

        using var http = clientOverride is null ? new HttpClient { BaseAddress = new Uri(apiUrl) } : null;
        var client = clientOverride ?? new TenantForgeApiClient(http!, token);

        var group = args[0].ToLowerInvariant();
        var sub = args.Length > 1 ? args[1].ToLowerInvariant() : string.Empty;

        (int status, string body) = (group, sub) switch
        {
            ("plan", "approve") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/plans/{args[2]}/approve", new { }, etag).ConfigureAwait(false),

            ("run", "create") when args.Length >= 3 && Guid.TryParse(args[2], out var planId) =>
                await client.PostAsync("/api/v1/runs", new CreateRunRequest(planId), etag).ConfigureAwait(false),

            ("run", "status") when args.Length >= 3 =>
                await client.GetAsync($"/api/v1/runs/{args[2]}").ConfigureAwait(false),

            ("run", "canary-approve") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/runs/{args[2]}/canary-approve", new { }, etag).ConfigureAwait(false),

            ("run", "pause") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/runs/{args[2]}/pause", new ReasonRequest(reason), etag).ConfigureAwait(false),

            ("run", "resume") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/runs/{args[2]}/resume", new { }, etag).ConfigureAwait(false),

            ("run", "abort") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/runs/{args[2]}/abort", new ReasonRequest(reason), etag).ConfigureAwait(false),

            ("run", "accept-exceptions") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/runs/{args[2]}/accept-exceptions", new ReasonRequest(reason), etag).ConfigureAwait(false),

            ("target", "retry") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/targets/{args[2]}/retry", new { }, etag).ConfigureAwait(false),

            ("target", "quarantine") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/targets/{args[2]}/quarantine", new ReasonRequest(reason), etag).ConfigureAwait(false),

            ("drift", "list") =>
                await client.GetAsync("/api/v1/drift").ConfigureAwait(false),

            ("host", "list") =>
                await client.GetAsync("/api/v1/hosts").ConfigureAwait(false),

            ("host", "pause") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/hosts/{args[2]}/pause", new ReasonRequest(reason), etag).ConfigureAwait(false),

            ("host", "resume") when args.Length >= 3 =>
                await client.PostAsync($"/api/v1/hosts/{args[2]}/resume", new { }, etag).ConfigureAwait(false),

            ("kill-switch", "get") =>
                await client.GetAsync("/api/v1/system/kill-switch").ConfigureAwait(false),

            ("kill-switch", "on") =>
                await client.PostAsync("/api/v1/system/kill-switch", new SetKillSwitchRequest(true, reason), etag).ConfigureAwait(false),

            ("kill-switch", "off") =>
                await client.PostAsync("/api/v1/system/kill-switch", new SetKillSwitchRequest(false, reason), etag).ConfigureAwait(false),

            _ => (400, "Unknown or incomplete command.")
        };

        if (status is >= 200 and < 300)
        {
            await outWriter.WriteLineAsync(body).ConfigureAwait(false);
            return 0;
        }

        await errWriter.WriteLineAsync($"HTTP {status}: {body}").ConfigureAwait(false);
        return 1;
    }

    private static bool IsHelpFlag(string arg) =>
        string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "help", StringComparison.OrdinalIgnoreCase);

    private const string HelpText = """
        Usage: tenantforge <command> <subcommand> [options]

        Commands:
          plan lint <manifest.json>        Lint a migration plan manifest
          plan approve <planId>            Approve a migration plan
          run create <planId>              Create a rollout run for a plan
          run status <runId>               Get rollout run status
          run canary-approve <runId>       Approve canary gate for a run
          run pause <runId>                Pause a rollout run
          run resume <runId>               Resume a rollout run
          run abort <runId>                Abort a rollout run
          run accept-exceptions <runId>    Accept exceptions for a run
          target retry <targetId>          Retry a failed target
          target quarantine <targetId>     Quarantine a target
          drift list                       List detected schema drift
          host list                        List registered tenant hosts
          host pause <hostId>              Pause a tenant host
          host resume <hostId>             Resume a tenant host
          kill-switch get                  Get global kill-switch state
          kill-switch on                   Enable global kill-switch
          kill-switch off                  Disable global kill-switch

        Options:
          --api-url <url>                  API base URL (or TENANTFORGE_API_URL)
          --token <jwt>                    Bearer token (or TENANTFORGE_TOKEN)
          --if-match <etag>                ETag for optimistic concurrency
          --reason <text>                  Reason for operator action
          -h, --help                       Show this help message
        """;

    private static string? GetOption(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
