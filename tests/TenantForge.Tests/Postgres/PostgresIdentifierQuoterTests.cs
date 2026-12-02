using TenantForge.Postgres.Execution;
using TenantForge.Postgres.Identifiers;

namespace TenantForge.Tests.Postgres;

public sealed class PostgresIdentifierQuoterTests
{
    [Theory]
    [InlineData("tenant_alpha", "\"tenant_alpha\"")]
    [InlineData("select", "\"select\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    public void ValidateAndQuote_QuotesValidIdentifiers(string input, string expected)
    {
        var quoted = PostgresIdentifierQuoter.ValidateAndQuote(input);
        Assert.Equal(expected, quoted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateAndQuote_RejectsBlankIdentifiers(string input)
    {
        Assert.ThrowsAny<ArgumentException>(() => PostgresIdentifierQuoter.ValidateAndQuote(input));
    }

    [Fact]
    public void ValidateAndQuote_RejectsNullByte()
    {
        Assert.Throws<ArgumentException>(() => PostgresIdentifierQuoter.ValidateAndQuote("tenant\0alpha"));
    }

    [Fact]
    public void ValidateAndQuote_RejectsOver63Utf8Bytes()
    {
        var tooLong = new string('a', 64);
        Assert.Throws<ArgumentException>(() => PostgresIdentifierQuoter.ValidateAndQuote(tooLong));
    }

    [Fact]
    public void AdvisoryLockKey_IsDeterministicAndDistinctPerTenant()
    {
        var id1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var id2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

        Assert.Equal(AdvisoryLockKey.FromTenantId(id1), AdvisoryLockKey.FromTenantId(id1));
        Assert.NotEqual(AdvisoryLockKey.FromTenantId(id1), AdvisoryLockKey.FromTenantId(id2));
    }
}
