using System.Data.Common;

namespace TenantForge.Application.Abstractions;

/// <summary>
/// Manages bounded tenant PostgreSQL connections across <c>SchemaPerTenant</c> (shared pool per host/db/role),
/// <c>DatabasePerTenant</c> (budgeted pool cache), and dedicated non-pooled connections (Invariants I2, I4).
/// </summary>
public interface ITenantConnectionFactory : IAsyncDisposable
{
    ValueTask<DbConnection> OpenPooledSchemaConnectionAsync(
        string hostKey,
        string connectionString,
        CancellationToken cancellationToken = default);

    ValueTask<DbConnection> OpenDatabaseConnectionAsync(
        string hostKey,
        string connectionString,
        int connectionBudget,
        CancellationToken cancellationToken = default);

    ValueTask<DbConnection> OpenDedicatedNonPooledConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken = default);
}
