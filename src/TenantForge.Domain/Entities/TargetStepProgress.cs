using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Domain.Entities;

public sealed class TargetStepProgress
{
    private TargetStepProgress() { }

    public TargetStepProgress(
        TargetId targetId,
        string stepKey,
        DateTimeOffset updatedAt)
    {
        if (string.IsNullOrWhiteSpace(stepKey))
        {
            throw new DomainInvariantException("StepKey cannot be empty.");
        }

        TargetId = targetId;
        StepKey = stepKey.Trim();
        Status = StepProgressStatus.Pending;
        RowsProcessed = 0;
        UpdatedAt = updatedAt;
    }

    public TargetId TargetId { get; private set; }
    public string StepKey { get; private set; } = null!;
    public StepProgressStatus Status { get; private set; }
    public string? CursorJson { get; private set; }
    public long RowsProcessed { get; private set; }
    public AttemptId? AttemptId { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void RecordProgress(
        StepProgressStatus status,
        AttemptId attemptId,
        long rowsProcessed,
        string? cursorJson,
        DateTimeOffset now)
    {
        if (rowsProcessed < 0)
        {
            throw new DomainInvariantException("RowsProcessed cannot be negative.");
        }

        Status = status;
        AttemptId = attemptId;
        RowsProcessed = rowsProcessed;
        CursorJson = cursorJson;
        UpdatedAt = now;
    }
}
