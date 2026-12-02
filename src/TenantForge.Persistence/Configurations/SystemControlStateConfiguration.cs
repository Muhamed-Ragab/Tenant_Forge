using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Persistence.Entities;

namespace TenantForge.Persistence.Configurations;

internal sealed class SystemControlStateConfiguration : IEntityTypeConfiguration<SystemControlState>
{
    public void Configure(EntityTypeBuilder<SystemControlState> builder)
    {
        builder.ToTable("system_control");
        builder.HasKey(x => x.Key);
        builder.Property(x => x.Key).HasColumnName("key").HasMaxLength(64);
        builder.Property(x => x.KillSwitchActive).HasColumnName("kill_switch_active").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
    }
}
