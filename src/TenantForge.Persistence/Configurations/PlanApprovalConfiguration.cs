using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class PlanApprovalConfiguration : IEntityTypeConfiguration<PlanApproval>
{
    public void Configure(EntityTypeBuilder<PlanApproval> builder)
    {
        builder.ToTable("plan_approvals");

        builder.HasKey(x => x.PlanId);

        builder.Property(x => x.PlanId)
            .HasColumnName("plan_id")
            .HasConversion(v => v.Value, v => new PlanId(v));

        builder.HasOne<MigrationPlan>()
            .WithOne()
            .HasForeignKey<PlanApproval>(x => x.PlanId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.ApprovedBy)
            .HasColumnName("approved_by")
            .IsRequired();

        builder.Property(x => x.ApprovedAt)
            .HasColumnName("approved_at")
            .IsRequired();
    }
}
