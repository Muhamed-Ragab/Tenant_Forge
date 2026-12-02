using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class DbHostConfiguration : IEntityTypeConfiguration<DbHost>
{
    public void Configure(EntityTypeBuilder<DbHost> builder)
    {
        builder.ToTable("db_hosts");

        builder.HasKey(x => x.HostKey);

        builder.Property(x => x.HostKey)
            .HasColumnName("host_key")
            .HasConversion(v => v.Value, v => new HostKey(v))
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(x => x.MaxConcurrentMigrations)
            .HasColumnName("max_concurrent_migrations")
            .IsRequired();

        builder.Property(x => x.ConnectionBudget)
            .HasColumnName("connection_budget")
            .IsRequired();

        builder.Property(x => x.Paused)
            .HasColumnName("paused")
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.PauseReason)
            .HasColumnName("pause_reason");

        builder.Property(x => x.ReplicaLagThresholdMs)
            .HasColumnName("replica_lag_threshold_ms");

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();
    }
}
