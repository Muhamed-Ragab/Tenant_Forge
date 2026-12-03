using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Contracts.Operations;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/audit-events").WithTags("Audit");

        group.MapGet("/", ListAuditEvents).WithName("ListAuditEvents");

        return app;
    }

    private static async Task<Ok<PagedResult<AuditEventDto>>> ListAuditEvents(
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var raw = await db.AuditEvents
            .AsNoTracking()
            .Select(e => new AuditEventDto(
                e.Id.Value,
                e.OccurredAt,
                e.ActorId,
                e.ActorRole,
                e.Action,
                e.SubjectType,
                e.SubjectId,
                e.CorrelationId,
                e.Reason))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var ordered = raw.OrderByDescending(e => e.OccurredAt).ToList();
        var items = ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return TypedResults.Ok(PagedResult<AuditEventDto>.Create(items, normalizedPage, normalizedPageSize, ordered.Count));
    }
}
