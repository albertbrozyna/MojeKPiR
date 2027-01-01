using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WplatyVat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vat_wplaty",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    okres = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    opis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_wplaty", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vat_wplaty_tenant_id_data_id",
                table: "vat_wplaty",
                columns: new[] { "tenant_id", "data", "id" });

            migrationBuilder.Sql("ALTER TABLE vat_wplaty ADD CONSTRAINT ck_vat_wplaty_kwota CHECK (kwota > 0);");
            migrationBuilder.Sql(TenantRls.Enable("vat_wplaty"));
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT SELECT, INSERT, DELETE ON vat_wplaty TO mojekpir_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vat_wplaty");
        }
    }
}
