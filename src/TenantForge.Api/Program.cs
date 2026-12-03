using TenantForge.Api.Auth;
using TenantForge.Api.Endpoints;
using TenantForge.Api.Middleware;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Drift;
using TenantForge.Application.Plans;
using TenantForge.Application.Rollouts;
using TenantForge.Application.Security;
using TenantForge.Application.Tenants;
using TenantForge.Persistence;
using TenantForge.Persistence.Operations;
using TenantForge.Persistence.System;
using TenantForge.Postgres.Connections;
using TenantForge.Postgres.Linting;
using TenantForge.Postgres.Secrets;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<InvalidJsonPayloadExceptionHandler>();
builder.Services.AddAuthorization(RbacPolicies.Configure);
builder.Services.AddOpenApi();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://127.0.0.1:5173"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("DashboardCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("ETag");
    });
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ISecretRedactor, RegexAndFieldSecretRedactor>();
builder.Services.AddSingleton<ISecretProvider>(_ =>
    new EnvironmentSecretProvider(key =>
        builder.Configuration[key]
        ?? builder.Configuration[$"TenantConnections:{key}"]
        ?? builder.Configuration.GetConnectionString(key)));
builder.Services.AddSingleton<ITenantConnectionProbe, PostgresTenantConnectionProbe>();
builder.Services.AddSingleton<IPlanLinter, PostgresPlanLinter>();
builder.Services.AddSingleton<IDriftDetector>(_ => new TenantForge.Postgres.Drift.PostgresDriftDetector());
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

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();
app.UseCors("DashboardCors");
app.MapOpenApi();

app.MapHealthEndpoints();
app.MapPlanEndpoints();
app.MapRunEndpoints();
app.MapRunStreamEndpoints();
app.MapTargetEndpoints();
app.MapDriftEndpoints();
app.MapHostEndpoints();
app.MapTenantEndpoints();
app.MapAuditEndpoints();
app.MapSystemEndpoints();

app.Run();

internal sealed class DefaultAppVersionAssertion : IAppVersionAssertion
{
    public Task<bool> AreLegacyAppVersionsRetiredAsync(string planVersion, CancellationToken cancellationToken = default)
        => Task.FromResult(true);
}
