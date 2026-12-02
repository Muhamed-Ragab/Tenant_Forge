namespace TenantForge.Domain.Enums;

public enum IsolationMode
{
    SchemaPerTenant = 1,
    DatabasePerTenant = 2
}

public enum TenantStatus
{
    Active = 1,
    Suspended = 2,
    Decommissioned = 3,
    Adopting = 4
}

public enum TenantTier
{
    Standard = 1,
    Enterprise = 2,
    Internal = 3
}

public enum MigrationPhase
{
    Expand = 1,
    Backfill = 2,
    Contract = 3
}

public enum MigrationRunStatus
{
    Draft = 1,
    CanaryRunning = 2,
    RollingOut = 3,
    Paused = 4,
    Aborted = 5,
    Completed = 6,
    CompletedWithExceptions = 7
}

public enum TargetStatus
{
    Pending = 1,
    BlockedByLock = 2,
    PreflightChecking = 3,
    Migrating = 4,
    Verifying = 5,
    Succeeded = 6,
    BlockedByDrift = 7,
    Failed = 8,
    Quarantined = 9,
    Skipped = 10,
    Cancelled = 11
}

public enum ErrorClass
{
    Transient = 1,
    Deterministic = 2,
    Config = 3,
    Resource = 4
}

public enum DriftLayer
{
    L0 = 0,
    L1 = 1,
    L2 = 2
}

public enum DriftSeverity
{
    Blocking = 1,
    Warning = 2,
    Info = 3
}

public enum DriftResolutionStatus
{
    Open = 1,
    Waived = 2,
    Resolved = 3,
    Expired = 4
}

public enum StepProgressStatus
{
    Pending = 1,
    Running = 2,
    Completed = 3,
    Failed = 4,
    Skipped = 5
}
