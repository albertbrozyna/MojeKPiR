using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rozrachunki : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platnosci",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kierunek = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zrodlo = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    forma = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kontrahent_nazwa = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    opis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    rozliczono = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    kompensata_id = table.Column<Guid>(type: "uuid", nullable: true),
                    anulowana = table.Column<bool>(type: "boolean", nullable: false),
                    powod_anulowania = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platnosci", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rozrachunki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zrodlo = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: true),
                    numer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kontrahent_nazwa = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    kontrahent_nip = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    data_dokumentu = table.Column<DateOnly>(type: "date", nullable: false),
                    termin = table.Column<DateOnly>(type: "date", nullable: true),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    rozliczono = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    saldo = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    data_rozliczenia = table.Column<DateOnly>(type: "date", nullable: true),
                    anulowany = table.Column<bool>(type: "boolean", nullable: false),
                    uwagi = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rozrachunki", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "platnosci_alokacje",
                columns: table => new
                {
                    platnosc_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rozrachunek_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platnosci_alokacje", x => new { x.platnosc_id, x.rozrachunek_id });
                    table.ForeignKey(
                        name: "fk_platnosci_alokacje_platnosci_platnosc_id",
                        column: x => x.platnosc_id,
                        principalTable: "platnosci",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_platnosci_alokacje_rozrachunki_rozrachunek_id",
                        column: x => x.rozrachunek_id,
                        principalTable: "rozrachunki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rozrachunki_zmiany",
                columns: table => new
                {
                    rozrachunek_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rozrachunki_zmiany", x => new { x.rozrachunek_id, x.dokument_id });
                    table.ForeignKey(
                        name: "fk_rozrachunki_zmiany_rozrachunki_rozrachunek_id",
                        column: x => x.rozrachunek_id,
                        principalTable: "rozrachunki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_platnosci_tenant_id_data_id",
                table: "platnosci",
                columns: new[] { "tenant_id", "data", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_platnosci_tenant_id_kompensata_id",
                table: "platnosci",
                columns: new[] { "tenant_id", "kompensata_id" });

            migrationBuilder.CreateIndex(
                name: "ix_platnosci_alokacje_rozrachunek_id",
                table: "platnosci_alokacje",
                column: "rozrachunek_id");

            migrationBuilder.CreateIndex(
                name: "ix_rozrachunki_tenant_id_kontrahent_id",
                table: "rozrachunki",
                columns: new[] { "tenant_id", "kontrahent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rozrachunki_tenant_id_termin_id",
                table: "rozrachunki",
                columns: new[] { "tenant_id", "termin", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_rozrachunki_dokument",
                table: "rozrachunki",
                columns: new[] { "tenant_id", "dokument_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_rozrachunki_zmiany_dokument",
                table: "rozrachunki_zmiany",
                columns: new[] { "tenant_id", "dokument_id" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE rozrachunki ADD CONSTRAINT ck_rozrachunki_saldo CHECK (
  saldo = kwota - rozliczono AND (saldo = 0) = (data_rozliczenia IS NOT NULL) AND (NOT anulowany OR kwota = 0) AND (zrodlo = 'Reczny') = (dokument_id IS NULL));
ALTER TABLE platnosci ADD CONSTRAINT ck_platnosci CHECK (
  kwota > 0 AND rozliczono BETWEEN 0 AND kwota AND (NOT anulowana OR rozliczono = 0) AND anulowana = (powod_anulowania IS NOT NULL) AND (zrodlo = 'Kompensata') = (kompensata_id IS NOT NULL));
ALTER TABLE platnosci_alokacje ADD CONSTRAINT ck_platnosci_alokacje_kwota CHECK (kwota > 0);
CREATE FUNCTION platnosci_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['anulowana', 'rozliczono', 'powod_anulowania', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Płatności nie można usunąć — anuluj ją.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NOT OLD.anulowana AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Zapisana płatność jest niezmienna — anuluj ją i zarejestruj na nowo.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER platnosci_ochrona BEFORE UPDATE OR DELETE ON platnosci FOR EACH ROW EXECUTE FUNCTION platnosci_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("rozrachunki"));
            migrationBuilder.Sql(TenantRls.Enable("rozrachunki_zmiany"));
            migrationBuilder.Sql(TenantRls.Enable("platnosci"));
            migrationBuilder.Sql(TenantRls.Enable("platnosci_alokacje"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON rozrachunki, rozrachunki_zmiany, platnosci, platnosci_alokacje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platnosci_alokacje");

            migrationBuilder.DropTable(
                name: "rozrachunki_zmiany");

            migrationBuilder.DropTable(
                name: "platnosci");

            migrationBuilder.DropTable(
                name: "rozrachunki");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS platnosci_ochrona();");
        }
    }
}
