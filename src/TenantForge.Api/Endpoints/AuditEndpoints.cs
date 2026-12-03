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

    private static async Task<Ok<IReadOnlyList<AuditEventDto>>> ListAuditEvents(
        ControlPlaneDbContext db,
        CancellationToken ct)
    {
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

        var events = raw
            .OrderByDescending(e => e.OccurredAt)
            .Take(100)
            .ToList();

        return TypedResults.Ok<IReadOnlyList<AuditEventDto>>(events);
    }
}
