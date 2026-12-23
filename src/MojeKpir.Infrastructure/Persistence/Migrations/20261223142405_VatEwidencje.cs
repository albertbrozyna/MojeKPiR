using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VatEwidencje : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vat_rozliczenia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    okres_od = table.Column<DateOnly>(type: "date", nullable: false),
                    rodzaj_okresu = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    kwoty = table.Column<string>(type: "jsonb", nullable: false),
                    do_wplaty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    do_przeniesienia = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_rozliczenia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vat_zapisy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rejestr = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument_typ = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    numer_ksef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    data_vat = table.Column<DateOnly>(type: "date", nullable: false),
                    miesiac = table.Column<DateOnly>(type: "date", nullable: true),
                    zasada = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    powod_oczekiwania = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    uzasadnienie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    kontrahent = table.Column<string>(type: "jsonb", nullable: true),
                    netto_razem = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat_razem = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    kwota_podatku = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    rozliczenie_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    stawki = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_zapisy", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_vat_rozliczenia_wersja",
                table: "vat_rozliczenia",
                columns: new[] { "tenant_id", "okres_od", "wersja" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vat_zapisy_tenant_id_data_vat_id",
                table: "vat_zapisy",
                columns: new[] { "tenant_id", "data_vat", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_vat_zapisy_tenant_id_miesiac",
                table: "vat_zapisy",
                columns: new[] { "tenant_id", "miesiac" });

            migrationBuilder.CreateIndex(
                name: "ux_vat_zapisy_dokument",
                table: "vat_zapisy",
                columns: new[] { "tenant_id", "dokument_id", "rodzaj" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE vat_zapisy ADD CONSTRAINT ck_vat_zapisy_status CHECK (
  (status = 'Oczekujacy' AND miesiac IS NULL AND powod_oczekiwania IS NOT NULL AND rozliczenie_id IS NULL)
  OR (status = 'Ujety' AND miesiac IS NOT NULL AND powod_oczekiwania IS NULL));
ALTER TABLE vat_zapisy ADD CONSTRAINT ck_vat_zapisy_miesiac CHECK (miesiac IS NULL OR EXTRACT(DAY FROM miesiac) = 1);
ALTER TABLE vat_zapisy ADD CONSTRAINT fk_vat_zapisy_rozliczenie FOREIGN KEY (rozliczenie_id) REFERENCES vat_rozliczenia (id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE vat_rozliczenia ADD CONSTRAINT ck_vat_rozliczenia_kwoty CHECK (
  wersja >= 1 AND do_wplaty >= 0 AND do_przeniesienia >= 0 AND (do_wplaty = 0 OR do_przeniesienia = 0) AND (wersja = 1 OR uzasadnienie IS NOT NULL));
CREATE INDEX ix_vat_zapisy_rozliczenie_id ON vat_zapisy (rozliczenie_id);");
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION vat_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['status', 'miesiac', 'data_vat', 'powod_oczekiwania', 'uzasadnienie', 'rozliczenie_id', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF TG_TABLE_NAME = 'vat_zapisy' AND to_jsonb(OLD) ->> 'rozliczenie_id' IS NULL THEN
            RETURN OLD;
        END IF;
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Rozliczonych danych VAT nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF TG_TABLE_NAME = 'vat_zapisy' AND to_jsonb(OLD) ->> 'rozliczenie_id' IS NULL
        AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Rozliczone dane VAT i treść zapisów są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER vat_zapisy_ochrona BEFORE UPDATE OR DELETE ON vat_zapisy FOR EACH ROW EXECUTE FUNCTION vat_ochrona();
CREATE TRIGGER vat_rozliczenia_ochrona BEFORE UPDATE OR DELETE ON vat_rozliczenia FOR EACH ROW EXECUTE FUNCTION vat_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("vat_rozliczenia"));
            migrationBuilder.Sql(TenantRls.Enable("vat_zapisy"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON vat_zapisy, vat_rozliczenia TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vat_zapisy");

            migrationBuilder.DropTable(
                name: "vat_rozliczenia");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS vat_ochrona();");
        }
    }
}
