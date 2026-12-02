using System.Text;
using System.Text.RegularExpressions;
using TenantForge.Domain.Exceptions;

namespace TenantForge.Domain.ValueObjects;

public sealed partial record HostKey
{
    private const int MaxLength = 128;

    public string Value { get; }

    public HostKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainInvariantException("HostKey cannot be empty or whitespace.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength || !HostKeyPattern().IsMatch(trimmed))
        {
            throw new DomainInvariantException(
                $"HostKey '{trimmed}' must be 1..{MaxLength} characters matching [a-zA-Z0-9._-].");
        }

        Value = trimmed;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-zA-Z0-9._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex HostKeyPattern();
}

public sealed partial record TenantSlug
{
    private const int MinLength = 2;
    private const int MaxLength = 63;

    public string Value { get; }

    public TenantSlug(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainInvariantException("TenantSlug cannot be empty or whitespace.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length < MinLength || trimmed.Length > MaxLength || !SlugPattern().IsMatch(trimmed))
        {
            throw new DomainInvariantException(
                $"TenantSlug '{trimmed}' must be {MinLength}..{MaxLength} lowercase alphanumeric/hyphen characters.");
        }

        Value = trimmed;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*[a-z0-9]$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();
}

public sealed partial record SchemaName
{
    private const int MaxUtf8Bytes = 63;

    public string Value { get; }

    public SchemaName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainInvariantException("SchemaName cannot be empty or whitespace.");
        }

        if (Encoding.UTF8.GetByteCount(value) > MaxUtf8Bytes)
        {
            throw new DomainInvariantException($"SchemaName exceeds {MaxUtf8Bytes} UTF-8 bytes.");
        }

        if (!SafeSchemaPattern().IsMatch(value))
        {
            throw new DomainInvariantException(
                "SchemaName must start with a letter or underscore and contain only [a-zA-Z0-9_].");
        }

        Value = value;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-zA-Z_][a-zA-Z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeSchemaPattern();
}

public sealed record PlanVersion
{
    private const int MaxLength = 128;

    public string Value { get; }

    public PlanVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainInvariantException("PlanVersion cannot be empty or whitespace.");
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength || trimmed.Any(char.IsControl))
        {
            throw new DomainInvariantException(
                $"PlanVersion must be 1..{MaxLength} printable characters without control characters.");
        }

        Value = trimmed;
    }

    public override string ToString() => Value;
}

public readonly record struct PlanSequence : IComparable<PlanSequence>
{
    public long Value { get; }

    public PlanSequence(long value)
    {
        if (value <= 0)
        {
            throw new DomainInvariantException($"PlanSequence must be positive, got {value}.");
        }

        Value = value;
    }

    public int CompareTo(PlanSequence other) => Value.CompareTo(other.Value);
    public static bool operator <(PlanSequence left, PlanSequence right) => left.Value < right.Value;
    public static bool operator >(PlanSequence left, PlanSequence right) => left.Value > right.Value;
    public static bool operator <=(PlanSequence left, PlanSequence right) => left.Value <= right.Value;
    public static bool operator >=(PlanSequence left, PlanSequence right) => left.Value >= right.Value;
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed partial record CanonicalChecksum
{
    public string Value { get; }

    public CanonicalChecksum(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainInvariantException("CanonicalChecksum cannot be empty.");
        }

        var normalized = value.Trim().ToLowerInvariant();
        if (!Hex64Pattern().IsMatch(normalized))
        {
            throw new DomainInvariantException("CanonicalChecksum must be a 64-character hex SHA-256 digest.");
        }

        Value = normalized;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Hex64Pattern();
}

public readonly record struct LeaseEpoch : IComparable<LeaseEpoch>
{
    public long Value { get; }

    public static LeaseEpoch Zero => new(0);

    public LeaseEpoch(long value)
    {
        if (value < 0)
        {
            throw new DomainInvariantException($"LeaseEpoch cannot be negative, got {value}.");
        }

        Value = value;
    }

    public LeaseEpoch Increment() => new(checked(Value + 1));

    public int CompareTo(LeaseEpoch other) => Value.CompareTo(other.Value);
    public static bool operator <(LeaseEpoch left, LeaseEpoch right) => left.Value < right.Value;
    public static bool operator >(LeaseEpoch left, LeaseEpoch right) => left.Value > right.Value;
    public static bool operator <=(LeaseEpoch left, LeaseEpoch right) => left.Value <= right.Value;
    public static bool operator >=(LeaseEpoch left, LeaseEpoch right) => left.Value >= right.Value;
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
