using TenantForge.Application.Security;

namespace TenantForge.Tests.Unit.Security;

public sealed class PostgresErrorSanitizerTests
{
    private readonly RegexAndFieldSecretRedactor _redactor = new();

    [Fact]
    public void SanitizePostgresError_StripsDetailAndRedactsSecretsAndPii_InvariantI7()
    {
        const string raw = "duplicate key value violates unique constraint \"uq_users_email\"\nDETAIL:  Key (email)=(alice@example.com) already exists.\nWHERE: SQL statement";

        var sanitized = _redactor.SanitizePostgresError("23505", raw);

        Assert.Contains("23505", sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain("alice@example.com", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DETAIL:", sanitized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Redact_MasksConnectionStringsUrisAndBearerTokens()
    {
        const string input = "Failed connecting Host=db;Password=super_secret_pw;Bearer eyJhbGciOiJIUzI1NiJ9 postgres://admin:topsecret@db:5432/prod";

        var redacted = _redactor.Redact(input);

        Assert.DoesNotContain("super_secret_pw", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("topsecret", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", redacted, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", redacted, StringComparison.Ordinal);
    }
}
