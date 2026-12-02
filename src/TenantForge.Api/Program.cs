using TenantForge.Api.Auth;
using TenantForge.Api.Endpoints;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Drift;
using TenantForge.Application.Plans;
using TenantForge.Application.Rollouts;
using TenantForge.Application.Security;
using TenantForge.Application.Tenants;
using TenantForge.Persistence;
using TenantForge.Persistence.Operations;
using TenantForge.Persistence.System;
using TenantForge.Postgres.Linting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddAuthorization(RbacPolicies.Configure);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ISecretRedactor, RegexAndFieldSecretRedactor>();
builder.Services.AddSingleton<IPlanLinter, PostgresPlanLinter>();
builder.Services.AddSingleton<DryRunService>();
builder.Services.AddSingleton<DriftWaiverService>();
builder.Services.AddSingleton<TenantLifecycleService>();
builder.Services.AddSingleton<IAppVersionAssertion, DefaultAppVersionAssertion>();
builder.Services.AddSingleton<RunCreationValidator>();

builder.Services.AddControlPlanePersistence(builder.Configuration);
builder.Services.AddSingleton<IOperationsService, EfCoreOperationsService>();
builder.Services.AddSingleton<ISystemControlRepository, EfCoreSystemControlRepository>();
builder.Services.AddSingleton<IIdempotencyStore, EfCoreIdempotencyStore>();

var app = builder.Build();

app.UseExceptionHandler();

app.MapHealthEndpoints();
app.MapPlanEndpoints();
app.MapRunEndpoints();
app.MapRunStreamEndpoints();
app.MapTargetEndpoints();
app.MapDriftEndpoints();
app.MapHostEndpoints();
app.MapSystemEndpoints();

app.Run();

internal sealed class DefaultAppVersionAssertion : IAppVersionAssertion
{
    public Task<bool> AreLegacyAppVersionsRetiredAsync(string planVersion, CancellationToken cancellationToken = default)
        => Task.FromResult(true);
}
