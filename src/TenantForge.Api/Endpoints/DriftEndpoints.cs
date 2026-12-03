using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Api.Auth;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Drift;
using TenantForge.Contracts.Operations;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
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
        group.MapPost("/scan", ScanDrift).WithName("ScanDrift");
        group.MapPost("/{findingId:guid}/waive", WaiveDriftFinding).WithName("WaiveDriftFinding");

        return app;
    }

    private static async Task<Ok<PagedResult<DriftFindingDto>>> ListDriftFindings(
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var raw = await db.DriftFindings
            .AsNoTracking()
            .Select(d => new
            {
                d.DetectedAt,
                Dto = new DriftFindingDto(
                    d.Id.Value,
                    d.TenantId.Value,
                    d.Layer.ToString(),
                    d.Severity.ToString(),
                    d.ObjectReference,
                    d.ResolutionStatus.ToString(),
                    d.WaiverExpiresAt)
            })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var ordered = raw.OrderByDescending(x => x.DetectedAt).Select(x => x.Dto).ToList();
        var items = ordered
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        return TypedResults.Ok(PagedResult<DriftFindingDto>.Create(items, normalizedPage, normalizedPageSize, ordered.Count));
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

    private static async Task<Ok<DriftScanResultDto>> ScanDrift(
        ControlPlaneDbContext db,
        IDriftDetector driftDetector,
        ISecretProvider secretProvider,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var tenants = await db.Tenants
            .AsNoTracking()
            .Where(t => t.Status == TenantStatus.Active)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var openFindings = await db.DriftFindings
            .AsNoTracking()
            .Where(d => d.ResolutionStatus == DriftResolutionStatus.Open)
            .Select(d => new { d.TenantId, d.Layer, d.ObjectReference })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var existingKeys = openFindings
            .Select(d => (d.TenantId, d.Layer, d.ObjectReference))
            .ToHashSet();

        var now = timeProvider.GetUtcNow();
        var tenantsScanned = 0;
        var newFindingsCount = 0;
        var failedTenantsCount = 0;

        foreach (var tenant in tenants)
        {
            if (string.IsNullOrWhiteSpace(tenant.ConnectionRef))
            {
                continue;
            }

            try
            {
                var connStr = await secretProvider
                    .ResolveConnectionStringAsync(tenant.ConnectionRef, ct)
                    .ConfigureAwait(false);

                var check = await driftDetector
                    .CheckL0HistoryAsync(connStr, tenant.SchemaName?.Value, expectedPreviousSequence: tenant.LastAppliedSequence?.Value, ct)
                    .ConfigureAwait(false);

                tenantsScanned++;

                foreach (var f in check.Findings)
                {
                    var key = (tenant.Id, f.Layer, f.ObjectName);
                    if (!existingKeys.Add(key))
                    {
                        continue;
                    }

                    var detailsJson = JsonSerializer.Serialize(new
                    {
                        summary = f.Summary,
                        expected = f.ExpectedJson,
                        actual = f.ActualJson
                    });

                    db.DriftFindings.Add(new DriftFinding(
                        DriftFindingId.New(),
                        tenant.Id,
                        f.Layer,
                        f.Layer.ToString(),
                        f.Severity,
                        f.ObjectName,
                        detailsJson,
                        now));

                    newFindingsCount++;
                }
            }
            catch
            {
                failedTenantsCount++;
            }
        }

        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "DriftScanned",
            "DriftFleet",
            "fleet",
            RbacPolicies.GetCorrelationId(http),
            $"Scanned {tenantsScanned} tenant(s), found {newFindingsCount} new drift finding(s), {failedTenantsCount} failed."));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return TypedResults.Ok(new DriftScanResultDto(
            tenantsScanned,
            newFindingsCount,
            failedTenantsCount));
    }
}
