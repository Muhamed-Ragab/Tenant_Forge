using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Api.Auth;
using TenantForge.Application.Drift;
using TenantForge.Contracts.Operations;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class DriftEndpoints
{
    public static IEndpointRouteBuilder MapDriftEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/drift").WithTags("Drift");

        group.MapGet("/", ListDriftFindings).WithName("ListDriftFindings");
        group.MapPost("/{findingId:guid}/waive", WaiveDriftFinding).WithName("WaiveDriftFinding");

        return app;
    }

    private static async Task<Ok<IReadOnlyList<DriftFindingDto>>> ListDriftFindings(
        ControlPlaneDbContext db,
        CancellationToken ct)
    {
        var list = await db.DriftFindings
            .AsNoTracking()
            .OrderByDescending(d => d.DetectedAt)
            .Take(100)
            .Select(d => new DriftFindingDto(
                d.Id.Value,
                d.TenantId.Value,
                d.Layer.ToString(),
                d.Severity.ToString(),
                d.ObjectReference,
                d.ResolutionStatus.ToString(),
                d.WaiverExpiresAt))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyList<DriftFindingDto>>(list);
    }

    private static async Task<Results<Ok<DriftFindingDto>, ProblemHttpResult>> WaiveDriftFinding(
        Guid findingId,
        WaiveDriftRequest request,
        ControlPlaneDbContext db,
        DriftWaiverService waiverService,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var id = new DriftFindingId(findingId);
        var finding = await db.DriftFindings.SingleOrDefaultAsync(d => d.Id == id, ct).ConfigureAwait(false);
        if (finding is null)
        {
            return TypedResults.Problem("Drift finding not found.", statusCode: 404);
        }

        try
        {
            waiverService.GrantWaiver(
                finding,
                RbacPolicies.GetActorId(http),
                request.Reason,
                request.ExpiresAt,
                request.ApprovedBy);

            db.AuditEvents.Add(new AuditEvent(
                AuditEventId.New(),
                timeProvider.GetUtcNow(),
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                "DriftWaived",
                "DriftFinding",
                finding.Id.ToString(),
                RbacPolicies.GetCorrelationId(http),
                request.Reason));

            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            return TypedResults.Ok(new DriftFindingDto(
                finding.Id.Value,
                finding.TenantId.Value,
                finding.Layer.ToString(),
                finding.Severity.ToString(),
                finding.ObjectReference,
                finding.ResolutionStatus.ToString(),
                finding.WaiverExpiresAt));
        }
        catch (DomainInvariantException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: 403);
        }
    }
}
