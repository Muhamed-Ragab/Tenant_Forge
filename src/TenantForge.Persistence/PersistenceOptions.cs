namespace TenantForge.Persistence;

public enum DatabaseProvider
{
    PostgreSQL,
    SqlServer,
    Sqlite
}

public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    public DatabaseProvider Provider { get; set; } = DatabaseProvider.PostgreSQL;
}
