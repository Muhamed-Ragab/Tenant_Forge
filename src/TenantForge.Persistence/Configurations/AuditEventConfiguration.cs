using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Persistence.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("audit_events");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .HasConversion(v => v.Value, v => new AuditEventId(v));

        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(x => x.ActorRole).HasColumnName("actor_role").IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").IsRequired();
        builder.Property(x => x.SubjectType).HasColumnName("subject_type").IsRequired();
        builder.Property(x => x.SubjectId).HasColumnName("subject_id").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason");
        builder.Property(x => x.BeforeStateJson).HasColumnName("before_state_json");
        builder.Property(x => x.AfterStateJson).HasColumnName("after_state_json");
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").IsRequired();
        builder.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key");

        builder.HasIndex(x => new { x.SubjectType, x.SubjectId, x.OccurredAt })
            .IsDescending(false, false, true)
            .HasDatabaseName("ix_audit_events_subject_time");
    }
}
