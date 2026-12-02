using System.Globalization;
using Npgsql;
using TenantForge.Application.Abstractions;

namespace TenantForge.Postgres.Execution;

/// <summary>
/// Finds and terminates orphaned tenant backends matching <c>tf:{attemptId:N}</c> in <c>pg_stat_activity</c>,
/// polling until the terminated PIDs exit so history reconciliation cannot race with a late commit (Invariants I1, I2, I3).
/// </summary>
public sealed class PostgresOrphanSessionTerminator(TimeProvider? timeProvider = null) : IOrphanSessionTerminator
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public static string FormatApplicationName(Guid attemptId)
        => string.Create(CultureInfo.InvariantCulture, $"tf:{attemptId:N}");

    public async Task<int> TerminateByAttemptAsync(
        string connectionString,
        Guid attemptId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var appName = FormatApplicationName(attemptId);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        const string terminateSql = """
            SELECT pid, pg_terminate_backend(pid)
            FROM pg_stat_activity
            WHERE application_name = @app_name
              AND pid <> pg_backend_pid();
            """;

        var terminatedPids = new List<int>();
        await using (var cmd = new NpgsqlCommand(terminateSql, connection))
        {
            cmd.Parameters.AddWithValue("app_name", appName);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                terminatedPids.Add(reader.GetInt32(0));
            }
        }

        if (terminatedPids.Count == 0)
        {
            return 0;
        }

        // Wait boundedly for asynchronous SIGTERM cleanup before history reconciliation.
        const string checkAliveSql = """
            SELECT COUNT(*)
            FROM pg_stat_activity
            WHERE pid = ANY(@pids)
              AND application_name = @app_name;
            """;

        var deadline = _timeProvider.GetUtcNow() + TimeSpan.FromSeconds(5);
        while (_timeProvider.GetUtcNow() < deadline)
        {
            await using var checkCmd = new NpgsqlCommand(checkAliveSql, connection);
            checkCmd.Parameters.AddWithValue("pids", terminatedPids.ToArray());
            checkCmd.Parameters.AddWithValue("app_name", appName);

            var alive = (long)(await checkCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0L);
            if (alive == 0)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), _timeProvider, cancellationToken).ConfigureAwait(false);
        }

        return terminatedPids.Count;
    }
}
