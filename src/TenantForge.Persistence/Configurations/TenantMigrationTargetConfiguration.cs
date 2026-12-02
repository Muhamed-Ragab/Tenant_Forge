using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class TenantMigrationTargetConfiguration : IEntityTypeConfiguration<TenantMigrationTarget>
{
    public void Configure(EntityTypeBuilder<TenantMigrationTarget> builder)
    {
        builder.ToTable("tenant_migration_targets");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasConversion(v => v.Value, v => new TargetId(v));

        builder.Property(x => x.MigrationRunId)
            .HasColumnName("migration_run_id")
            .HasConversion(v => v.Value, v => new RunId(v))
            .IsRequired();

        builder.HasOne<MigrationRun>()
            .WithMany()
            .HasForeignKey(x => x.MigrationRunId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.TenantId)
            .HasColumnName("tenant_id")
            .HasConversion(v => v.Value, v => new TenantId(v))
            .IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.HostKey)
            .HasColumnName("host_key")
            .HasConversion(v => v.Value, v => new HostKey(v))
            .HasMaxLength(128)
            .IsRequired();

        builder.HasOne<DbHost>()
            .WithMany()
            .HasForeignKey(x => x.HostKey)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.Ring).HasColumnName("ring").IsRequired();
        builder.Property(x => x.BatchNumber).HasColumnName("batch_number").IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.AttemptCount).HasColumnName("attempt_count").IsRequired();
        builder.Property(x => x.NextEligibleAt).HasColumnName("next_eligible_at").IsRequired();
        builder.Property(x => x.LeaseOwner).HasColumnName("lease_owner");
        builder.Property(x => x.LeaseExpiresAt).HasColumnName("lease_expires_at");

        builder.Property(x => x.LeaseEpoch)
            .HasColumnName("lease_epoch")
            .HasConversion(v => v.Value, v => new LeaseEpoch(v))
            .HasDefaultValue(LeaseEpoch.Zero)
            .IsRequired();

        builder.Property(x => x.CurrentAttemptId)
            .HasColumnName("current_attempt_id")
            .HasConversion(
                v => v.HasValue ? (Guid?)v.Value.Value : null,
                v => v.HasValue ? new AttemptId(v.Value) : null);

        builder.Property(x => x.LastErrorClass)
            .HasColumnName("last_error_class")
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.LastSqlState)
            .HasColumnName("last_sqlstate")
            .HasMaxLength(5);

        builder.Property(x => x.LastErrorSignature).HasColumnName("last_error_signature");
        builder.Property(x => x.SanitizedErrorMessage).HasColumnName("sanitized_error_message");
        builder.Property(x => x.StartedAt).HasColumnName("started_at");
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => new { x.MigrationRunId, x.TenantId })
            .IsUnique()
            .HasDatabaseName("ix_targets_run_tenant_unique");

        builder.HasIndex(x => x.TenantId)
            .IsUnique()
            .HasFilter("status IN ('PreflightChecking', 'Migrating', 'Verifying')")
            .HasDatabaseName("ix_targets_one_inflight_per_tenant");

        builder.HasIndex(x => new { x.MigrationRunId, x.Ring, x.BatchNumber, x.NextEligibleAt })
            .HasFilter("status IN ('Pending', 'BlockedByLock')")
            .HasDatabaseName("ix_targets_claimable");

        builder.HasIndex(x => x.LeaseExpiresAt)
            .HasFilter("status IN ('PreflightChecking', 'Migrating', 'Verifying')")
            .HasDatabaseName("ix_targets_reclaimable");
    }
}
