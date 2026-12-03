using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TenantForge.Api.Endpoints;
using TenantForge.Api.Middleware;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Plans;
using TenantForge.Application.Rollouts;
using TenantForge.Application.Security;
using TenantForge.Contracts.Operations;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;
using TenantForge.Persistence.Operations;
using TenantForge.Persistence.System;
using TenantForge.Postgres.Connections;
using TenantForge.Postgres.Linting;
using TenantForge.Postgres.Secrets;

namespace TenantForge.Tests.Integration;

public sealed class DashboardApiEndpointsTests : IAsyncLifetime
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private SqliteConnection _connection = null!;
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development"
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<InvalidJsonPayloadExceptionHandler>();
        builder.Services.AddAuthorization();
        builder.Services.AddCors(options =>
        {
            options.AddPolicy("DashboardCors", policy =>
            {
                policy.WithOrigins("http://localhost:5173")
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .WithExposedHeaders("ETag");
            });
        });
        builder.Services.AddOpenApi();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ISecretRedactor, RegexAndFieldSecretRedactor>();
        builder.Services.AddSingleton<ISecretProvider>(_ =>
            new EnvironmentSecretProvider(key => key switch
            {
                "kv://tenantforge/test/bad-pw" => "Host=127.0.0.1;Port=1;Database=tenantforge;Username=tf;Password=super_secret_canary_pw",
                _ => null
            }));
        builder.Services.AddSingleton<ITenantConnectionProbe, PostgresTenantConnectionProbe>();
        builder.Services.AddSingleton<IPlanLinter, PostgresPlanLinter>();
        builder.Services.AddSingleton<IAppVersionAssertion, TestAppVersionAssertion>();
        builder.Services.AddSingleton<RunCreationValidator>();
        builder.Services.AddSingleton<IOperationsService, EfCoreOperationsService>();
        builder.Services.AddSingleton<IIdempotencyStore, EfCoreIdempotencyStore>();
        builder.Services.AddDbContextFactory<ControlPlaneDbContext>(opts => opts.UseSqlite(_connection));
        builder.Services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<ControlPlaneDbContext>>().CreateDbContext());

        _app = builder.Build();
        _app.UseExceptionHandler();
        _app.UseCors("DashboardCors");
        _app.MapOpenApi();
        _app.MapPlanEndpoints();
        _app.MapRunEndpoints();
        _app.MapTenantEndpoints();
        _app.MapAuditEndpoints();

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();
            await db.Database.EnsureCreatedAsync();
            await SeedAsync(db);
        }

        await _app.StartAsync();
        _client = new HttpClient { BaseAddress = new Uri(_app.Urls.First()) };
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static async Task SeedAsync(ControlPlaneDbContext db)
    {
        var hostKey = new HostKey("pg-host-a");
        db.DbHosts.Add(new DbHost(hostKey, 4, 20, BaseTime));

        var tenant = new Tenant(
            TenantId.New(),
            new TenantSlug("acme-alpha"),
            TenantTier.Standard,
            IsolationMode.SchemaPerTenant,
            "secret://vault/pg-host-a/acme-secret-ref",
            hostKey,
            BaseTime,
            new SchemaName("tenant_acme"));
        db.Tenants.Add(tenant);

        var plan = new MigrationPlan(
            PlanId.New(),
            new PlanVersion("2026.12.01.1"),
            new PlanSequence(1),
            new CanonicalChecksum(new string('a', 64)),
            MigrationPhase.Expand,
            "{}",
            "{\"passed\":true,\"checksum\":\"" + new string('a', 64) + "\",\"estimatedLockRisk\":0,\"findings\":[]}",
            "{}",
            "ci-bot",
            BaseTime);
        db.MigrationPlans.Add(plan);

        var run = new MigrationRun(
            RunId.New(),
            plan.Id,
            "operator-1",
            4,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            BaseTime);
        run.StartCanary(true, true, true, false, 1, BaseTime);
        db.MigrationRuns.Add(run);

        db.TenantMigrationTargets.Add(new TenantMigrationTarget(
            TargetId.New(),
            run.Id,
            tenant.Id,
            hostKey,
            ring: 0,
            batchNumber: 0,
            BaseTime,
            BaseTime));

        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            BaseTime,
            "operator-1",
            "Operator",
            "RunCreated",
            "MigrationRun",
            run.Id.ToString(),
            "corr-1"));

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task ListEndpoints_ReturnExpectedDtos_AndNeverLeakConnectionRef()
    {
        var plansResp = await _client.GetAsync("/api/v1/plans");
        var plansBody = await plansResp.Content.ReadAsStringAsync();
        Assert.True(plansResp.IsSuccessStatusCode, $"GET /api/v1/plans failed: {plansResp.StatusCode} {plansBody}");
        var plans = JsonSerializer.Deserialize<PagedResult<PlanSummaryDto>>(plansBody, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(plans);
        Assert.Single(plans.Items);
        Assert.Equal("2026.12.01.1", plans.Items[0].Version);

        var runs = await _client.GetFromJsonAsync<PagedResult<RunStatusDto>>("/api/v1/runs");
        Assert.NotNull(runs);
        Assert.Single(runs.Items);
        Assert.Equal(1, runs.Items[0].TotalTargets);

        var targets = await _client.GetFromJsonAsync<PagedResult<RunTargetDto>>($"/api/v1/runs/{runs.Items[0].RunId}/targets");
        Assert.NotNull(targets);
        Assert.Single(targets.Items);
        Assert.Equal("acme-alpha", targets.Items[0].TenantSlug);

        var tenantsRaw = await _client.GetStringAsync("/api/v1/tenants");
        Assert.DoesNotContain("acme-secret-ref", tenantsRaw, StringComparison.OrdinalIgnoreCase);
        var tenants = JsonSerializer.Deserialize<PagedResult<TenantSummaryDto>>(tenantsRaw, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(tenants);
        Assert.Single(tenants.Items);
        Assert.Equal("acme-alpha", tenants.Items[0].Slug);

        var audit = await _client.GetFromJsonAsync<PagedResult<AuditEventDto>>("/api/v1/audit-events");
        Assert.NotNull(audit);
        Assert.Single(audit.Items);
        Assert.Equal("RunCreated", audit.Items[0].Action);
    }

    [Fact]
    public async Task OpenApiAndCorsHeaders_AreExposedForDashboard()
    {
        var openApiResponse = await _client.GetAsync("/openapi/v1.json");
        var openApiJson = await openApiResponse.Content.ReadAsStringAsync();
        Assert.True(openApiResponse.StatusCode == HttpStatusCode.OK, $"GET /openapi/v1.json failed: {openApiResponse.StatusCode} {openApiJson}");
        Assert.Contains("/api/v1/runs", openApiJson);

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/runs");
        preflight.Headers.Add("Origin", "http://localhost:5173");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");

        var corsResponse = await _client.SendAsync(preflight);
        Assert.True(corsResponse.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins));
        Assert.Contains("http://localhost:5173", origins);
    }

    [Fact]
    public async Task LintPlan_ValidManifest_ReturnsOk_AndMalformedDiscriminator_ReturnsBadRequest()
    {
        var validPayload = new
        {
            manifest = new
            {
                version = "2026.12.02.1",
                phase = "Expand",
                requiresSequence = (long?)null,
                steps = new object[]
                {
                    new
                    {
                        type = "AddColumn",
                        key = "add_audit_col",
                        table = "orders",
                        column = "correlation_id",
                        sqlType = "text",
                        nullable = true,
                        transactional = true,
                        idempotent = true
                    }
                }
            }
        };

        var validResp = await _client.PostAsJsonAsync("/api/v1/plans/lint", validPayload);
        var validBody = await validResp.Content.ReadAsStringAsync();
        Assert.True(validResp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK, got {validResp.StatusCode}: {validBody}");

        var invalidPayload = new
        {
            manifest = new
            {
                version = "2026.12.02.1",
                sequence = 1,
                phase = "Expand",
                steps = new object[]
                {
                    new
                    {
                        stepKey = "add_audit_col",
                        kind = "AddNullableColumn",
                        transactional = true,
                        table = "orders",
                        column = "correlation_id",
                        sqlType = "text"
                    }
                }
            }
        };

        var invalidResp = await _client.PostAsJsonAsync("/api/v1/plans/lint", invalidPayload);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResp.StatusCode);
    }

    [Fact]
    public async Task CheckTenantConnection_ValidatesRequest_AndRedactsErrors()
    {
        var emptyRefResp = await _client.PostAsJsonAsync("/api/v1/tenants/check-connection", new
        {
            connectionRef = "   ",
            isolationMode = "DatabasePerTenant"
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyRefResp.StatusCode);

        var missingSchemaResp = await _client.PostAsJsonAsync("/api/v1/tenants/check-connection", new
        {
            connectionRef = "kv://tenantforge/test/missing",
            isolationMode = "SchemaPerTenant"
        });
        Assert.Equal(HttpStatusCode.BadRequest, missingSchemaResp.StatusCode);

        var missingSecretResp = await _client.PostAsJsonAsync("/api/v1/tenants/check-connection", new
        {
            connectionRef = "kv://tenantforge/test/missing",
            isolationMode = "SchemaPerTenant",
            schemaName = "tenant_acme"
        });
        Assert.Equal(HttpStatusCode.OK, missingSecretResp.StatusCode);
        var missingResult = await missingSecretResp.Content.ReadFromJsonAsync<CheckTenantConnectionResponse>();
        Assert.NotNull(missingResult);
        Assert.False(missingResult.Reachable);
        Assert.False(string.IsNullOrWhiteSpace(missingResult.SanitizedError));

        var unreachableResp = await _client.PostAsJsonAsync("/api/v1/tenants/check-connection", new
        {
            connectionRef = "kv://tenantforge/test/bad-pw",
            isolationMode = "DatabasePerTenant"
        });
        Assert.Equal(HttpStatusCode.OK, unreachableResp.StatusCode);
        var unreachableResult = await unreachableResp.Content.ReadFromJsonAsync<CheckTenantConnectionResponse>();
        Assert.NotNull(unreachableResult);
        Assert.False(unreachableResult.Reachable);
        Assert.DoesNotContain("super_secret_canary_pw", unreachableResult.SanitizedError ?? string.Empty, StringComparison.Ordinal);
    }

    private sealed class TestAppVersionAssertion : IAppVersionAssertion
    {
        public Task<bool> AreLegacyAppVersionsRetiredAsync(string planVersion, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }
}
