using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

public sealed class Tenant
{
    private Tenant() { }

    public Tenant(
        TenantId id,
        TenantSlug slug,
        TenantTier tier,
        IsolationMode isolationMode,
        string connectionRef,
        HostKey hostKey,
        DateTimeOffset createdAt,
        SchemaName? schemaName = null,
        TenantStatus status = TenantStatus.Active,
        long? estimatedSizeBytes = null)
    {
        if (string.IsNullOrWhiteSpace(connectionRef))
        {
            throw new DomainInvariantException("ConnectionRef cannot be empty.");
        }

        if (isolationMode == IsolationMode.SchemaPerTenant && schemaName is null)
        {
            throw new DomainInvariantException("SchemaName is required for SchemaPerTenant isolation mode.");
        }

        if (estimatedSizeBytes is < 0)
        {
            throw new DomainInvariantException("EstimatedSizeBytes cannot be negative.");
        }

        Id = id;
        Slug = slug ?? throw new ArgumentNullException(nameof(slug));
        Tier = tier;
        IsolationMode = isolationMode;
        Status = status;
        ConnectionRef = connectionRef.Trim();
        SchemaName = schemaName;
        HostKey = hostKey ?? throw new ArgumentNullException(nameof(hostKey));
        EstimatedSizeBytes = estimatedSizeBytes;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public TenantId Id { get; private set; }
    public TenantSlug Slug { get; private set; } = null!;
    public TenantTier Tier { get; private set; }
    public IsolationMode IsolationMode { get; private set; }
    public TenantStatus Status { get; private set; }
    public string ConnectionRef { get; private set; } = null!;
    public SchemaName? SchemaName { get; private set; }
    public HostKey HostKey { get; private set; } = null!;
    public string? MaintenanceWindowJson { get; private set; }
    public long? EstimatedSizeBytes { get; private set; }
    public PlanSequence? LastAppliedSequence { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void UpdateLastAppliedSequence(PlanSequence sequence, DateTimeOffset now)
    {
        if (LastAppliedSequence.HasValue && sequence < LastAppliedSequence.Value)
        {
            throw new DomainInvariantException("LastAppliedSequence cannot move backwards.");
        }

        LastAppliedSequence = sequence;
        UpdatedAt = now;
    }

    public void Suspend(DateTimeOffset now)
    {
        if (Status == TenantStatus.Decommissioned)
        {
            throw new DomainInvariantException("Cannot suspend a decommissioned tenant.");
        }

        Status = TenantStatus.Suspended;
        UpdatedAt = now;
    }

    public void Reactivate(PlanSequence? requiredFleetSequence, DateTimeOffset now)
    {
        if (Status == TenantStatus.Decommissioned)
        {
            throw new DomainInvariantException("Cannot reactivate a decommissioned tenant.");
        }

        if (requiredFleetSequence.HasValue &&
            (!LastAppliedSequence.HasValue || LastAppliedSequence.Value < requiredFleetSequence.Value))
        {
            throw new DomainInvariantException("Tenant cannot be reactivated until catch-up migrations complete.");
        }

        Status = TenantStatus.Active;
        UpdatedAt = now;
    }

    public void Decommission(DateTimeOffset now)
    {
        Status = TenantStatus.Decommissioned;
        UpdatedAt = now;
    }
}
