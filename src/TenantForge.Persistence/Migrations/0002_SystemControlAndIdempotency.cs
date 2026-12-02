using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TenantForge.Persistence.Migrations;

[DbContext(typeof(ControlPlaneDbContext))]
[Migration("202612020002_SystemControlAndIdempotency")]
public partial class SystemControlAndIdempotency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "system_control",
            columns: table => new
            {
                key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                kill_switch_active = table.Column<bool>(type: "boolean", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true),
                updated_by = table.Column<string>(type: "text", nullable: true),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_system_control", x => x.key));

        migrationBuilder.CreateTable(
            name: "idempotency_keys",
            columns: table => new
            {
                idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                route_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                status_code = table.Column<int>(type: "integer", nullable: false),
                response_body_json = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_idempotency_keys", x => new { x.idempotency_key, x.route_key }));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "idempotency_keys");
        migrationBuilder.DropTable(name: "system_control");
    }
}
