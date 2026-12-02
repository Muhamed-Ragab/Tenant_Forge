using Microsoft.EntityFrameworkCore;
using TenantForge.Domain.Entities;
using TenantForge.Persistence.Entities;

namespace TenantForge.Persistence;

public sealed class ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options) : DbContext(options)
{
    public DbSet<DbHost> DbHosts => Set<DbHost>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<MigrationPlan> MigrationPlans => Set<MigrationPlan>();
    public DbSet<PlanApproval> PlanApprovals => Set<PlanApproval>();
    public DbSet<MigrationRun> MigrationRuns => Set<MigrationRun>();
    public DbSet<TenantMigrationTarget> TenantMigrationTargets => Set<TenantMigrationTarget>();
    public DbSet<TargetStepProgress> TargetStepProgress => Set<TargetStepProgress>();
    public DbSet<DriftFinding> DriftFindings => Set<DriftFinding>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<SystemControlState> SystemControlStates => Set<SystemControlState>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ControlPlaneDbContext).Assembly);
    }
}
