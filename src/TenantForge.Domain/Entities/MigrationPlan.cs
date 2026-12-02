using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

/// <summary>
/// Immutable, canonical-checksummed migration plan published from CI (Invariant I6).
/// </summary>
public sealed class MigrationPlan
{
    private MigrationPlan() { }

    public MigrationPlan(
        PlanId id,
        PlanVersion version,
        PlanSequence sequence,
        CanonicalChecksum checksum,
        MigrationPhase phase,
        string manifestJson,
        string lintReportJson,
        string sourceProvenanceJson,
        string publishedBy,
        DateTimeOffset publishedAt,
        PlanSequence? requiresSequence = null,
        string? expectedFingerprintsJson = null,
        bool requiresApproval = false)
    {
        if (requiresSequence.HasValue && requiresSequence.Value >= sequence)
        {
            throw new DomainInvariantException("RequiresSequence must be strictly less than Sequence.");
        }

        if (string.IsNullOrWhiteSpace(manifestJson))
        {
            throw new DomainInvariantException("ManifestJson cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(lintReportJson))
        {
            throw new DomainInvariantException("LintReportJson cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(sourceProvenanceJson))
        {
            throw new DomainInvariantException("SourceProvenanceJson cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(publishedBy))
        {
            throw new DomainInvariantException("PublishedBy cannot be empty.");
        }

        Id = id;
        Version = version ?? throw new ArgumentNullException(nameof(version));
        Sequence = sequence;
        RequiresSequence = requiresSequence;
        Checksum = checksum ?? throw new ArgumentNullException(nameof(checksum));
        Phase = phase;
        ManifestJson = manifestJson;
        LintReportJson = lintReportJson;
        ExpectedFingerprintsJson = expectedFingerprintsJson;
        SourceProvenanceJson = sourceProvenanceJson;
        PublishedBy = publishedBy.Trim();
        PublishedAt = publishedAt;
        RequiresApproval = requiresApproval || phase == MigrationPhase.Contract;
    }

    public PlanId Id { get; private set; }
    public PlanVersion Version { get; private set; } = null!;
    public PlanSequence Sequence { get; private set; }
    public PlanSequence? RequiresSequence { get; private set; }
    public CanonicalChecksum Checksum { get; private set; } = null!;
    public MigrationPhase Phase { get; private set; }
    public string ManifestJson { get; private set; } = null!;
    public string LintReportJson { get; private set; } = null!;
    public string? ExpectedFingerprintsJson { get; private set; }
    public string SourceProvenanceJson { get; private set; } = null!;
    public string PublishedBy { get; private set; } = null!;
    public DateTimeOffset PublishedAt { get; private set; }
    public bool RequiresApproval { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }

    public bool IsApproved => !RequiresApproval || !string.IsNullOrWhiteSpace(ApprovedBy);

    public void Approve(string approver, DateTimeOffset approvedAt)
    {
        if (string.IsNullOrWhiteSpace(approver))
        {
            throw new DomainInvariantException("Approver identity is required.");
        }

        var normalizedApprover = approver.Trim();
        if (string.Equals(normalizedApprover, PublishedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainInvariantException(
                "Four-eyes separation of duties violated: publisher cannot approve their own plan.");
        }

        if (!string.IsNullOrWhiteSpace(ApprovedBy))
        {
            throw new DomainInvariantException("Plan has already been approved.");
        }

        ApprovedBy = normalizedApprover;
        ApprovedAt = approvedAt;
    }
}
