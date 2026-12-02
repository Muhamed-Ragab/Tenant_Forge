using TenantForge.Api.Endpoints;
using TenantForge.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddControlPlanePersistence(builder.Configuration);

var app = builder.Build();

app.MapHealthEndpoints();

app.Run();
