using TenantForge.Application.Security;

namespace TenantForge.Tests.Security;

public sealed class CanarySecretLeakTests
{
    [Fact]
    public void CanarySecretAndPii_NeverAppearInSanitizedOutputs_InvariantI7()
    {
        const string canarySecret = "CANARY_SECRET_9f8e7d6c5b4a";
        const string canaryEmail = "canary.user@tenant-secret.example";
        var redactor = new RegexAndFieldSecretRedactor();

        var rawDiagnostic = $"Host=tenant-host;Username=tf;Password={canarySecret}; DETAIL: Key (email)=({canaryEmail})";
        var sanitized = redactor.SanitizePostgresError("28P01", rawDiagnostic);
        var redacted = redactor.Redact(rawDiagnostic);

        Assert.DoesNotContain(canarySecret, sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain(canaryEmail, sanitized, StringComparison.Ordinal);
        Assert.DoesNotContain(canarySecret, redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(canaryEmail, redacted, StringComparison.Ordinal);
    }
}
