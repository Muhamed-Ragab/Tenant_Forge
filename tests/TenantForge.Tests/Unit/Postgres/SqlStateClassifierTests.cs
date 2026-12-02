using TenantForge.Domain.Enums;
using TenantForge.Postgres.Errors;

namespace TenantForge.Tests.Unit.Postgres;

public sealed class SqlStateClassifierTests
{
    private readonly PostgresSqlStateClassifier _classifier = new();

    [Theory]
    [InlineData("55P03", ErrorClass.Transient)]
    [InlineData("40P01", ErrorClass.Transient)]
    [InlineData("40001", ErrorClass.Transient)]
    [InlineData("57014", ErrorClass.Transient)]
    [InlineData("57P01", ErrorClass.Transient)]
    [InlineData("57P02", ErrorClass.Transient)]
    [InlineData("57P03", ErrorClass.Transient)]
    [InlineData("53300", ErrorClass.Transient)]
    [InlineData("08000", ErrorClass.Transient)]
    [InlineData("08006", ErrorClass.Transient)]
    [InlineData("42501", ErrorClass.Config)]
    [InlineData("28000", ErrorClass.Config)]
    [InlineData("28P01", ErrorClass.Config)]
    [InlineData("3D000", ErrorClass.Config)]
    [InlineData("3F000", ErrorClass.Config)]
    [InlineData("53100", ErrorClass.Resource)]
    [InlineData("53200", ErrorClass.Resource)]
    [InlineData("42601", ErrorClass.Deterministic)]
    [InlineData("42P01", ErrorClass.Deterministic)]
    [InlineData("23505", ErrorClass.Deterministic)]
    [InlineData("22P02", ErrorClass.Deterministic)]
    [InlineData("99999", ErrorClass.Deterministic)]
    [InlineData(null, ErrorClass.Deterministic)]
    [InlineData("", ErrorClass.Deterministic)]
    public void Classify_MapsSqlStatesDeterministically(string? sqlState, ErrorClass expected)
    {
        Assert.Equal(expected, _classifier.Classify(sqlState));
    }
}
