using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Plans;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api;

internal static class DevControlPlaneSeeder
{
    public static async Task SeedAsync(
        ControlPlaneDbContext db,
        IPlanLinter linter,
        TimeProvider timeProvider,
        CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();

        if (!await db.DbHosts.AnyAsync(ct).ConfigureAwait(false))
        {
            var usEast = new DbHost(new HostKey("pg-us-east-1"), 4, 20, now.AddDays(-14), 500);
            var euWest = new DbHost(new HostKey("pg-eu-west-1"), 3, 15, now.AddDays(-14), 500);
            var apSouth = new DbHost(new HostKey("pg-ap-south-1"), 2, 10, now.AddDays(-10), 1000);
            apSouth.Pause("Scheduled read-replica maintenance", now.AddHours(-3));

            db.DbHosts.AddRange(usEast, euWest, apSouth);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (!await db.Tenants.AnyAsync(ct).ConfigureAwait(false))
        {
            var acme = new Tenant(
                TenantId.New(),
                new TenantSlug("acme-canary"),
                TenantTier.Internal,
                IsolationMode.SchemaPerTenant,
                "kv://tenantforge/pg-us-east-1/acme-canary",
                new HostKey("pg-us-east-1"),
                now.AddDays(-14),
                new SchemaName("tenant_acme"),
                TenantStatus.Active,
                256_000_000);
            acme.UpdateLastAppliedSequence(new PlanSequence(2026110101), now.AddDays(-2));

            var globex = new Tenant(
                TenantId.New(),
                new TenantSlug("globex-prod"),
                TenantTier.Standard,
                IsolationMode.SchemaPerTenant,
                "kv://tenantforge/pg-us-east-1/globex-prod",
                new HostKey("pg-us-east-1"),
                now.AddDays(-12),
                new SchemaName("tenant_globex"),
                TenantStatus.Active,
                1_420_000_000);
            globex.UpdateLastAppliedSequence(new PlanSequence(2026110101), now.AddDays(-2));

            var initech = new Tenant(
                TenantId.New(),
                new TenantSlug("initech-eu"),
                TenantTier.Enterprise,
                IsolationMode.SchemaPerTenant,
                "kv://tenantforge/pg-eu-west-1/initech-eu",
                new HostKey("pg-eu-west-1"),
                now.AddDays(-10),
                new SchemaName("tenant_initech"),
                TenantStatus.Active,
                4_800_000_000);
            initech.UpdateLastAppliedSequence(new PlanSequence(2026110101), now.AddDays(-2));

            var soylent = new Tenant(
                TenantId.New(),
                new TenantSlug("soylent-vip"),
                TenantTier.Enterprise,
                IsolationMode.DatabasePerTenant,
                "kv://tenantforge/pg-eu-west-1/soylent-vip",
                new HostKey("pg-eu-west-1"),
                now.AddDays(-8),
                null,
                TenantStatus.Active,
                9_100_000_000);
            soylent.UpdateLastAppliedSequence(new PlanSequence(2026101501), now.AddDays(-5));

            var umbrella = new Tenant(
                TenantId.New(),
                new TenantSlug("umbrella-apac"),
                TenantTier.Standard,
                IsolationMode.SchemaPerTenant,
                "kv://tenantforge/pg-ap-south-1/umbrella-apac",
                new HostKey("pg-ap-south-1"),
                now.AddDays(-4),
                new SchemaName("tenant_umbrella"),
                TenantStatus.Active,
                128_000_000);

            db.Tenants.AddRange(acme, globex, initech, soylent, umbrella);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (!await db.MigrationPlans.AnyAsync(ct).ConfigureAwait(false))
        {
            var plan1Manifest = new PlanManifestDto(
                "2026.11.01.1",
                PlanPhaseDto.Expand,
                null,
                [
                    new RawSqlStep(
                        "create_orders_table",
                        "CREATE TABLE IF NOT EXISTS orders (id uuid PRIMARY KEY, customer_id uuid NOT NULL, total_cents bigint NOT NULL DEFAULT 0, created_at timestamptz NOT NULL DEFAULT now());",
                        true,
                        "orders",
                        true),
                    new AddIndexConcurrentlyStep(
                        "idx_orders_created_at",
                        "orders",
                        "idx_orders_created_at",
                        "CREATE INDEX CONCURRENTLY IF NOT EXISTS idx_orders_created_at ON orders (created_at DESC);",
                        false,
                        true),
                ],
                2000,
                30000);

            var plan2Manifest = new PlanManifestDto(
                "2026.12.02.1",
                PlanPhaseDto.Expand,
                2026110101,
                [
                    new RawSqlStep(
                        "create_invoices_table",
                        "CREATE TABLE IF NOT EXISTS invoices (id uuid PRIMARY KEY, order_id uuid NOT NULL, amount_cents bigint NOT NULL, status text NOT NULL DEFAULT 'pending', issued_at timestamptz NOT NULL DEFAULT now());",
                        true,
                        "invoices",
                        true),
                    new AddColumnStep(
                        "add_orders_currency",
                        "orders",
                        "currency",
                        "text",
                        false,
                        "'USD'",
                        true,
                        true),
                    new AddIndexConcurrentlyStep(
                        "idx_invoices_order_id",
                        "invoices",
                        "idx_invoices_order_id",
                        "CREATE INDEX CONCURRENTLY IF NOT EXISTS idx_invoices_order_id ON invoices (order_id);",
                        false,
                        true),
                ],
                2000,
                30000);

            var plan3Manifest = new PlanManifestDto(
                "2026.12.05.1",
                PlanPhaseDto.Contract,
                2026120201,
                [
                    new AddConstraintNotValidStep(
                        "fk_invoices_order",
                        "invoices",
                        "fk_invoices_order",
                        "FOREIGN KEY (order_id) REFERENCES orders(id)",
                        true,
                        true,
                        true),
                    new ValidateConstraintStep(
                        "validate_fk_invoices_order",
                        "invoices",
                        "fk_invoices_order",
                        true,
                        true),
                ],
                2000,
                60000);

            var plan1 = CreatePlan(plan1Manifest, 2026110101, null, "ci-deployer", now.AddDays(-7), linter, false);
            var plan2 = CreatePlan(plan2Manifest, 2026120201, 2026110101, "ci-deployer", now.AddDays(-1), linter, false);
            var plan3 = CreatePlan(plan3Manifest, 2026120501, 2026120201, "ci-deployer", now.AddHours(-2), linter, true);

            db.MigrationPlans.AddRange(plan1, plan2, plan3);
            db.PlanApprovals.Add(PlanApproval.Create(plan1, "sec-lead", now.AddDays(-7)));
            db.PlanApprovals.Add(PlanApproval.Create(plan2, "sec-lead", now.AddDays(-1)));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (!await db.DriftFindings.AnyAsync(ct).ConfigureAwait(false))
        {
            var tenants = await db.Tenants.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
            var globex = tenants.FirstOrDefault(t => t.Slug.Value == "globex-prod");
            var initech = tenants.FirstOrDefault(t => t.Slug.Value == "initech-eu");
            var acme = tenants.FirstOrDefault(t => t.Slug.Value == "acme-canary");

            if (globex is not null)
            {
                db.DriftFindings.Add(new DriftFinding(
                    DriftFindingId.New(),
                    globex.Id,
                    DriftLayer.L1,
                    "ColumnTypeMismatch",
                    DriftSeverity.Blocking,
                    "tenant_globex.orders.currency",
                    """{"expected":"text NOT NULL DEFAULT 'USD'","actual":"varchar(3) NULL","plan":"2026.12.02.1"}""",
                    now.AddHours(-5)));
            }

            if (initech is not null)
            {
                db.DriftFindings.Add(new DriftFinding(
                    DriftFindingId.New(),
                    initech.Id,
                    DriftLayer.L2,
                    "InvalidIndex",
                    DriftSeverity.Warning,
                    "tenant_initech.idx_orders_created_at",
                    """{"index":"idx_orders_created_at","indisvalid":false,"recommendation":"REINDEX INDEX CONCURRENTLY"}""",
                    now.AddHours(-4)));
            }

            if (acme is not null)
            {
                var waived = new DriftFinding(
                    DriftFindingId.New(),
                    acme.Id,
                    DriftLayer.L0,
                    "ManualHotfixRecorded",
                    DriftSeverity.Info,
                    "tenant_acme.__tenantforge_history",
                    """{"step":"hotfix_20261115","note":"Applied emergency index fix"}""",
                    now.AddDays(-2));
                waived.Waive("Verified safe by SRE", "sre-oncall", now.AddDays(14), now.AddDays(-1), "sec-lead");
                db.DriftFindings.Add(waived);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        if (!await db.MigrationRuns.AnyAsync(ct).ConfigureAwait(false))
        {
            var plan1 = await db.MigrationPlans.OrderBy(p => p.Sequence).FirstOrDefaultAsync(ct).ConfigureAwait(false);
            var tenants = await db.Tenants.OrderBy(t => t.Slug).ToListAsync(ct).ConfigureAwait(false);

            if (plan1 is not null && tenants.Count > 0)
            {
                var run = new MigrationRun(
                    RunId.New(),
                    plan1.Id,
                    "ci-deployer",
                    4,
                    TimeoutPolicy.Default,
                    BreakerPolicy.Default,
                    RolloutPolicy.Default,
                    now.AddDays(-2));

                run.StartCanary(true, true, true, false, tenants.Count, now.AddDays(-2));
                run.StartCanarySoak(now.AddDays(-2));
                run.ApproveCanary("sec-lead", now.AddDays(-2).AddMinutes(10));
                run.PromoteToRollingOut(true, now.AddDays(-2).AddMinutes(20));
                run.CompleteWithExceptions(true, true, now.AddDays(-2).AddMinutes(25));
                db.MigrationRuns.Add(run);

                var batch = 1;
                foreach (var tenant in tenants)
                {
                    var ring = tenant.Tier == TenantTier.Internal ? 0 : 1;
                    var target = new TenantMigrationTarget(
                        TargetId.New(),
                        run.Id,
                        tenant.Id,
                        tenant.HostKey,
                        ring,
                        batch++,
                        now.AddDays(-2),
                        now.AddDays(-2).AddMinutes(20));

                    if (tenant.Slug.Value != "umbrella-apac")
                    {
                        target.Claim("worker-01", AttemptId.New(), now.AddDays(-2).AddMinutes(15), now.AddDays(-2).AddMinutes(12));
                        target.BeginMigrating(now.AddDays(-2).AddMinutes(12));
                        target.BeginVerifying(now.AddDays(-2).AddMinutes(13));
                        target.MarkSucceeded(now.AddDays(-2).AddMinutes(14));
                    }
                    else
                    {
                        target.Claim("worker-01", AttemptId.New(), now.AddDays(-2).AddMinutes(15), now.AddDays(-2).AddMinutes(12));
                        target.BlockByDrift("Host pg-ap-south-1 paused during maintenance", now.AddDays(-2).AddMinutes(15));
                    }

                    db.TenantMigrationTargets.Add(target);
                }

                db.AuditEvents.Add(new AuditEvent(
                    AuditEventId.New(),
                    now.AddDays(-2),
                    "ci-deployer",
                    "Operator",
                    "RunStarted",
                    "MigrationRun",
                    run.Id.Value.ToString(),
                    Guid.NewGuid().ToString("N")[..12],
                    "Seeded baseline rollout 2026.11.01.1"));

                await db.SaveChangesAsync(ct).ConfigureAwait(false);
            }
        }
    }

    private static MigrationPlan CreatePlan(
        PlanManifestDto manifest,
        long sequence,
        long? requiresSequence,
        string publishedBy,
        DateTimeOffset publishedAt,
        IPlanLinter linter,
        bool requiresApproval)
    {
        var checksum = PlanChecksumCalculator.Compute(manifest);
        var report = linter.Lint(manifest);
        var lintResponse = new PlanLintResponse(
            report.Passed,
            checksum.Value,
            report.EstimatedLockRisk,
            report.Findings.Select(f => new PlanLintFindingDto(f.RuleId, f.Severity, f.StepKey, f.Message)).ToArray());

        var phase = Enum.Parse<MigrationPhase>(manifest.Phase.ToString());

        return new MigrationPlan(
            PlanId.New(),
            new PlanVersion(manifest.Version),
            new PlanSequence(sequence),
            checksum,
            phase,
            JsonSerializer.Serialize(manifest),
            JsonSerializer.Serialize(lintResponse),
            """{"repo":"tenantforge-demo","branch":"main"}""",
            publishedBy,
            publishedAt,
            requiresSequence.HasValue ? new PlanSequence(requiresSequence.Value) : null,
            requiresApproval: requiresApproval);
    }
}
