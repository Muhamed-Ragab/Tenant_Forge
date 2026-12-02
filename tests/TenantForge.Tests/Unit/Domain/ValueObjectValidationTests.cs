using TenantForge.Domain.Exceptions;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Tests.Unit.Domain;

public sealed class ValueObjectValidationTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("tenant\"bad")]
    [InlineData("tenant;DROP TABLE users;")]
    [InlineData("tenant\nbad")]
    [InlineData("tenant\0bad")]
    [InlineData("1starts_with_digit")]
    [InlineData("has space")]
    [InlineData("has-hyphen")]
    public void SchemaName_RejectsHostileOrInvalidInputs(string raw)
    {
        Assert.Throws<DomainInvariantException>(() => new SchemaName(raw));
    }

    [Fact]
    public void SchemaName_RejectsOver63Utf8Bytes()
    {
        var tooLong = new string('a', 64);
        Assert.Throws<DomainInvariantException>(() => new SchemaName(tooLong));
    }

    [Fact]
    public void SchemaName_AcceptsValidPostgreSqlIdentifier()
    {
        var schema = new SchemaName("tenant_acme_01");
        Assert.Equal("tenant_acme_01", schema.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("-leading-dash")]
    [InlineData("trailing-dash-")]
    [InlineData("UpperCase")]
    [InlineData("bad_underscore")]
    public void TenantSlug_RejectsInvalidSlugs(string raw)
    {
        Assert.Throws<DomainInvariantException>(() => new TenantSlug(raw));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-100)]
    public void PlanSequence_RejectsNonPositiveValues(long value)
    {
        Assert.Throws<DomainInvariantException>(() => new PlanSequence(value));
    }

    [Fact]
    public void TimeoutPolicy_RejectsZeroOrNegativeDurations()
    {
        var valid = TimeSpan.FromSeconds(5);

        Assert.Throws<DomainInvariantException>(() => new TimeoutPolicy(TimeSpan.Zero, valid, valid, valid));
        Assert.Throws<DomainInvariantException>(() => new TimeoutPolicy(valid, TimeSpan.Zero, valid, valid));
        Assert.Throws<DomainInvariantException>(() => new TimeoutPolicy(valid, valid, TimeSpan.FromSeconds(-1), valid));
        Assert.Throws<DomainInvariantException>(() => new TimeoutPolicy(valid, valid, valid, TimeSpan.Zero));
    }

    [Fact]
    public void CanonicalChecksum_NormalizesToLowercaseAndRejectsInvalidHex()
    {
        var upper = new string('A', 64);
        var checksum = new CanonicalChecksum(upper);
        Assert.Equal(new string('a', 64), checksum.Value);

        Assert.Throws<DomainInvariantException>(() => new CanonicalChecksum("abc"));
        Assert.Throws<DomainInvariantException>(() => new CanonicalChecksum(new string('z', 64)));
    }

    [Fact]
    public void LeaseEpoch_RejectsNegativeAndIncrementsMonotonically()
    {
        Assert.Throws<DomainInvariantException>(() => new LeaseEpoch(-1));

        var epoch = LeaseEpoch.Zero;
        var next = epoch.Increment();
        Assert.Equal(0, epoch.Value);
        Assert.Equal(1, next.Value);
        Assert.True(next > epoch);
    }

    [Fact]
    public void TypedIds_RejectEmptyGuid()
    {
        Assert.Throws<DomainInvariantException>(() => new TenantId(Guid.Empty));
        Assert.Throws<DomainInvariantException>(() => new PlanId(Guid.Empty));
        Assert.Throws<DomainInvariantException>(() => new RunId(Guid.Empty));
        Assert.Throws<DomainInvariantException>(() => new TargetId(Guid.Empty));
        Assert.Throws<DomainInvariantException>(() => new AttemptId(Guid.Empty));
    }
}
