using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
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

        group.MapPost("/lint", LintPlan)
            .WithName("LintPlan");
        group.MapPost("/", PublishPlan)
            .WithName("PublishPlan");
        group.MapPost("/{planId:guid}/approve", ApprovePlan)
            .WithName("ApprovePlan");

        return app;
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
        var now = timeProvider.GetUtcNow();

        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion(request.Version),
            new PlanSequence(request.Sequence),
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
