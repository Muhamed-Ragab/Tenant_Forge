using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Execution;
using TenantForge.Application.Security;
using TenantForge.Persistence;
using TenantForge.Persistence.Coordination;
using TenantForge.Persistence.Outbox;
using TenantForge.Persistence.Rollouts;
using TenantForge.Postgres.Errors;
using TenantForge.Postgres.Execution;
using TenantForge.Postgres.History;
using TenantForge.Postgres.Secrets;
using TenantForge.Worker.Execution;
using TenantForge.Worker.Leases;
using TenantForge.Worker.Loops;
using TenantForge.Worker.Options;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<WorkerOptions>(builder.Configuration.GetSection(WorkerOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddControlPlanePersistence(builder.Configuration);

builder.Services.AddSingleton<ISecretRedactor, RegexAndFieldSecretRedactor>();
builder.Services.AddSingleton<ISqlStateClassifier, PostgresSqlStateClassifier>();
builder.Services.AddSingleton<ISecretProvider>(_ =>
    new EnvironmentSecretProvider(key =>
        builder.Configuration[key]
        ?? builder.Configuration[$"TenantConnections:{key}"]
        ?? builder.Configuration.GetConnectionString(key)));
builder.Services.AddSingleton<ITenantExecutor, TenantTransactionalExecutor>();
builder.Services.AddSingleton<ITenantHistoryReader, TenantHistoryRepository>();
builder.Services.AddSingleton<IOrphanSessionTerminator, PostgresOrphanSessionTerminator>();
builder.Services.AddSingleton<ITargetLeaseStore, PostgresTargetLeaseStore>();
builder.Services.AddSingleton<IRolloutOrchestrator, EfCoreRolloutOrchestrator>();
builder.Services.AddSingleton<IOutboxRepository, EfCoreOutboxRepository>();

builder.Services.AddSingleton<TargetLeaseHeartbeat>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TargetLeaseHeartbeat>());
builder.Services.AddSingleton<TargetExecutionRunner>();
builder.Services.AddHostedService<TargetClaimWorker>();
builder.Services.AddHostedService<LeaseReclaimerWorker>();
builder.Services.AddHostedService<RunReconcilerWorker>();
builder.Services.AddHostedService<OutboxDispatcherWorker>();

var host = builder.Build();

if (builder.Environment.IsDevelopment())
{
    await using var scope = host.Services.CreateAsyncScope();
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ControlPlaneDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();
    await db.Database.EnsureCreatedAsync();
}

await host.RunAsync();
