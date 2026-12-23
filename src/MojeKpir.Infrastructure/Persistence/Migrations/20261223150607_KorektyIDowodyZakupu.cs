using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KorektyIDowodyZakupu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "dowod_wewnetrzny",
                table: "dokumenty_zakupu",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "korekta",
                table: "dokumenty_zakupu",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "korygowany_id",
                table: "dokumenty_zakupu",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_dokumenty_zakupu_tenant_id_korygowany_id",
                table: "dokumenty_zakupu",
                columns: new[] { "tenant_id", "korygowany_id" },
                filter: "korygowany_id IS NOT NULL");

            // Kwoty ujemne tylko na korekcie (różnica), brak dostawcy tylko na dowodzie wewnętrznym.
            migrationBuilder.Sql(@"ALTER TABLE dokumenty_zakupu DROP CONSTRAINT ck_dokumenty_zakupu_sumy;
ALTER TABLE dokumenty_zakupu ADD CONSTRAINT ck_dokumenty_zakupu_sumy CHECK (
  brutto_razem = netto_razem + vat_razem AND (korekta IS NOT NULL OR (netto_razem >= 0 AND vat_razem >= 0))
  AND (status = 'Szkic' OR (koszt_razem IS NOT NULL AND vat_odliczony IS NOT NULL AND (dostawca IS NOT NULL OR dowod_wewnetrzny IS NOT NULL) AND numer_obcy <> '')));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"ALTER TABLE dokumenty_zakupu DROP CONSTRAINT ck_dokumenty_zakupu_sumy;
ALTER TABLE dokumenty_zakupu ADD CONSTRAINT ck_dokumenty_zakupu_sumy CHECK (
  brutto_razem = netto_razem + vat_razem AND netto_razem >= 0 AND vat_razem >= 0
  AND (status = 'Szkic' OR (koszt_razem IS NOT NULL AND vat_odliczony IS NOT NULL AND dostawca IS NOT NULL)));");
            migrationBuilder.DropIndex(
                name: "ix_dokumenty_zakupu_tenant_id_korygowany_id",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "dowod_wewnetrzny",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "korekta",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "korygowany_id",
                table: "dokumenty_zakupu");
        }
    }
}
