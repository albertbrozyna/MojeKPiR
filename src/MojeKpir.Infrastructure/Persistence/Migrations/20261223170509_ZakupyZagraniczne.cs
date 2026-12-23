using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZakupyZagraniczne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_vat_zapisy_dokument",
                table: "vat_zapisy");

            migrationBuilder.AddColumn<DateOnly>(
                name: "dzien_obowiazku_vat",
                table: "dokumenty_zakupu",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kurs_vat",
                table: "dokumenty_zakupu",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rodzaj_zagraniczny",
                table: "dokumenty_zakupu",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "vat_nalezny",
                table: "dokumenty_zakupu",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_vat_zapisy_dokument",
                table: "vat_zapisy",
                columns: new[] { "tenant_id", "dokument_id", "rejestr", "rodzaj" },
                unique: true);

            // Podatek rozlicza nabywca: dokument nie wykazuje podatku dostawcy, a zatwierdzony ma obliczony podatek należny.
            migrationBuilder.Sql(@"ALTER TABLE dokumenty_zakupu ADD CONSTRAINT ck_dokumenty_zakupu_zagraniczny CHECK (
  (rodzaj_zagraniczny IS NULL AND vat_nalezny IS NULL AND kurs_vat IS NULL AND dzien_obowiazku_vat IS NULL)
  OR (rodzaj_zagraniczny IS NOT NULL AND dzien_obowiazku_vat IS NOT NULL AND vat_razem = 0 AND (status = 'Szkic' OR vat_nalezny IS NOT NULL)));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE dokumenty_zakupu DROP CONSTRAINT ck_dokumenty_zakupu_zagraniczny;");
            migrationBuilder.DropIndex(
                name: "ux_vat_zapisy_dokument",
                table: "vat_zapisy");

            migrationBuilder.DropColumn(
                name: "dzien_obowiazku_vat",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "kurs_vat",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "rodzaj_zagraniczny",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "vat_nalezny",
                table: "dokumenty_zakupu");

            migrationBuilder.CreateIndex(
                name: "ux_vat_zapisy_dokument",
                table: "vat_zapisy",
                columns: new[] { "tenant_id", "dokument_id", "rodzaj" },
                unique: true);
        }
    }
}
