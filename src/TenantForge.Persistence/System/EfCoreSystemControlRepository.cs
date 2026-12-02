using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Domain.Entities;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence.Entities;

namespace TenantForge.Persistence.System;

/// <summary>
/// EF Core implementation of <see cref="ISystemControlRepository"/> persisting the global kill switch
/// and recording an <see cref="AuditEvent"/> in the same transaction.
/// </summary>
public sealed class EfCoreSystemControlRepository(
    IDbContextFactory<ControlPlaneDbContext> dbContextFactory,
    TimeProvider? timeProvider = null) : ISystemControlRepository
{
    private const string KillSwitchKey = "global_kill_switch";
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<KillSwitchStatus> GetKillSwitchAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var state = await db.SystemControlStates
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Key == KillSwitchKey, cancellationToken)
            .ConfigureAwait(false);

        return state is null
            ? new KillSwitchStatus(false, null, null, DateTimeOffset.MinValue)
            : new KillSwitchStatus(state.KillSwitchActive, state.Reason, state.UpdatedBy, state.UpdatedAt);
    }

    public async Task SetKillSwitchAsync(
        bool active,
        string reason,
        string updatedBy,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(updatedBy);

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var now = _timeProvider.GetUtcNow();
        var state = await db.SystemControlStates
            .SingleOrDefaultAsync(x => x.Key == KillSwitchKey, cancellationToken)
            .ConfigureAwait(false);

        if (state is null)
        {
            state = new SystemControlState
            {
                Key = KillSwitchKey,
                KillSwitchActive = active,
                Reason = reason.Trim(),
                UpdatedBy = updatedBy.Trim(),
                UpdatedAt = now
            };
            db.SystemControlStates.Add(state);
        }
        else
        {
            state.KillSwitchActive = active;
            state.Reason = reason.Trim();
            state.UpdatedBy = updatedBy.Trim();
            state.UpdatedAt = now;
        }

        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            updatedBy.Trim(),
            "Admin",
            active ? "KillSwitchActivated" : "KillSwitchDeactivated",
            "SystemControl",
            KillSwitchKey,
            Guid.NewGuid().ToString("N"),
            reason.Trim()));

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
