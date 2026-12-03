using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Api.Auth;
using TenantForge.Application.Abstractions;
using TenantForge.Contracts.Operations;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class TenantEndpoints
{
    public static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tenants").WithTags("Tenants");

        group.MapGet("/", ListTenants).WithName("ListTenants");
        group.MapPost("/", RegisterTenant).WithName("RegisterTenant");
        group.MapPost("/check-connection", CheckTenantConnection).WithName("CheckTenantConnection");
        group.MapDelete("/{tenantId:guid}", RemoveTenant).WithName("RemoveTenant");

        return app;
    }

    private static async Task<Ok<PagedResult<TenantSummaryDto>>> ListTenants(
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var query = db.Tenants.AsNoTracking().OrderBy(t => t.Slug);
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .Select(t => new TenantSummaryDto(
                t.Id.Value,
                t.Slug.Value,
                t.Tier.ToString(),
                t.IsolationMode.ToString(),
                t.Status.ToString(),
                t.HostKey.Value,
                t.SchemaName != null ? t.SchemaName.Value : null,
                t.LastAppliedSequence != null ? t.LastAppliedSequence.Value.Value : null,
                t.UpdatedAt))
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return TypedResults.Ok(PagedResult<TenantSummaryDto>.Create(items, normalizedPage, normalizedPageSize, totalCount));
    }

    private static async Task<Results<Created<TenantSummaryDto>, ProblemHttpResult>> RegisterTenant(
        RegisterTenantRequest request,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        if (!Enum.TryParse<TenantTier>(request.Tier, ignoreCase: true, out var tier))
        {
            return TypedResults.Problem($"Invalid tier '{request.Tier}'.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!Enum.TryParse<IsolationMode>(request.IsolationMode, ignoreCase: true, out var isolationMode))
        {
            return TypedResults.Problem($"Invalid isolation mode '{request.IsolationMode}'.", statusCode: StatusCodes.Status400BadRequest);
        }

        TenantSlug slug;
        HostKey hostKey;
        SchemaName? schemaName;
        try
        {
            slug = new TenantSlug(request.Slug);
            hostKey = new HostKey(request.HostKey);
            schemaName = string.IsNullOrWhiteSpace(request.SchemaName) ? null : new SchemaName(request.SchemaName);
        }
        catch (Exception ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        var hostExists = await db.DbHosts.AsNoTracking().AnyAsync(h => h.HostKey == hostKey, ct).ConfigureAwait(false);
        if (!hostExists)
        {
            return TypedResults.Problem($"Host '{hostKey.Value}' is not registered.", statusCode: StatusCodes.Status400BadRequest);
        }

        var slugExists = await db.Tenants.AsNoTracking().AnyAsync(t => t.Slug == slug, ct).ConfigureAwait(false);
        if (slugExists)
        {
            return TypedResults.Problem($"Tenant '{slug.Value}' already exists.", statusCode: StatusCodes.Status409Conflict);
        }

        var now = timeProvider.GetUtcNow();
        Tenant tenant;
        try
        {
            tenant = new Tenant(
                TenantId.New(),
                slug,
                tier,
                isolationMode,
                request.ConnectionRef,
                hostKey,
                now,
                schemaName,
                TenantStatus.Active,
                request.EstimatedSizeBytes);
        }
        catch (Exception ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }

        db.Tenants.Add(tenant);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "TenantRegistered",
            "Tenant",
            tenant.Id.Value.ToString(),
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        var dto = new TenantSummaryDto(
            tenant.Id.Value,
            tenant.Slug.Value,
            tenant.Tier.ToString(),
            tenant.IsolationMode.ToString(),
            tenant.Status.ToString(),
            tenant.HostKey.Value,
            tenant.SchemaName?.Value,
            tenant.LastAppliedSequence?.Value,
            tenant.UpdatedAt);

        return TypedResults.Created($"/api/v1/tenants/{tenant.Id.Value}", dto);
    }

    private static async Task<Results<Ok<CheckTenantConnectionResponse>, ProblemHttpResult>> CheckTenantConnection(
        CheckTenantConnectionRequest request,
        ITenantConnectionProbe connectionProbe,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ConnectionRef))
        {
            return TypedResults.Problem("ConnectionRef is required.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!Enum.TryParse<IsolationMode>(request.IsolationMode, ignoreCase: true, out var isolationMode))
        {
            return TypedResults.Problem($"Invalid isolation mode '{request.IsolationMode}'.", statusCode: StatusCodes.Status400BadRequest);
        }

        SchemaName? schemaName = null;
        if (!string.IsNullOrWhiteSpace(request.SchemaName))
        {
            try
            {
                schemaName = new SchemaName(request.SchemaName);
            }
            catch (Exception ex)
            {
                return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        }
        else if (isolationMode == IsolationMode.SchemaPerTenant)
        {
            return TypedResults.Problem("SchemaName is required for SchemaPerTenant isolation mode.", statusCode: StatusCodes.Status400BadRequest);
        }

        var result = await connectionProbe
            .CheckAsync(request.ConnectionRef.Trim(), isolationMode.ToString(), schemaName?.Value, ct)
            .ConfigureAwait(false);

        return TypedResults.Ok(new CheckTenantConnectionResponse(
            result.Reachable,
            result.LatencyMs,
            result.ServerVersion,
            result.SchemaExists,
            result.SanitizedError));
    }

    private static async Task<Results<NoContent, NotFound>> RemoveTenant(
        Guid tenantId,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var id = new TenantId(tenantId);
        var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false);
        if (tenant is null)
        {
            return TypedResults.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        db.Tenants.Remove(tenant);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "TenantRemoved",
            "Tenant",
            tenant.Id.Value.ToString(),
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return TypedResults.NoContent();
    }
}
