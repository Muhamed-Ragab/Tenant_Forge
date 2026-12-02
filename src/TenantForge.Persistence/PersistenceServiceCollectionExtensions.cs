using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TenantForge.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddControlPlanePersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var providerValue = configuration[$"{PersistenceOptions.SectionName}:Provider"];
        var provider = DatabaseProvider.PostgreSQL;
        if (!string.IsNullOrWhiteSpace(providerValue) &&
            !Enum.TryParse(providerValue, ignoreCase: true, out provider))
        {
            throw new InvalidOperationException($"Unsupported database provider: '{providerValue}'.");
        }

        var options = new PersistenceOptions { Provider = provider };

        var connectionString = configuration.GetConnectionString("ControlPlane")
            ?? throw new InvalidOperationException("ConnectionStrings:ControlPlane is not configured.");

        services.AddSingleton(options);

        void ConfigureDb(DbContextOptionsBuilder db)
        {
            switch (options.Provider)
            {
                case DatabaseProvider.PostgreSQL:
                    db.UseNpgsql(connectionString);
                    break;
                case DatabaseProvider.SqlServer:
                    db.UseSqlServer(connectionString);
                    break;
                case DatabaseProvider.Sqlite:
                    db.UseSqlite(connectionString);
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported database provider: {options.Provider}");
            }
        }

        services.AddDbContext<ControlPlaneDbContext>(ConfigureDb, optionsLifetime: ServiceLifetime.Singleton);
        services.AddDbContextFactory<ControlPlaneDbContext>(ConfigureDb, ServiceLifetime.Singleton);

        return services;
    }
}
