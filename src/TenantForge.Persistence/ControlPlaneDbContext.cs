using Microsoft.EntityFrameworkCore;

namespace TenantForge.Persistence;

public sealed class ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options) : DbContext(options)
{
}
