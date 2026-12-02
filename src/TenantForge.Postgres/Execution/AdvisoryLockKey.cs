using System.Buffers.Binary;
using System.Security.Cryptography;

namespace TenantForge.Postgres.Execution;

/// <summary>
/// Derives a deterministic 64-bit PostgreSQL advisory lock key from a tenant UUID.
/// </summary>
public static class AdvisoryLockKey
{
    public static long FromTenantId(Guid tenantId)
    {
        Span<byte> guidBytes = stackalloc byte[16];
        tenantId.TryWriteBytes(guidBytes, bigEndian: true, out _);

        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(guidBytes, hash);

        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }
}
