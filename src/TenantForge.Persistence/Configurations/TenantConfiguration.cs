using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasConversion(v => v.Value, v => new TenantId(v));

        builder.Property(x => x.Slug)
            .HasColumnName("slug")
            .HasConversion(v => v.Value, v => new TenantSlug(v))
            .HasMaxLength(63)
            .IsRequired();

        builder.HasIndex(x => x.Slug).IsUnique();

        builder.Property(x => x.Tier)
            .HasColumnName("tier")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.IsolationMode)
            .HasColumnName("isolation_mode")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ConnectionRef)
            .HasColumnName("connection_ref")
            .IsRequired();

        builder.Property(x => x.SchemaName)
            .HasColumnName("schema_name")
            .HasConversion(
                v => v == null ? null : v.Value,
                v => v == null ? null : new SchemaName(v))
            .HasMaxLength(63);

        builder.Property(x => x.HostKey)
            .HasColumnName("host_key")
            .HasConversion(v => v.Value, v => new HostKey(v))
            .HasMaxLength(128)
            .IsRequired();

        builder.HasOne<DbHost>()
            .WithMany()
            .HasForeignKey(x => x.HostKey)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.MaintenanceWindowJson)
            .HasColumnName("maintenance_window");

        builder.Property(x => x.EstimatedSizeBytes)
            .HasColumnName("estimated_size_bytes");

        builder.Property(x => x.LastAppliedSequence)
            .HasColumnName("last_applied_sequence")
            .HasConversion(
                v => v.HasValue ? (long?)v.Value.Value : null,
                v => v.HasValue ? new PlanSequence(v.Value) : null);

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .IsRequired();
    }
}
