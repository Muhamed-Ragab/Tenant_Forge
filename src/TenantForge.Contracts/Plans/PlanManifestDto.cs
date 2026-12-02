using System.Text.Json.Serialization;

namespace TenantForge.Contracts.Plans;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlanPhaseDto
{
    Expand,
    Backfill,
    Contract
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LintSeverityDto
{
    Error,
    Warning,
    Info
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LockRiskLevelDto
{
    Low,
    Medium,
    High
}

public sealed record PlanManifestDto(
    string Version,
    PlanPhaseDto Phase,
    long? RequiresSequence,
    IReadOnlyList<PlanStepDto> Steps,
    int? LockTimeoutMs = null,
    int? StatementTimeoutMs = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(AddColumnStep), "AddColumn")]
[JsonDerivedType(typeof(AddIndexConcurrentlyStep), "AddIndexConcurrently")]
[JsonDerivedType(typeof(AddConstraintNotValidStep), "AddConstraintNotValid")]
[JsonDerivedType(typeof(ValidateConstraintStep), "ValidateConstraint")]
[JsonDerivedType(typeof(SetNotNullStep), "SetNotNull")]
[JsonDerivedType(typeof(BackfillStep), "Backfill")]
[JsonDerivedType(typeof(DropColumnStep), "DropColumn")]
[JsonDerivedType(typeof(DropTableStep), "DropTable")]
[JsonDerivedType(typeof(RawSqlStep), "RawSql")]
public abstract record PlanStepDto(
    string Key,
    bool Transactional,
    string? Table = null,
    bool Idempotent = true);

public sealed record AddColumnStep(
    string Key,
    string Table,
    string Column,
    string SqlType,
    bool Nullable = true,
    string? DefaultExpression = null,
    bool Transactional = true,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record AddIndexConcurrentlyStep(
    string Key,
    string Table,
    string IndexName,
    string Sql,
    bool Transactional = false,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record AddConstraintNotValidStep(
    string Key,
    string Table,
    string ConstraintName,
    string ConstraintDefinition,
    bool NotValid = true,
    bool Transactional = true,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record ValidateConstraintStep(
    string Key,
    string Table,
    string ConstraintName,
    bool Transactional = true,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record SetNotNullStep(
    string Key,
    string Table,
    string Column,
    bool HasValidatedCheckConstraint = true,
    bool Transactional = true,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record BackfillStep(
    string Key,
    string Table,
    string SqlTemplate,
    int BatchSize = 1000,
    bool Transactional = false,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record DropColumnStep(
    string Key,
    string Table,
    string Column,
    bool Transactional = true,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record DropTableStep(
    string Key,
    string Table,
    bool Transactional = true,
    bool Idempotent = true)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record RawSqlStep(
    string Key,
    string Sql,
    bool Transactional = true,
    string? Table = null,
    bool Idempotent = false,
    bool Acknowledged = false,
    string? AcknowledgementReason = null,
    bool ExplicitApprovalForHeavyLock = false)
    : PlanStepDto(Key, Transactional, Table, Idempotent);

public sealed record PlanLintRequest(PlanManifestDto Manifest);

public sealed record PlanLintFindingDto(
    string RuleId,
    LintSeverityDto Severity,
    string StepKey,
    string Message);

public sealed record PlanLintResponse(
    bool Passed,
    string CanonicalChecksum,
    LockRiskLevelDto EstimatedLockRisk,
    IReadOnlyList<PlanLintFindingDto> Findings);

public sealed record DryRunTargetEstimateDto(
    Guid TenantId,
    string TenantSlug,
    bool L0HistoryOk,
    bool L1PreconditionsOk,
    LockRiskLevelDto EstimatedLockRisk,
    TimeSpan EstimatedDuration,
    IReadOnlyList<string> Blockers);

public sealed record DryRunEstimateDto(
    string PlanVersion,
    string CanonicalChecksum,
    bool IsEstimate,
    string Disclaimer,
    IReadOnlyList<DryRunTargetEstimateDto> Targets);
