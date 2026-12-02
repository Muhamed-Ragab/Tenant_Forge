namespace TenantForge.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => TypedResults.Ok(new HealthStatusResponse("ok")))
            .WithName("GetHealth")
            .WithTags("Health");

        return app;
    }

    public sealed record HealthStatusResponse(string Status);
}
