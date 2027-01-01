using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AutomatAmortyzacji : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "amortyzacja_automat",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wlaczony = table.Column<bool>(type: "boolean", nullable: false),
                    zmienil_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amortyzacja_automat", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_amortyzacja_automat_firma",
                table: "amortyzacja_automat",
                column: "tenant_id",
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("amortyzacja_automat"));
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT SELECT, INSERT, UPDATE, DELETE ON amortyzacja_automat TO mojekpir_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "amortyzacja_automat");
        }
    }
}
