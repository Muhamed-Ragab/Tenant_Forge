using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

public sealed class DbHost
{
    private DbHost() { }

    public DbHost(
        HostKey hostKey,
        int maxConcurrentMigrations,
        int connectionBudget,
        DateTimeOffset createdAt,
        long? replicaLagThresholdMs = null)
    {
        if (maxConcurrentMigrations <= 0)
        {
            throw new DomainInvariantException("MaxConcurrentMigrations must be positive.");
        }

        if (connectionBudget <= 0)
        {
            throw new DomainInvariantException("ConnectionBudget must be positive.");
        }

        if (replicaLagThresholdMs is <= 0)
        {
            throw new DomainInvariantException("ReplicaLagThresholdMs must be positive when specified.");
        }

        HostKey = hostKey ?? throw new ArgumentNullException(nameof(hostKey));
        MaxConcurrentMigrations = maxConcurrentMigrations;
        ConnectionBudget = connectionBudget;
        ReplicaLagThresholdMs = replicaLagThresholdMs;
        Paused = false;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public HostKey HostKey { get; private set; } = null!;
    public int MaxConcurrentMigrations { get; private set; }
    public int ConnectionBudget { get; private set; }
    public bool Paused { get; private set; }
    public string? PauseReason { get; private set; }
    public long? ReplicaLagThresholdMs { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Pause(string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainInvariantException("Pause reason is required.");
        }

        Paused = true;
        PauseReason = reason.Trim();
        UpdatedAt = now;
    }

    public void Resume(DateTimeOffset now)
    {
        Paused = false;
        PauseReason = null;
        UpdatedAt = now;
    }
}
