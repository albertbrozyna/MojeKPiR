using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KsefUzgodnienia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_ksef_importy_srodowisko",
                table: "ksef_importy");

            migrationBuilder.AddColumn<string>(
                name: "zakres",
                table: "ksef_importy",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Zakup");

            migrationBuilder.CreateTable(
                name: "ksef_sprzedaz",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer_ksef = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                    numer_faktury = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    data_nadania = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    data_zapisu = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sprzedawca_nip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nabywca_rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    nabywca_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    nabywca_nazwa = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    netto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    brutto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kod_systemowy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    skrot = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    samofakturowanie = table.Column<bool>(type: "boolean", nullable: false),
                    wykryto_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_sprzedaz", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_wyjasnienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    regula = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    obiekt = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    obiekt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    drugi_id = table.Column<Guid>(type: "uuid", nullable: true),
                    odcisk = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    kto = table.Column<Guid>(type: "uuid", nullable: true),
                    kiedy_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cofnal_kto = table.Column<Guid>(type: "uuid", nullable: true),
                    cofnieto_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_wyjasnienia", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_ksef_importy_srodowisko",
                table: "ksef_importy",
                columns: new[] { "tenant_id", "srodowisko", "zakres" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ksef_sprzedaz_tenant_id_data_wystawienia",
                table: "ksef_sprzedaz",
                columns: new[] { "tenant_id", "data_wystawienia" });

            migrationBuilder.CreateIndex(
                name: "ix_ksef_sprzedaz_tenant_id_numer_faktury",
                table: "ksef_sprzedaz",
                columns: new[] { "tenant_id", "numer_faktury" });

            migrationBuilder.CreateIndex(
                name: "ux_ksef_sprzedaz_numer",
                table: "ksef_sprzedaz",
                columns: new[] { "tenant_id", "srodowisko", "numer_ksef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ksef_wyjasnienia_tenant_id_obiekt_id",
                table: "ksef_wyjasnienia",
                columns: new[] { "tenant_id", "obiekt_id" });

            migrationBuilder.CreateIndex(
                name: "ux_ksef_wyjasnienia_aktywne",
                table: "ksef_wyjasnienia",
                columns: new[] { "tenant_id", "srodowisko", "regula", "obiekt_id", "drugi_id" },
                unique: true,
                filter: "cofnieto_o IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.Sql(@"ALTER TABLE ksef_importy ADD CONSTRAINT ck_ksef_importy_zakres CHECK (zakres IN ('Zakup', 'Sprzedaz') AND (zakres = 'Zakup' OR domyslna_kategoria IS NULL));
ALTER TABLE ksef_sprzedaz ADD CONSTRAINT ck_ksef_sprzedaz CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND length(numer_ksef) > 0 AND length(numer_faktury) > 0 AND sprzedawca_nip ~ '^[0-9]{10}$' AND length(skrot) = 44);
ALTER TABLE ksef_wyjasnienia ADD CONSTRAINT ck_ksef_wyjasnienia CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND regula ~ '^[a-z0-9_]+$' AND obiekt ~ '^[a-z]$' AND odcisk ~ '^[0-9a-f]{64}$' AND btrim(uzasadnienie) <> ''
  AND (cofnal_kto IS NULL OR cofnieto_o IS NOT NULL));
CREATE FUNCTION ksef_uzgodnienia_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    pole text;
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Historia uzgodnień z KSeF jest niezmienna.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF TG_TABLE_NAME = 'ksef_sprzedaz' OR to_jsonb(OLD) ->> 'cofnieto_o' IS NOT NULL THEN
        RAISE EXCEPTION 'Historia uzgodnień z KSeF jest niezmienna.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    FOREACH pole IN ARRAY ARRAY['id', 'tenant_id', 'srodowisko', 'regula', 'obiekt', 'obiekt_id', 'drugi_id', 'odcisk', 'uzasadnienie', 'kto', 'kiedy_o'] LOOP
        IF to_jsonb(NEW) -> pole IS DISTINCT FROM to_jsonb(OLD) -> pole THEN
            RAISE EXCEPTION 'Wyjaśnienia różnicy nie można zmienić (%).', pole USING ERRCODE = 'insufficient_privilege';
        END IF;
    END LOOP;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER ksef_sprzedaz_ochrona BEFORE UPDATE OR DELETE ON ksef_sprzedaz FOR EACH ROW EXECUTE FUNCTION ksef_uzgodnienia_ochrona();
CREATE TRIGGER ksef_wyjasnienia_ochrona BEFORE UPDATE OR DELETE ON ksef_wyjasnienia FOR EACH ROW EXECUTE FUNCTION ksef_uzgodnienia_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("ksef_sprzedaz"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_wyjasnienia"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ksef_sprzedaz, ksef_wyjasnienia TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ksef_sprzedaz");

            migrationBuilder.DropTable(
                name: "ksef_wyjasnienia");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS ksef_uzgodnienia_ochrona(); DELETE FROM ksef_importy WHERE zakres <> 'Zakup'; ALTER TABLE ksef_importy DROP CONSTRAINT IF EXISTS ck_ksef_importy_zakres;");

            migrationBuilder.DropIndex(
                name: "ux_ksef_importy_srodowisko",
                table: "ksef_importy");

            migrationBuilder.DropColumn(
                name: "zakres",
                table: "ksef_importy");

            migrationBuilder.CreateIndex(
                name: "ux_ksef_importy_srodowisko",
                table: "ksef_importy",
                columns: new[] { "tenant_id", "srodowisko" },
                unique: true);
        }
    }
}
