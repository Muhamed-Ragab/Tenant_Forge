using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TenantForge.Persistence;

namespace TenantForge.Tests.Persistence;

public sealed class PersistenceProviderConfigurationTests
{
    [Theory]
    [InlineData("PostgreSQL", "Host=localhost;Database=tenantforge", "Npgsql.EntityFrameworkCore.PostgreSQL")]
    [InlineData("SqlServer", "Server=localhost;Database=tenantforge;Trusted_Connection=True;", "Microsoft.EntityFrameworkCore.SqlServer")]
    [InlineData("Sqlite", "Data Source=:memory:", "Microsoft.EntityFrameworkCore.Sqlite")]
    public void AddControlPlanePersistence_ConfiguresExpectedProvider(
        string providerName,
        string connectionString,
        string expectedProviderAssembly)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Persistence:Provider"] = providerName,
                ["ConnectionStrings:ControlPlane"] = connectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddControlPlanePersistence(config);

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ControlPlaneDbContext>();

        Assert.Equal(expectedProviderAssembly, db.Database.ProviderName);
    }

    [Theory]
    [InlineData("Development", DatabaseProvider.Sqlite)]
    [InlineData("Testing", DatabaseProvider.Sqlite)]
    [InlineData("Production", DatabaseProvider.PostgreSQL)]
    public void ApiStageConfigs_SelectExpectedDefaultProvider(string stage, DatabaseProvider expected)
    {
        var apiDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "TenantForge.Api"));
        var config = new ConfigurationBuilder()
            .SetBasePath(apiDir)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile($"appsettings.{stage}.json", optional: false)
            .Build();

        var options = config.GetSection(PersistenceOptions.SectionName).Get<PersistenceOptions>();

        Assert.NotNull(options);
        Assert.Equal(expected, options.Provider);
    }
}
