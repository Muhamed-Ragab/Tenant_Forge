using System.Security.Cryptography;
using System.Text;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.ValueObjects;

namespace TenantForge.Application.Plans;

/// <summary>
/// Computes the SHA-256 checksum over the canonicalized full plan manifest (Invariant I6).
/// </summary>
public static class PlanChecksumCalculator
{
    public static CanonicalChecksum Compute(PlanManifestDto manifest)
    {
        var canonicalJson = CanonicalManifestSerializer.Serialize(manifest);
        var bytes = Encoding.UTF8.GetBytes(canonicalJson);
        var hash = SHA256.HashData(bytes);
        return new CanonicalChecksum(Convert.ToHexStringLower(hash));
    }
}
