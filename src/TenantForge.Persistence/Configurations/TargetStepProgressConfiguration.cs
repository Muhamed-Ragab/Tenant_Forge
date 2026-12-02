using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class TargetStepProgressConfiguration : IEntityTypeConfiguration<TargetStepProgress>
{
    public void Configure(EntityTypeBuilder<TargetStepProgress> builder)
    {
        builder.ToTable("target_step_progress");

        builder.HasKey(x => new { x.TargetId, x.StepKey });

        builder.Property(x => x.TargetId)
            .HasColumnName("target_id")
            .HasConversion(v => v.Value, v => new TargetId(v));

        builder.HasOne<TenantMigrationTarget>()
            .WithMany()
            .HasForeignKey(x => x.TargetId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.StepKey)
            .HasColumnName("step_key")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.CursorJson).HasColumnName("cursor_json");
        builder.Property(x => x.RowsProcessed).HasColumnName("rows_processed").HasDefaultValue(0L).IsRequired();

        builder.Property(x => x.AttemptId)
            .HasColumnName("attempt_id")
            .HasConversion(
                v => v.HasValue ? (Guid?)v.Value.Value : null,
                v => v.HasValue ? new AttemptId(v.Value) : null);

        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
    }
}
