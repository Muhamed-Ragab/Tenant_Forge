using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TenantForge.Persistence;

#nullable disable

namespace TenantForge.Persistence.Migrations;

[DbContext(typeof(ControlPlaneDbContext))]
[Migration("202612020001_InitialControlPlaneSchema")]
public sealed partial class InitialControlPlaneSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "audit_events",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                actor_id = table.Column<string>(type: "text", nullable: false),
                actor_role = table.Column<string>(type: "text", nullable: false),
                action = table.Column<string>(type: "text", nullable: false),
                subject_type = table.Column<string>(type: "text", nullable: false),
                subject_id = table.Column<string>(type: "text", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true),
                before_state_json = table.Column<string>(type: "text", nullable: true),
                after_state_json = table.Column<string>(type: "text", nullable: true),
                correlation_id = table.Column<string>(type: "text", nullable: false),
                idempotency_key = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_audit_events", x => x.id));

        migrationBuilder.CreateTable(
            name: "db_hosts",
            columns: table => new
            {
                host_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                max_concurrent_migrations = table.Column<int>(type: "integer", nullable: false),
                connection_budget = table.Column<int>(type: "integer", nullable: false),
                paused = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                pause_reason = table.Column<string>(type: "text", nullable: true),
                replica_lag_threshold_ms = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_db_hosts", x => x.host_key));

        migrationBuilder.CreateTable(
            name: "migration_plans",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                requires_sequence = table.Column<long>(type: "bigint", nullable: true),
                checksum = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                phase = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                manifest_json = table.Column<string>(type: "text", nullable: false),
                lint_report_json = table.Column<string>(type: "text", nullable: false),
                expected_fingerprints_json = table.Column<string>(type: "text", nullable: true),
                source_provenance = table.Column<string>(type: "text", nullable: false),
                published_by = table.Column<string>(type: "text", nullable: false),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                requires_approval = table.Column<bool>(type: "boolean", nullable: false),
                approved_by = table.Column<string>(type: "text", nullable: true),
                approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_migration_plans", x => x.id));

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            columns: table => new
            {
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<string>(type: "text", nullable: false),
                aggregate_type = table.Column<string>(type: "text", nullable: false),
                aggregate_id = table.Column<string>(type: "text", nullable: false),
                payload_json = table.Column<string>(type: "text", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                attempt_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                dispatched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_outbox_messages", x => x.event_id));

        migrationBuilder.CreateTable(
            name: "plan_approvals",
            columns: table => new
            {
                plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                approved_by = table.Column<string>(type: "text", nullable: false),
                approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_plan_approvals", x => x.plan_id);
                table.ForeignKey(
                    name: "FK_plan_approvals_migration_plans_plan_id",
                    column: x => x.plan_id,
                    principalTable: "migration_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tenants",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                slug = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: false),
                tier = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                isolation_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                connection_ref = table.Column<string>(type: "text", nullable: false),
                schema_name = table.Column<string>(type: "character varying(63)", maxLength: 63, nullable: true),
                host_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                maintenance_window = table.Column<string>(type: "text", nullable: true),
                estimated_size_bytes = table.Column<long>(type: "bigint", nullable: true),
                last_applied_sequence = table.Column<long>(type: "bigint", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_tenants", x => x.id);
                table.ForeignKey(
                    name: "FK_tenants_db_hosts_host_key",
                    column: x => x.host_key,
                    principalTable: "db_hosts",
                    principalColumn: "host_key",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "migration_runs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                migration_plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by = table.Column<string>(type: "text", nullable: false),
                row_version = table.Column<long>(type: "bigint", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                paused_from_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                pause_reason = table.Column<string>(type: "text", nullable: true),
                include_new_tenants = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                max_parallelism = table.Column<int>(type: "integer", nullable: false),
                timeout_policy_json = table.Column<string>(type: "text", nullable: false),
                breaker_policy_json = table.Column<string>(type: "text", nullable: false),
                rollout_policy_json = table.Column<string>(type: "text", nullable: false),
                canary_soak_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                canary_approved_by = table.Column<string>(type: "text", nullable: true),
                canary_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_migration_runs", x => x.id);
                table.ForeignKey(
                    name: "FK_migration_runs_migration_plans_migration_plan_id",
                    column: x => x.migration_plan_id,
                    principalTable: "migration_plans",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "drift_findings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                migration_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                target_id = table.Column<Guid>(type: "uuid", nullable: true),
                layer = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                finding_type = table.Column<string>(type: "text", nullable: false),
                severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                object_reference = table.Column<string>(type: "text", nullable: false),
                details_json = table.Column<string>(type: "text", nullable: false),
                resolution_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                waiver_reason = table.Column<string>(type: "text", nullable: true),
                waived_by = table.Column<string>(type: "text", nullable: true),
                waiver_approved_by = table.Column<string>(type: "text", nullable: true),
                waiver_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                detected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_drift_findings", x => x.id);
                table.ForeignKey(
                    name: "FK_drift_findings_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "tenant_migration_targets",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                migration_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                host_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ring = table.Column<int>(type: "integer", nullable: false),
                batch_number = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                attempt_count = table.Column<int>(type: "integer", nullable: false),
                next_eligible_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lease_owner = table.Column<string>(type: "text", nullable: true),
                lease_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                lease_epoch = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                current_attempt_id = table.Column<Guid>(type: "uuid", nullable: true),
                last_error_class = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                last_sqlstate = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                last_error_signature = table.Column<string>(type: "text", nullable: true),
                sanitized_error_message = table.Column<string>(type: "text", nullable: true),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_tenant_migration_targets", x => x.id);
                table.ForeignKey(
                    name: "FK_tenant_migration_targets_db_hosts_host_key",
                    column: x => x.host_key,
                    principalTable: "db_hosts",
                    principalColumn: "host_key",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_tenant_migration_targets_migration_runs_migration_run_id",
                    column: x => x.migration_run_id,
                    principalTable: "migration_runs",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_tenant_migration_targets_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "target_step_progress",
            columns: table => new
            {
                target_id = table.Column<Guid>(type: "uuid", nullable: false),
                step_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                cursor_json = table.Column<string>(type: "text", nullable: true),
                rows_processed = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                attempt_id = table.Column<Guid>(type: "uuid", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_target_step_progress", x => new { x.target_id, x.step_key });
                table.ForeignKey(
                    name: "FK_target_step_progress_tenant_migration_targets_target_id",
                    column: x => x.target_id,
                    principalTable: "tenant_migration_targets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_subject_time",
            table: "audit_events",
            columns: new[] { "subject_type", "subject_id", "occurred_at" },
            descending: new[] { false, false, true });

        migrationBuilder.CreateIndex(
            name: "ix_drift_findings_tenant_resolution",
            table: "drift_findings",
            columns: new[] { "tenant_id", "resolution_status" });

        migrationBuilder.CreateIndex(
            name: "IX_migration_plans_sequence",
            table: "migration_plans",
            column: "sequence",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_migration_plans_version",
            table: "migration_plans",
            column: "version",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_migration_runs_migration_plan_id",
            table: "migration_runs",
            column: "migration_plan_id");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_pending",
            table: "outbox_messages",
            column: "next_attempt_at",
            filter: "dispatched_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_tenant_migration_targets_host_key",
            table: "tenant_migration_targets",
            column: "host_key");

        migrationBuilder.CreateIndex(
            name: "ix_targets_claimable",
            table: "tenant_migration_targets",
            columns: new[] { "migration_run_id", "ring", "batch_number", "next_eligible_at" },
            filter: "status IN ('Pending', 'BlockedByLock')");

        migrationBuilder.CreateIndex(
            name: "ix_targets_one_inflight_per_tenant",
            table: "tenant_migration_targets",
            column: "tenant_id",
            unique: true,
            filter: "status IN ('PreflightChecking', 'Migrating', 'Verifying')");

        migrationBuilder.CreateIndex(
            name: "ix_targets_reclaimable",
            table: "tenant_migration_targets",
            column: "lease_expires_at",
            filter: "status IN ('PreflightChecking', 'Migrating', 'Verifying')");

        migrationBuilder.CreateIndex(
            name: "ix_targets_run_tenant_unique",
            table: "tenant_migration_targets",
            columns: new[] { "migration_run_id", "tenant_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_tenants_host_key",
            table: "tenants",
            column: "host_key");

        migrationBuilder.CreateIndex(
            name: "IX_tenants_slug",
            table: "tenants",
            column: "slug",
            unique: true);

        if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION tenantforge_prevent_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'Table % is immutable/append-only; % is prohibited.', TG_TABLE_NAME, TG_OP;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER trg_migration_plans_immutable
                    BEFORE UPDATE OR DELETE ON migration_plans
                    FOR EACH ROW EXECUTE FUNCTION tenantforge_prevent_mutation();

                CREATE TRIGGER trg_plan_approvals_immutable
                    BEFORE UPDATE OR DELETE ON plan_approvals
                    FOR EACH ROW EXECUTE FUNCTION tenantforge_prevent_mutation();

                CREATE TRIGGER trg_audit_events_append_only
                    BEFORE UPDATE OR DELETE ON audit_events
                    FOR EACH ROW EXECUTE FUNCTION tenantforge_prevent_mutation();

                REVOKE UPDATE, DELETE ON migration_plans, plan_approvals, audit_events FROM PUBLIC;
                """);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_audit_events_append_only ON audit_events;
                DROP TRIGGER IF EXISTS trg_plan_approvals_immutable ON plan_approvals;
                DROP TRIGGER IF EXISTS trg_migration_plans_immutable ON migration_plans;
                DROP FUNCTION IF EXISTS tenantforge_prevent_mutation();
                """);
        }

        migrationBuilder.DropTable(name: "audit_events");
        migrationBuilder.DropTable(name: "drift_findings");
        migrationBuilder.DropTable(name: "outbox_messages");
        migrationBuilder.DropTable(name: "target_step_progress");
        migrationBuilder.DropTable(name: "tenant_migration_targets");
        migrationBuilder.DropTable(name: "migration_runs");
        migrationBuilder.DropTable(name: "tenants");
        migrationBuilder.DropTable(name: "plan_approvals");
        migrationBuilder.DropTable(name: "migration_plans");
        migrationBuilder.DropTable(name: "db_hosts");
    }
}
