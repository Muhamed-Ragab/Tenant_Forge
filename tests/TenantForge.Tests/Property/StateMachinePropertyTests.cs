using FsCheck;
using FsCheck.Xunit;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Property;

public enum TargetCommand
{
    Claim,
    BeginMigrating,
    BeginVerifying,
    Succeed,
    DeferByLock,
    BlockByDrift,
    FailDeterministic,
    RequeueExpired,
    Quarantine,
    Unquarantine,
    Skip,
    Cancel
}

public enum RunCommand
{
    StartCanary,
    StartSoak,
    Promote,
    Pause,
    Resume,
    Complete,
    CompleteWithExceptions,
    Abort
}

public sealed class StateMachinePropertyTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Property(MaxTest = 200)]
    public bool TargetStateMachine_PreservesMonotonicEpochAndTerminalAbsorbingInvariant(TargetCommand[] commands)
    {
        var target = new TenantMigrationTarget(
            TargetId.New(),
            RunId.New(),
            TenantId.New(),
            new HostKey("pg-host-1"),
            ring: 0,
            batchNumber: 0,
            BaseTime,
            BaseTime);

        var now = BaseTime;
        var previousEpoch = target.LeaseEpoch;
        var wasTerminal = false;
        var terminalStatus = target.Status;

        foreach (var cmd in commands)
        {
            now = now.AddSeconds(5);
            var statusBefore = target.Status;
            var epochBefore = target.LeaseEpoch;

            try
            {
                ExecuteTargetCommand(target, cmd, now);
            }
            catch (DomainInvariantException)
            {
                // Rejected commands must leave state and epoch completely unchanged.
                if (target.Status != statusBefore || target.LeaseEpoch != epochBefore)
                {
                    return false;
                }
            }

            if (target.LeaseEpoch < previousEpoch)
            {
                return false;
            }

            if (wasTerminal && target.Status != terminalStatus)
            {
                return false;
            }

            previousEpoch = target.LeaseEpoch;
            if (target.IsTerminal)
            {
                wasTerminal = true;
                terminalStatus = target.Status;
            }
        }

        return true;
    }

    [Property(MaxTest = 200)]
    public bool MigrationRunStateMachine_PreservesMonotonicRowVersionAndTerminalAbsorbingInvariant(RunCommand[] commands)
    {
        var run = new MigrationRun(
            RunId.New(),
            PlanId.New(),
            "operator",
            maxParallelism: 4,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            new RolloutPolicy(1, TimeSpan.Zero, 10, true, false),
            BaseTime);

        var now = BaseTime;
        var previousRowVersion = run.RowVersion;
        var wasTerminal = false;
        var terminalStatus = run.Status;

        foreach (var cmd in commands)
        {
            now = now.AddSeconds(5);
            var statusBefore = run.Status;
            var versionBefore = run.RowVersion;

            try
            {
                ExecuteRunCommand(run, cmd, now);
            }
            catch (DomainInvariantException)
            {
                if (run.Status != statusBefore || run.RowVersion != versionBefore)
                {
                    return false;
                }
            }

            if (run.RowVersion < previousRowVersion)
            {
                return false;
            }

            if (wasTerminal && run.Status != terminalStatus)
            {
                return false;
            }

            previousRowVersion = run.RowVersion;
            if (run.IsTerminal)
            {
                wasTerminal = true;
                terminalStatus = run.Status;
            }
        }

        return true;
    }

    private static void ExecuteTargetCommand(TenantMigrationTarget target, TargetCommand cmd, DateTimeOffset now)
    {
        switch (cmd)
        {
            case TargetCommand.Claim:
                target.Claim("worker-a", AttemptId.New(), now.AddSeconds(30), now);
                break;
            case TargetCommand.BeginMigrating:
                target.BeginMigrating(now);
                break;
            case TargetCommand.BeginVerifying:
                target.BeginVerifying(now);
                break;
            case TargetCommand.Succeed:
                target.MarkSucceeded(now);
                break;
            case TargetCommand.DeferByLock:
                target.DeferByLock(now.AddSeconds(10), "lock_timeout", now);
                break;
            case TargetCommand.BlockByDrift:
                target.BlockByDrift("missing column", now);
                break;
            case TargetCommand.FailDeterministic:
                target.MarkFailed(ErrorClass.Deterministic, "42703", "sig", "undefined column", now);
                break;
            case TargetCommand.RequeueExpired:
                target.RequeueAfterLeaseExpiry(now, now);
                break;
            case TargetCommand.Quarantine:
                target.Quarantine(now);
                break;
            case TargetCommand.Unquarantine:
                target.Unquarantine(now, now);
                break;
            case TargetCommand.Skip:
                target.Skip(now);
                break;
            case TargetCommand.Cancel:
                target.Cancel(now);
                break;
        }
    }

    private static void ExecuteRunCommand(MigrationRun run, RunCommand cmd, DateTimeOffset now)
    {
        switch (cmd)
        {
            case RunCommand.StartCanary:
                run.StartCanary(true, true, true, false, 2, now);
                break;
            case RunCommand.StartSoak:
                run.StartCanarySoak(now);
                break;
            case RunCommand.Promote:
                run.PromoteToRollingOut(true, now);
                break;
            case RunCommand.Pause:
                run.Pause("operator pause", now);
                break;
            case RunCommand.Resume:
                run.Resume(true);
                break;
            case RunCommand.Complete:
                run.Complete(true, now);
                break;
            case RunCommand.CompleteWithExceptions:
                run.CompleteWithExceptions(true, true, now);
                break;
            case RunCommand.Abort:
                run.Abort(now);
                break;
        }
    }
}
