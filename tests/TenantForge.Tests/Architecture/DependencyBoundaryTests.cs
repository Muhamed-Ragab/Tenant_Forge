using System.Reflection;

namespace TenantForge.Tests.Architecture;

public sealed class DependencyBoundaryTests
{
    [Fact]
    public void Domain_HasNoForbiddenFrameworkDependencies()
    {
        var domainAssembly = typeof(TenantForge.Domain.Class1).Assembly;
        var referencedAssemblies = domainAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referencedAssemblies, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Npgsql", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("AstraFlow", StringComparison.OrdinalIgnoreCase));
    }
}
