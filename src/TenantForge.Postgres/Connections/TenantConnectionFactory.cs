using System.Collections.Concurrent;
using System.Data.Common;
using Npgsql;
using TenantForge.Application.Abstractions;

namespace TenantForge.Postgres.Connections;

/// <summary>
/// Shares one <see cref="NpgsqlDataSource"/> per <c>(hostKey, database, username)</c> for <c>SchemaPerTenant</c>,
/// bounds <c>DatabasePerTenant</c> pools by <c>connectionBudget</c>, and opens dedicated non-pooled connections
/// for non-transactional DDL (Invariants I2, I4).
/// </summary>
public sealed class TenantConnectionFactory : ITenantConnectionFactory
{
    private readonly ConcurrentDictionary<string, NpgsqlDataSource> _schemaPools = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, NpgsqlDataSource> _dbPools = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _dbPoolOrder = new();
    private readonly SemaphoreSlim _evictionLock = new(1, 1);

    public async ValueTask<DbConnection> OpenPooledSchemaConnectionAsync(
        string hostKey,
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var csb = new NpgsqlConnectionStringBuilder(connectionString);
        var key = $"{hostKey}|{csb.Database}|{csb.Username}";

        var dataSource = _schemaPools.GetOrAdd(key, _ => NpgsqlDataSource.Create(connectionString));
        return await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DbConnection> OpenDatabaseConnectionAsync(
        string hostKey,
        string connectionString,
        int connectionBudget,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        if (connectionBudget <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(connectionBudget), "Connection budget must be positive.");
        }

        var csb = new NpgsqlConnectionStringBuilder(connectionString);
        var key = $"{hostKey}|{csb.Host}|{csb.Port}|{csb.Database}|{csb.Username}";

        if (!_dbPools.TryGetValue(key, out var dataSource))
        {
            await _evictionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!_dbPools.TryGetValue(key, out dataSource))
                {
                    while (_dbPools.Count >= connectionBudget && _dbPoolOrder.TryDequeue(out var oldestKey))
                    {
                        if (_dbPools.TryRemove(oldestKey, out var evicted))
                        {
                            await evicted.DisposeAsync().ConfigureAwait(false);
                        }
                    }

                    var boundedCsb = new NpgsqlConnectionStringBuilder(connectionString)
                    {
                        MaxPoolSize = Math.Max(1, Math.Min(csb.MaxPoolSize, 5))
                    };
                    dataSource = NpgsqlDataSource.Create(boundedCsb.ConnectionString);
                    _dbPools[key] = dataSource;
                    _dbPoolOrder.Enqueue(key);
                }
            }
            finally
            {
                _evictionLock.Release();
            }
        }

        return await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DbConnection> OpenDedicatedNonPooledConnectionAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var csb = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Pooling = false
        };

        var conn = new NpgsqlConnection(csb.ConnectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        return conn;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var pool in _schemaPools.Values)
        {
            await pool.DisposeAsync().ConfigureAwait(false);
        }

        _schemaPools.Clear();

        foreach (var pool in _dbPools.Values)
        {
            await pool.DisposeAsync().ConfigureAwait(false);
        }

        _dbPools.Clear();
        _evictionLock.Dispose();
    }
}
