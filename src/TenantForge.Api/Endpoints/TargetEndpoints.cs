using Microsoft.AspNetCore.Http.HttpResults;
using TenantForge.Api.Auth;
using TenantForge.Api.Middleware;
using TenantForge.Application.Abstractions;
using TenantForge.Contracts.Operations;

namespace TenantForge.Api.Endpoints;

public static class TargetEndpoints
{
    public static IEndpointRouteBuilder MapTargetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/targets")
            .WithTags("Targets")
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapPost("/{targetId:guid}/retry", RetryTarget).WithName("RetryTarget");
        group.MapPost("/{targetId:guid}/quarantine", QuarantineTarget).WithName("QuarantineTarget");

        return app;
    }

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> RetryTarget(
        Guid targetId,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => RunEndpoints.ExecuteOpAsync(
            ops.RetryTargetAsync(
                targetId,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> QuarantineTarget(
        Guid targetId,
        ReasonRequest request,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => RunEndpoints.ExecuteOpAsync(
            ops.QuarantineTargetAsync(
                targetId,
                request.Reason,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);
}
