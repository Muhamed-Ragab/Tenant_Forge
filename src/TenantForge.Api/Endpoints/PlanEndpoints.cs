using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Api.Auth;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Plans;
using TenantForge.Contracts.Operations;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class PlanEndpoints
{
    public static IEndpointRouteBuilder MapPlanEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/plans")
            .WithTags("Plans");

        group.MapGet("/", ListPlans)
            .WithName("ListPlans");
        group.MapGet("/{planId:guid}", GetPlan)
            .WithName("GetPlan");
        group.MapPost("/lint", LintPlan)
            .WithName("LintPlan");
        group.MapPost("/", PublishPlan)
            .WithName("PublishPlan");
        group.MapPost("/{planId:guid}/approve", ApprovePlan)
            .WithName("ApprovePlan");

        return app;
    }

    private static async Task<Ok<PagedResult<PlanSummaryDto>>> ListPlans(
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var approvedPlanIds = await db.PlanApprovals
            .AsNoTracking()
            .Select(a => a.PlanId)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var approvedSet = approvedPlanIds.ToHashSet();

        var query = db.MigrationPlans.AsNoTracking().OrderByDescending(p => p.Sequence);
        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var plans = await query
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var result = plans.Select(p =>
        {
            var lint = JsonSerializer.Deserialize<PlanLintResponse>(p.LintReportJson);
            return new PlanSummaryDto(
                p.Id.Value,
                p.Version.Value,
                p.Sequence.Value,
                p.RequiresSequence?.Value,
                p.Checksum.Value,
                p.Phase.ToString(),
                p.RequiresApproval,
                approvedSet.Contains(p.Id),
                p.PublishedBy,
                p.PublishedAt,
                lint?.Passed ?? true,
                lint?.EstimatedLockRisk.ToString() ?? "Unknown");
        }).ToList();

        return TypedResults.Ok(PagedResult<PlanSummaryDto>.Create(result, normalizedPage, normalizedPageSize, totalCount));
    }

    private static async Task<Results<Ok<PlanDetailDto>, NotFound>> GetPlan(
        Guid planId,
        ControlPlaneDbContext db,
        CancellationToken ct)
    {
        if (planId == Guid.Empty)
        {
            return TypedResults.NotFound();
        }

        var id = new PlanId(planId);
        var plan = await db.MigrationPlans
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == id, ct)
            .ConfigureAwait(false);

        if (plan is null)
        {
            return TypedResults.NotFound();
        }

        var isApproved = await db.PlanApprovals
            .AsNoTracking()
            .AnyAsync(a => a.PlanId == id, ct)
            .ConfigureAwait(false);

        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            AllowOutOfOrderMetadataProperties = true,
        };
        PlanManifestDto manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<PlanManifestDto>(plan.ManifestJson, jsonOptions)
                ?? new PlanManifestDto(plan.Version.Value, PlanPhaseDto.Expand, plan.RequiresSequence?.Value, []);
        }
        catch (JsonException)
        {
            manifest = new PlanManifestDto(plan.Version.Value, PlanPhaseDto.Expand, plan.RequiresSequence?.Value, []);
        }

        PlanLintResponse? lint = null;
        try
        {
            lint = JsonSerializer.Deserialize<PlanLintResponse>(plan.LintReportJson, jsonOptions);
        }
        catch (JsonException)
        {
            // Ignore malformed legacy lint JSON
        }

        return TypedResults.Ok(new PlanDetailDto(
            plan.Id.Value,
            plan.Version.Value,
            plan.Sequence.Value,
            plan.RequiresSequence?.Value,
            plan.Checksum.Value,
            plan.Phase.ToString(),
            plan.RequiresApproval,
            isApproved,
            plan.PublishedBy,
            plan.PublishedAt,
            lint?.Passed ?? true,
            lint?.EstimatedLockRisk.ToString() ?? "Unknown",
            manifest,
            lint));
    }

    private static Ok<PlanLintResponse> LintPlan(
        PlanLintRequest request,
        IPlanLinter linter)
    {
        var checksum = PlanChecksumCalculator.Compute(request.Manifest);
        var report = linter.Lint(request.Manifest);

        var findings = report.Findings
            .Select(f => new PlanLintFindingDto(f.RuleId, f.Severity, f.StepKey, f.Message))
            .ToArray();

        return TypedResults.Ok(new PlanLintResponse(
            report.Passed,
            checksum.Value,
            report.EstimatedLockRisk,
            findings));
    }

    private static async Task<Results<Created<PublishPlanResponse>, ProblemHttpResult>> PublishPlan(
        PublishPlanRequest request,
        IPlanLinter linter,
        ControlPlaneDbContext db,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var report = linter.Lint(request.Manifest);
        if (!report.Passed)
        {
            return TypedResults.Problem("Plan failed lint rules and cannot be published.", statusCode: 400);
        }

        var canonicalJson = CanonicalManifestSerializer.Serialize(request.Manifest);
        var checksum = PlanChecksumCalculator.Compute(request.Manifest);
        var phase = Enum.Parse<MigrationPhase>(request.Manifest.Phase.ToString(), ignoreCase: false);
        var version = new PlanVersion(request.Version);
        var sequence = new PlanSequence(request.Sequence);

        var existing = await db.MigrationPlans
            .AsNoTracking()
            .Where(p => p.Version == version || p.Sequence == sequence)
            .Select(p => new { p.Version, p.Sequence })
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            var conflictField = existing.Version == version
                ? $"version '{request.Version}'"
                : $"sequence {request.Sequence}";
            return TypedResults.Problem(
                $"A migration plan with {conflictField} already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var now = timeProvider.GetUtcNow();

        var plan = new MigrationPlan(
            PlanId.New(),
            version,
            sequence,
            checksum,
            phase,
            canonicalJson,
            JsonSerializer.Serialize(report),
            request.SourceProvenanceJson ?? "{}",
            RbacPolicies.GetActorId(http),
            now,
            request.Manifest.RequiresSequence.HasValue ? new PlanSequence(request.Manifest.RequiresSequence.Value) : null,
            requiresApproval: request.RequiresApproval || phase == MigrationPhase.Contract);

        db.MigrationPlans.Add(plan);
        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "PlanPublished",
            "MigrationPlan",
            plan.Id.ToString(),
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        return TypedResults.Created(
            $"/api/v1/plans/{plan.Id.Value}",
            new PublishPlanResponse(plan.Id.Value, plan.Version.Value, plan.Sequence.Value, plan.Checksum.Value, plan.RequiresApproval));
    }

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> ApprovePlan(
        Guid planId,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => RunEndpoints.ExecuteOpAsync(
            ops.ApprovePlanAsync(
                planId,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);
}
