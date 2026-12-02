using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Api.Auth;
using TenantForge.Contracts.Operations;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class HostEndpoints
{
    public static IEndpointRouteBuilder MapHostEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/hosts").WithTags("Hosts");

        group.MapGet("/", ListHosts).WithName("ListHosts");
        group.MapPost("/{hostKey}/pause", PauseHost).WithName("PauseHost");
        group.MapPost("/{hostKey}/resume", ResumeHost).WithName("ResumeHost");

        return app;
    }

    private static async Task<Ok<IReadOnlyList<HostDto>>> ListHosts(ControlPlaneDbContext db, CancellationToken ct)
    {
        var hosts = await db.DbHosts
            .AsNoTracking()
            .OrderBy(h => h.HostKey)
            .Select(h => new HostDto(
                h.HostKey.Value,
                h.MaxConcurrentMigrations,
                h.ConnectionBudget,
                h.Paused,
                h.PauseReason))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyList<HostDto>>(hosts);
    }

    private static async Task<Results<Ok<HostDto>, NotFound>> PauseHost(
        string hostKey,
        ReasonRequest request,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var key = new HostKey(hostKey);
        var host = await db.DbHosts.SingleOrDefaultAsync(h => h.HostKey == key, ct).ConfigureAwait(false);
        if (host is null)
        {
            return TypedResults.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        host.Pause(request.Reason, now);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "HostPaused",
            "DbHost",
            host.HostKey.Value,
            RbacPolicies.GetCorrelationId(http),
            request.Reason));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(new HostDto(host.HostKey.Value, host.MaxConcurrentMigrations, host.ConnectionBudget, host.Paused, host.PauseReason));
    }

    private static async Task<Results<Ok<HostDto>, NotFound>> ResumeHost(
        string hostKey,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var key = new HostKey(hostKey);
        var host = await db.DbHosts.SingleOrDefaultAsync(h => h.HostKey == key, ct).ConfigureAwait(false);
        if (host is null)
        {
            return TypedResults.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        host.Resume(now);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "HostResumed",
            "DbHost",
            host.HostKey.Value,
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(new HostDto(host.HostKey.Value, host.MaxConcurrentMigrations, host.ConnectionBudget, host.Paused, host.PauseReason));
    }
}
