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
        group.MapPost("/", RegisterHost).WithName("RegisterHost");
        group.MapPost("/{hostKey}/pause", PauseHost).WithName("PauseHost");
        group.MapPost("/{hostKey}/resume", ResumeHost).WithName("ResumeHost");
        group.MapDelete("/{hostKey}", RemoveHost).WithName("RemoveHost");

        return app;
    }

    private static async Task<Ok<PagedResult<HostDto>>> ListHosts(
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var query = db.DbHosts.AsNoTracking().OrderBy(h => h.HostKey);
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(h => new HostDto(
                h.HostKey.Value,
                h.MaxConcurrentMigrations,
                h.ConnectionBudget,
                h.Paused,
                h.PauseReason))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return TypedResults.Ok(PagedResult<HostDto>.Create(items, normalizedPage, normalizedPageSize, totalCount));
    }

    private static async Task<Results<Created<HostDto>, ProblemHttpResult>> RegisterHost(
        RegisterHostRequest request,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.HostKey))
        {
            return TypedResults.Problem("HostKey is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        HostKey key;
        try
        {
            key = new HostKey(request.HostKey);
        }
        catch (Exception ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        var exists = await db.DbHosts.AsNoTracking().AnyAsync(h => h.HostKey == key, ct).ConfigureAwait(false);
        if (exists)
        {
            return TypedResults.Problem($"Host '{key.Value}' is already registered.", statusCode: StatusCodes.Status409Conflict);
        }

        var now = timeProvider.GetUtcNow();
        DbHost host;
        try
        {
            host = new DbHost(
                key,
                request.MaxConcurrentMigrations,
                request.ConnectionBudget,
                now,
                request.ReplicaLagThresholdMs);
        }
        catch (Exception ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        db.DbHosts.Add(host);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "HostRegistered",
            "DbHost",
            host.HostKey.Value,
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var dto = new HostDto(
            host.HostKey.Value,
            host.MaxConcurrentMigrations,
            host.ConnectionBudget,
            host.Paused,
            host.PauseReason);

        return TypedResults.Created($"/api/v1/hosts/{host.HostKey.Value}", dto);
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

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> RemoveHost(
        string hostKey,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        HostKey key;
        try
        {
            key = new HostKey(hostKey);
        }
        catch (Exception ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        var host = await db.DbHosts.SingleOrDefaultAsync(h => h.HostKey == key, ct).ConfigureAwait(false);
        if (host is null)
        {
            return TypedResults.NotFound();
        }

        var hasTenants = await db.Tenants.AsNoTracking().AnyAsync(t => t.HostKey == key, ct).ConfigureAwait(false);
        if (hasTenants)
        {
            return TypedResults.Problem(
                $"Host '{key.Value}' still has registered tenants. Remove or reassign them first.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var now = timeProvider.GetUtcNow();
        db.DbHosts.Remove(host);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "HostRemoved",
            "DbHost",
            host.HostKey.Value,
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
