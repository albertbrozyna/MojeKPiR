using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZaliczkiProformy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "nr_w_zamowieniu",
                table: "faktury",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proforma_id",
                table: "faktury",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rodzaj",
                table: "faktury",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Podstawowa");

            migrationBuilder.AddColumn<string>(
                name: "zamowienie",
                table: "faktury",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "zamowienie_id",
                table: "faktury",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_faktury_proforma",
                table: "faktury",
                columns: new[] { "tenant_id", "proforma_id" },
                unique: true,
                filter: "proforma_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_faktury_zamowienie",
                table: "faktury",
                columns: new[] { "tenant_id", "zamowienie_id", "nr_w_zamowieniu" },
                unique: true,
                filter: "zamowienie_id IS NOT NULL");

            // Zaliczki i proformy (ADR-077): spójność rodzaju z danymi zamówienia; proforma nie jest fakturą, więc nie wymaga kursu.
            // Klucze obce odroczone: pierwsza zaliczka wskazuje samą siebie, a kopia zapasowa odtwarza wiersze w dowolnej kolejności.
            migrationBuilder.Sql(@"ALTER TABLE faktury DROP CONSTRAINT ck_faktury_kurs;
ALTER TABLE faktury ADD CONSTRAINT ck_faktury_kurs CHECK (status <> 'Wystawiona' OR waluta = 'PLN' OR rodzaj = 'Proforma' OR kurs IS NOT NULL);
ALTER TABLE faktury ADD CONSTRAINT ck_faktury_zamowienie CHECK (
  (zamowienie IS NOT NULL) = (rodzaj IN ('Zaliczkowa', 'Koncowa'))
  AND (zamowienie_id IS NOT NULL) = (rodzaj IN ('Zaliczkowa', 'Koncowa') AND korygowana_faktura_id IS NULL)
  AND (zamowienie_id IS NULL) = (nr_w_zamowieniu IS NULL)
  AND (nr_w_zamowieniu IS NULL OR nr_w_zamowieniu >= 1)
  AND (rodzaj <> 'Proforma' OR korygowana_faktura_id IS NULL));
ALTER TABLE faktury ADD CONSTRAINT fk_faktury_zamowienie FOREIGN KEY (zamowienie_id) REFERENCES faktury (id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE faktury ADD CONSTRAINT fk_faktury_proforma FOREIGN KEY (proforma_id) REFERENCES faktury (id) DEFERRABLE INITIALLY DEFERRED;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"ALTER TABLE faktury DROP CONSTRAINT fk_faktury_proforma, DROP CONSTRAINT fk_faktury_zamowienie, DROP CONSTRAINT ck_faktury_zamowienie, DROP CONSTRAINT ck_faktury_kurs;
ALTER TABLE faktury ADD CONSTRAINT ck_faktury_kurs CHECK (status <> 'Wystawiona' OR waluta = 'PLN' OR kurs IS NOT NULL);");
            migrationBuilder.DropIndex(
                name: "ux_faktury_proforma",
                table: "faktury");

            migrationBuilder.DropIndex(
                name: "ux_faktury_zamowienie",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "nr_w_zamowieniu",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "proforma_id",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "rodzaj",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "zamowienie",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "zamowienie_id",
                table: "faktury");
        }
    }
}
