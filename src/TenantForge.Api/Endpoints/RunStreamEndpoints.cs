using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class RunStreamEndpoints
{
    public static IEndpointRouteBuilder MapRunStreamEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/runs/{runId:guid}/events", StreamRunEvents)
            .WithTags("Runs")
            .WithName("StreamRunEvents");

        return app;
    }

    private static async Task StreamRunEvents(
        Guid runId,
        ControlPlaneDbContext db,
        HttpContext http,
        CancellationToken ct)
    {
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";

        var id = new RunId(runId);
        long? lastVersion = null;

        while (!ct.IsCancellationRequested)
        {
            var run = await db.MigrationRuns
                .AsNoTracking()
                .SingleOrDefaultAsync(r => r.Id == id, ct)
                .ConfigureAwait(false);

            if (run is null)
            {
                await http.Response.WriteAsync("event: error\ndata: {\"error\":\"Run not found\"}\n\n", ct)
                    .ConfigureAwait(false);
                await http.Response.Body.FlushAsync(ct).ConfigureAwait(false);
                break;
            }

            if (lastVersion != run.RowVersion)
            {
                lastVersion = run.RowVersion;
                var payload = JsonSerializer.Serialize(new
                {
                    runId = run.Id.Value,
                    status = run.Status.ToString(),
                    rowVersion = run.RowVersion,
                    pauseReason = run.PauseReason
                });

                await http.Response.WriteAsync($"event: run-status\ndata: {payload}\n\n", ct).ConfigureAwait(false);
                await http.Response.Body.FlushAsync(ct).ConfigureAwait(false);
            }

            if (run.Status is MigrationRunStatus.Completed or MigrationRunStatus.CompletedWithExceptions or MigrationRunStatus.Aborted)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        }
    }
}
