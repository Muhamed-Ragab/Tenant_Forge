using System.Diagnostics;
using Npgsql;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Security;
using TenantForge.Domain.Enums;

namespace TenantForge.Postgres.Connections;

/// <summary>
/// Resolves a tenant secret reference via <see cref="ISecretProvider"/> and executes a bounded,
/// read-only PostgreSQL connectivity check (<c>SELECT 1</c> and optional schema existence check).
/// </summary>
public sealed class PostgresTenantConnectionProbe(
    ISecretProvider secretProvider,
    ISecretRedactor secretRedactor) : ITenantConnectionProbe
{
    private const int ConnectTimeoutSeconds = 5;
    private const int CommandTimeoutSeconds = 5;

    public async Task<TenantConnectionCheckResult> CheckAsync(
        string connectionRef,
        string isolationMode,
        string? schemaName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionRef);

        var sw = Stopwatch.StartNew();
        try
        {
            var rawConnectionString = await secretProvider
                .ResolveConnectionStringAsync(connectionRef, cancellationToken)
                .ConfigureAwait(false);

            var csb = new NpgsqlConnectionStringBuilder(rawConnectionString)
            {
                Pooling = false,
                Timeout = ConnectTimeoutSeconds,
                CommandTimeout = CommandTimeoutSeconds,
                ApplicationName = "TenantForge.ConnectionProbe"
            };

            await using var conn = new NpgsqlConnection(csb.ConnectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using (var pingCmd = new NpgsqlCommand("SELECT 1;", conn))
            {
                pingCmd.CommandTimeout = CommandTimeoutSeconds;
                await pingCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }

            bool? schemaExists = null;
            if (string.Equals(isolationMode, nameof(IsolationMode.SchemaPerTenant), StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(schemaName))
            {
                const string schemaSql = "SELECT EXISTS(SELECT 1 FROM pg_catalog.pg_namespace WHERE nspname = @schema);";
                await using var schemaCmd = new NpgsqlCommand(schemaSql, conn);
                schemaCmd.CommandTimeout = CommandTimeoutSeconds;
                schemaCmd.Parameters.AddWithValue("schema", schemaName);
                var result = await schemaCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                schemaExists = result is true;
            }

            sw.Stop();
            return new TenantConnectionCheckResult(
                Reachable: true,
                LatencyMs: sw.ElapsedMilliseconds,
                ServerVersion: conn.PostgreSqlVersion.ToString(),
                SchemaExists: schemaExists,
                SanitizedError: null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (PostgresException ex)
        {
            sw.Stop();
            return new TenantConnectionCheckResult(
                Reachable: false,
                LatencyMs: sw.ElapsedMilliseconds,
                ServerVersion: null,
                SchemaExists: null,
                SanitizedError: secretRedactor.SanitizePostgresError(ex.SqlState, ex.Message));
        }
        catch (Exception ex)
        {
            sw.Stop();
            var sanitized = secretRedactor.Redact(ex.Message);
            if (string.IsNullOrWhiteSpace(sanitized))
            {
                sanitized = "Database connection check failed.";
            }

            return new TenantConnectionCheckResult(
                Reachable: false,
                LatencyMs: sw.ElapsedMilliseconds,
                ServerVersion: null,
                SchemaExists: null,
                SanitizedError: sanitized);
        }
    }
}
