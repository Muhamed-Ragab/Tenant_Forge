using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class MigrationRunConfiguration : IEntityTypeConfiguration<MigrationRun>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<MigrationRun> builder)
    {
        builder.ToTable("migration_runs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasConversion(v => v.Value, v => new RunId(v));

        builder.Property(x => x.MigrationPlanId)
            .HasColumnName("migration_plan_id")
            .HasConversion(v => v.Value, v => new PlanId(v))
            .IsRequired();

        builder.HasOne<MigrationPlan>()
            .WithMany()
            .HasForeignKey(x => x.MigrationPlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.CreatedBy)
            .HasColumnName("created_by")
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .HasColumnName("row_version")
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.PausedFromStatus)
            .HasColumnName("paused_from_status")
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.PauseReason)
            .HasColumnName("pause_reason");

        builder.Property(x => x.IncludeNewTenants)
            .HasColumnName("include_new_tenants")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.MaxParallelism)
            .HasColumnName("max_parallelism")
            .IsRequired();

        builder.Property(x => x.TimeoutPolicy)
            .HasColumnName("timeout_policy_json")
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => JsonSerializer.Deserialize<TimeoutPolicy>(v, JsonOptions)!)
            .IsRequired();

        builder.Property(x => x.BreakerPolicy)
            .HasColumnName("breaker_policy_json")
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => JsonSerializer.Deserialize<BreakerPolicy>(v, JsonOptions)!)
            .IsRequired();

        builder.Property(x => x.RolloutPolicy)
            .HasColumnName("rollout_policy_json")
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => JsonSerializer.Deserialize<RolloutPolicy>(v, JsonOptions)!)
            .IsRequired();

        builder.Property(x => x.CanarySoakUntil).HasColumnName("canary_soak_until");
        builder.Property(x => x.CanaryApprovedBy).HasColumnName("canary_approved_by");
        builder.Property(x => x.CanaryApprovedAt).HasColumnName("canary_approved_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.StartedAt).HasColumnName("started_at");
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");
    }
}
