namespace TenantForge.Tests.Architecture;

public sealed class DependencyBoundaryTests
{
    [Fact]
    public void Domain_HasNoForbiddenFrameworkOrLayerDependencies()
    {
        var domainAssembly = typeof(TenantForge.Domain.Class1).Assembly;
        var referencedAssemblies = domainAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referencedAssemblies, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Npgsql", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AstraFlow", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("TenantForge.", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Application_HasNoInfrastructureOrHostDependencies()
    {
        var applicationAssembly = typeof(Application.Class1).Assembly;
        var referencedAssemblies = applicationAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referencedAssemblies, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Npgsql", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("TenantForge.Persistence", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("TenantForge.Postgres", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("TenantForge.Api", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("TenantForge.Worker", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Cli_ReferencesOnlyContractsWithinSolution()
    {
        var cliAssembly = System.Reflection.Assembly.Load("TenantForge.Cli");
        var tenantForgeReferences = cliAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .Where(name => name.StartsWith("TenantForge.", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.All(tenantForgeReferences, name =>
            Assert.Equal("TenantForge.Contracts", name));
    }
}
