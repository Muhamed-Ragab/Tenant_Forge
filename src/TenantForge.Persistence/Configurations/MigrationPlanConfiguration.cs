using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class MigrationPlanConfiguration : IEntityTypeConfiguration<MigrationPlan>
{
    public void Configure(EntityTypeBuilder<MigrationPlan> builder)
    {
        builder.ToTable("migration_plans");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasConversion(v => v.Value, v => new PlanId(v));

        builder.Property(x => x.Version)
            .HasColumnName("version")
            .HasConversion(v => v.Value, v => new PlanVersion(v))
            .HasMaxLength(128)
            .IsRequired();

        builder.HasIndex(x => x.Version).IsUnique();

        builder.Property(x => x.Sequence)
            .HasColumnName("sequence")
            .HasConversion(v => v.Value, v => new PlanSequence(v))
            .IsRequired();

        builder.HasIndex(x => x.Sequence).IsUnique();

        builder.Property(x => x.RequiresSequence)
            .HasColumnName("requires_sequence")
            .HasConversion(
                v => v.HasValue ? (long?)v.Value.Value : null,
                v => v.HasValue ? new PlanSequence(v.Value) : null);

        builder.Property(x => x.Checksum)
            .HasColumnName("checksum")
            .HasConversion(v => v.Value, v => new CanonicalChecksum(v))
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();

        builder.Property(x => x.Phase)
            .HasColumnName("phase")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.ManifestJson)
            .HasColumnName("manifest_json")
            .IsRequired();

        builder.Property(x => x.LintReportJson)
            .HasColumnName("lint_report_json")
            .IsRequired();

        builder.Property(x => x.ExpectedFingerprintsJson)
            .HasColumnName("expected_fingerprints_json");

        builder.Property(x => x.SourceProvenanceJson)
            .HasColumnName("source_provenance")
            .IsRequired();

        builder.Property(x => x.PublishedBy)
            .HasColumnName("published_by")
            .IsRequired();

        builder.Property(x => x.PublishedAt)
            .HasColumnName("published_at")
            .IsRequired();

        builder.Property(x => x.RequiresApproval)
            .HasColumnName("requires_approval")
            .IsRequired();

        builder.Property(x => x.ApprovedBy)
            .HasColumnName("approved_by");

        builder.Property(x => x.ApprovedAt)
            .HasColumnName("approved_at");
    }
}
