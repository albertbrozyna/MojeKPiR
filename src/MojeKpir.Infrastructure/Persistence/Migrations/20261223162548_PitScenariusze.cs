using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PitScenariusze : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pit_scenariusze",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    zalozenia = table.Column<string>(type: "jsonb", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pit_scenariusze", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pit_scenariusze_tenant_id_utworzono_o",
                table: "pit_scenariusze",
                columns: new[] { "tenant_id", "utworzono_o" });

            migrationBuilder.Sql(TenantRls.Enable("pit_scenariusze"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON pit_scenariusze TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pit_scenariusze");
        }
    }
}
