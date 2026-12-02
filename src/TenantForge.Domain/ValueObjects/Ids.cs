using TenantForge.Domain.Exceptions;

namespace TenantForge.Domain.ValueObjects;

public readonly record struct TenantId
{
    public Guid Value { get; }

    public TenantId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("TenantId cannot be empty.");
        }

        Value = value;
    }

    public static TenantId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}

public readonly record struct PlanId
{
    public Guid Value { get; }

    public PlanId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("PlanId cannot be empty.");
        }

        Value = value;
    }

    public static PlanId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}

public readonly record struct RunId
{
    public Guid Value { get; }

    public RunId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("RunId cannot be empty.");
        }

        Value = value;
    }

    public static RunId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}

public readonly record struct TargetId
{
    public Guid Value { get; }

    public TargetId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("TargetId cannot be empty.");
        }

        Value = value;
    }

    public static TargetId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}

public readonly record struct AttemptId
{
    public Guid Value { get; }

    public AttemptId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("AttemptId cannot be empty.");
        }

        Value = value;
    }

    public static AttemptId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}

public readonly record struct DriftFindingId
{
    public Guid Value { get; }

    public DriftFindingId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("DriftFindingId cannot be empty.");
        }

        Value = value;
    }

    public static DriftFindingId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}

public readonly record struct AuditEventId
{
    public Guid Value { get; }

    public AuditEventId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainInvariantException("AuditEventId cannot be empty.");
        }

        Value = value;
    }

    public static AuditEventId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
