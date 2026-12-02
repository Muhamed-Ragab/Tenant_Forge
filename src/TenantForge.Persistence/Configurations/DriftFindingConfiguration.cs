using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class DriftFindingConfiguration : IEntityTypeConfiguration<DriftFinding>
{
    public void Configure(EntityTypeBuilder<DriftFinding> builder)
    {
        builder.ToTable("drift_findings");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasConversion(v => v.Value, v => new DriftFindingId(v));

        builder.Property(x => x.TenantId)
            .HasColumnName("tenant_id")
            .HasConversion(v => v.Value, v => new TenantId(v))
            .IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.MigrationRunId)
            .HasColumnName("migration_run_id")
            .HasConversion(
                v => v.HasValue ? (Guid?)v.Value.Value : null,
                v => v.HasValue ? new RunId(v.Value) : null);

        builder.Property(x => x.TargetId)
            .HasColumnName("target_id")
            .HasConversion(
                v => v.HasValue ? (Guid?)v.Value.Value : null,
                v => v.HasValue ? new TargetId(v.Value) : null);

        builder.Property(x => x.Layer)
            .HasColumnName("layer")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.FindingType).HasColumnName("finding_type").IsRequired();

        builder.Property(x => x.Severity)
            .HasColumnName("severity")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.ObjectReference).HasColumnName("object_reference").IsRequired();
        builder.Property(x => x.DetailsJson).HasColumnName("details_json").IsRequired();

        builder.Property(x => x.ResolutionStatus)
            .HasColumnName("resolution_status")
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(x => x.WaiverReason).HasColumnName("waiver_reason");
        builder.Property(x => x.WaivedBy).HasColumnName("waived_by");
        builder.Property(x => x.WaiverApprovedBy).HasColumnName("waiver_approved_by");
        builder.Property(x => x.WaiverExpiresAt).HasColumnName("waiver_expires_at");
        builder.Property(x => x.DetectedAt).HasColumnName("detected_at").IsRequired();
        builder.Property(x => x.ResolvedAt).HasColumnName("resolved_at");

        builder.HasIndex(x => new { x.TenantId, x.ResolutionStatus })
            .HasDatabaseName("ix_drift_findings_tenant_resolution");
    }
}
