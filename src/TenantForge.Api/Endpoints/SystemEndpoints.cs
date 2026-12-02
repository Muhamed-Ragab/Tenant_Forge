using Microsoft.AspNetCore.Http.HttpResults;
using TenantForge.Api.Auth;
using TenantForge.Application.Abstractions;
using TenantForge.Contracts.Operations;

namespace TenantForge.Api.Endpoints;

public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/system").WithTags("System");

        group.MapGet("/kill-switch", GetKillSwitch).WithName("GetKillSwitch");
        group.MapPost("/kill-switch", SetKillSwitch).WithName("SetKillSwitch");

        return app;
    }

    private static async Task<Ok<KillSwitchDto>> GetKillSwitch(
        ISystemControlRepository repo,
        CancellationToken ct)
    {
        var status = await repo.GetKillSwitchAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(new KillSwitchDto(status.Active, status.Reason, status.UpdatedBy, status.UpdatedAt));
    }

    private static async Task<Ok<KillSwitchDto>> SetKillSwitch(
        SetKillSwitchRequest request,
        ISystemControlRepository repo,
        HttpContext http,
        CancellationToken ct)
    {
        await repo.SetKillSwitchAsync(
            request.Active,
            request.Reason,
            RbacPolicies.GetActorId(http),
            ct).ConfigureAwait(false);

        var status = await repo.GetKillSwitchAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(new KillSwitchDto(status.Active, status.Reason, status.UpdatedBy, status.UpdatedAt));
    }
}
