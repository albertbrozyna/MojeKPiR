using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KorektyVatPojazdow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "data_nabycia",
                table: "pojazdy",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "vat_nabycia",
                table: "pojazdy",
                type: "numeric(15,2)",
                precision: 15,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "pojazdy_korekty_vat",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pojazd_id = table.Column<Guid>(type: "uuid", nullable: false),
                    miesiac = table.Column<DateOnly>(type: "date", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pojazdy_korekty_vat", x => x.id);
                    table.ForeignKey(
                        name: "fk_pojazdy_korekty_vat_pojazdy_pojazd_id",
                        column: x => x.pojazd_id,
                        principalTable: "pojazdy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pojazdy_korekty_vat_pojazd_id",
                table: "pojazdy_korekty_vat",
                column: "pojazd_id");

            migrationBuilder.CreateIndex(
                name: "ix_pojazdy_korekty_vat_tenant_id_pojazd_id_miesiac",
                table: "pojazdy_korekty_vat",
                columns: new[] { "tenant_id", "pojazd_id", "miesiac" });

            migrationBuilder.Sql(TenantRls.Enable("pojazdy_korekty_vat"));
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT SELECT, INSERT, UPDATE, DELETE ON pojazdy_korekty_vat TO mojekpir_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pojazdy_korekty_vat");

            migrationBuilder.DropColumn(
                name: "data_nabycia",
                table: "pojazdy");

            migrationBuilder.DropColumn(
                name: "vat_nabycia",
                table: "pojazdy");
        }
    }
}
