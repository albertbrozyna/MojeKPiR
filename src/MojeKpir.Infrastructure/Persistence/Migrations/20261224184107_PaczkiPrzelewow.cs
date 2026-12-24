using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaczkiPrzelewow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "dodano_o",
                table: "kontrahent_rachunki",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<bool>(
                name: "mechanizm_podzielonej_platnosci",
                table: "dokumenty_zakupu",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "paczki_przelewow",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    rachunek_firmy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_realizacji = table.Column<DateOnly>(type: "date", nullable: false),
                    format = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    stan = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    liczba_pozycji = table.Column<int>(type: "integer", nullable: false),
                    suma = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    utworzyl_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dzien_weryfikacji = table.Column<DateOnly>(type: "date", nullable: true),
                    nazwa_pliku = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    skrot_pliku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    wygenerowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wygenerowal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_zaplaty = table.Column<DateOnly>(type: "date", nullable: true),
                    powod_anulowania = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    anulowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_paczki_przelewow", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "przelewy_ustawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dane = table.Column<string>(type: "jsonb", nullable: false),
                    rachunek_zus_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    rachunek_zus_maskowany = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_przelewy_ustawienia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "paczki_pliki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    paczka_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tresc_zaszyfrowana = table.Column<string>(type: "text", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_paczki_pliki", x => x.id);
                    table.ForeignKey(
                        name: "fk_paczki_pliki_paczki_przelewow_paczka_id",
                        column: x => x.paczka_id,
                        principalTable: "paczki_przelewow",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "paczki_pozycje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    paczka_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lp = table.Column<int>(type: "integer", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    rozrachunek_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rachunek_kontrahenta_id = table.Column<Guid>(type: "uuid", nullable: true),
                    odbiorca_nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    odbiorca_adres1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    odbiorca_adres2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    odbiorca_nip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    rachunek_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    rachunek_maskowany = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tytul = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: true),
                    numer_dokumentu = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: true),
                    mpp = table.Column<bool>(type: "boolean", nullable: false),
                    kwota_vat = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    symbol = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    okres = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    akceptacja_uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    akceptacja_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    akceptacja_uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    akceptacja_kody = table.Column<string>(type: "jsonb", nullable: true),
                    zapis_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zapis_utworzony = table.Column<bool>(type: "boolean", nullable: false),
                    wyniki = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_paczki_pozycje", x => x.id);
                    table.ForeignKey(
                        name: "fk_paczki_pozycje_paczki_przelewow_paczka_id",
                        column: x => x.paczka_id,
                        principalTable: "paczki_przelewow",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_paczki_pliki_paczka_id",
                table: "paczki_pliki",
                column: "paczka_id");

            migrationBuilder.CreateIndex(
                name: "ix_paczki_pliki_tenant_id_paczka_id",
                table: "paczki_pliki",
                columns: new[] { "tenant_id", "paczka_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_paczki_pozycje_paczka_id",
                table: "paczki_pozycje",
                column: "paczka_id");

            migrationBuilder.CreateIndex(
                name: "ix_paczki_pozycje_tenant_id_rozrachunek_id",
                table: "paczki_pozycje",
                columns: new[] { "tenant_id", "rozrachunek_id" });

            migrationBuilder.CreateIndex(
                name: "ux_paczki_pozycje_zapis",
                table: "paczki_pozycje",
                columns: new[] { "tenant_id", "zapis_id" },
                unique: true,
                filter: "zapis_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_paczki_przelewow_otwarte",
                table: "paczki_przelewow",
                column: "tenant_id",
                filter: "stan IN ('Robocza', 'Zweryfikowana', 'Wygenerowana')");

            migrationBuilder.CreateIndex(
                name: "ix_paczki_przelewow_tenant_id_data_realizacji",
                table: "paczki_przelewow",
                columns: new[] { "tenant_id", "data_realizacji" });

            migrationBuilder.CreateIndex(
                name: "ix_paczki_przelewow_tenant_id_utworzono_o_id",
                table: "paczki_przelewow",
                columns: new[] { "tenant_id", "utworzono_o", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_przelewy_ustawienia_firma",
                table: "przelewy_ustawienia",
                column: "tenant_id",
                unique: true);

            // Rachunki sprzed tej wersji: dzień dodania wynika z identyfikatora (UUIDv7). USING obejmuje wszystkie wiersze, bo RLS nie dotyczy zmiany typu kolumny.
            migrationBuilder.Sql(@"ALTER TABLE kontrahent_rachunki ALTER COLUMN dodano_o DROP DEFAULT;
ALTER TABLE kontrahent_rachunki ALTER COLUMN dodano_o TYPE timestamptz USING (
  CASE WHEN substr(id::text, 15, 1) = '7' THEN to_timestamp(('x' || lpad(replace(left(id::text, 13), '-', ''), 16, '0'))::bit(64)::bigint / 1000.0) ELSE now() END);
ALTER TABLE kontrahent_rachunki ALTER COLUMN dodano_o SET DEFAULT now();");
            migrationBuilder.Sql(@"ALTER TABLE paczki_przelewow ADD CONSTRAINT ck_paczki_przelewow CHECK (
  stan IN ('Robocza', 'Zweryfikowana', 'Wygenerowana', 'Zrealizowana', 'Anulowana') AND liczba_pozycji BETWEEN 1 AND 500 AND suma > 0
  AND (stan <> 'Zweryfikowana' OR dzien_weryfikacji IS NOT NULL) AND (stan IN ('Robocza', 'Zweryfikowana')) <= (skrot_pliku IS NULL)
  AND (stan IN ('Wygenerowana', 'Zrealizowana')) <= (skrot_pliku IS NOT NULL) AND (skrot_pliku IS NULL OR skrot_pliku ~ '^[0-9a-f]{64}$')
  AND (skrot_pliku IS NULL) = (wygenerowano_o IS NULL) AND (skrot_pliku IS NULL) = (nazwa_pliku IS NULL)
  AND (stan = 'Zrealizowana') = (data_zaplaty IS NOT NULL) AND (stan = 'Anulowana') = (powod_anulowania IS NOT NULL));
ALTER TABLE paczki_pozycje ADD CONSTRAINT ck_paczki_pozycje CHECK (
  lp > 0 AND kwota > 0 AND odbiorca_nazwa <> '' AND rachunek_zaszyfrowany <> '' AND jsonb_typeof(wyniki) = 'array'
  AND (NOT mpp OR (kwota_vat > 0 AND kwota_vat <= kwota AND numer_dokumentu IS NOT NULL AND odbiorca_nip ~ '^[0-9]{10}$'))
  AND (akceptacja_uzytkownik_id IS NULL) = (akceptacja_o IS NULL) AND (akceptacja_o IS NULL) = (akceptacja_uzasadnienie IS NULL)
  AND (akceptacja_uzasadnienie IS NULL) = (akceptacja_kody IS NULL));
ALTER TABLE paczki_pliki ADD CONSTRAINT ck_paczki_pliki CHECK (tresc_zaszyfrowana <> '');
ALTER TABLE przelewy_ustawienia ADD CONSTRAINT ck_przelewy_ustawienia CHECK (jsonb_typeof(dane) = 'object' AND (rachunek_zus_zaszyfrowany IS NULL) = (rachunek_zus_maskowany IS NULL));
CREATE FUNCTION paczki_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[];
    otwarta boolean;
BEGIN
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    IF TG_TABLE_NAME = 'paczki_pozycje' THEN
        SELECT p.stan IN ('Robocza', 'Zweryfikowana') INTO otwarta FROM paczki_przelewow p WHERE p.id = OLD.paczka_id;
        IF TG_OP = 'DELETE' THEN
            IF otwarta THEN
                RETURN OLD;
            END IF;
        ELSE
            -- Treść przelewu nigdy się nie zmienia: zmiana paczki zastępuje pozycje nowymi.
            zmienne := ARRAY['rachunek_zaszyfrowany', 'xmin'];
            IF otwarta THEN
                zmienne := zmienne || ARRAY['wyniki', 'akceptacja_uzytkownik_id', 'akceptacja_o', 'akceptacja_uzasadnienie', 'akceptacja_kody'];
            END IF;
            IF to_jsonb(OLD) ->> 'zapis_id' IS NULL THEN
                zmienne := zmienne || ARRAY['zapis_id', 'zapis_utworzony'];
            END IF;
        END IF;
    ELSIF TG_TABLE_NAME = 'paczki_pliki' THEN
        zmienne := ARRAY['tresc_zaszyfrowana', 'xmin'];
    ELSIF TG_OP = 'UPDATE' THEN
        IF to_jsonb(OLD) ->> 'stan' IN ('Robocza', 'Zweryfikowana') THEN
            RETURN NEW;
        END IF;
        zmienne := ARRAY['xmin'];
        IF to_jsonb(OLD) ->> 'stan' = 'Wygenerowana' AND to_jsonb(NEW) ->> 'stan' IN ('Zrealizowana', 'Anulowana') THEN
            zmienne := zmienne || ARRAY['stan', 'data_zaplaty', 'powod_anulowania', 'anulowano_o'];
        END IF;
    END IF;
    IF TG_OP = 'UPDATE' AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Paczka przelewów z plikiem i treść przelewów są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER paczki_przelewow_ochrona BEFORE UPDATE OR DELETE ON paczki_przelewow FOR EACH ROW EXECUTE FUNCTION paczki_ochrona();
CREATE TRIGGER paczki_pozycje_ochrona BEFORE UPDATE OR DELETE ON paczki_pozycje FOR EACH ROW EXECUTE FUNCTION paczki_ochrona();
CREATE TRIGGER paczki_pliki_ochrona BEFORE UPDATE OR DELETE ON paczki_pliki FOR EACH ROW EXECUTE FUNCTION paczki_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("paczki_przelewow"));
            migrationBuilder.Sql(TenantRls.Enable("paczki_pozycje"));
            migrationBuilder.Sql(TenantRls.Enable("paczki_pliki"));
            migrationBuilder.Sql(TenantRls.Enable("przelewy_ustawienia"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON paczki_przelewow, paczki_pozycje, paczki_pliki, przelewy_ustawienia TO mojekpir_app;
    -- Przeszyfrowanie po rotacji klucza firmy; bez tego prawa rotacja kończyła się błędem.
    GRANT UPDATE (numer_zaszyfrowany) ON kontrahent_rachunki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "paczki_pliki");

            migrationBuilder.DropTable(
                name: "paczki_pozycje");

            migrationBuilder.DropTable(
                name: "przelewy_ustawienia");

            migrationBuilder.DropTable(
                name: "paczki_przelewow");

            migrationBuilder.DropColumn(
                name: "dodano_o",
                table: "kontrahent_rachunki");

            migrationBuilder.DropColumn(
                name: "mechanizm_podzielonej_platnosci",
                table: "dokumenty_zakupu");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS paczki_ochrona();");
        }
    }
}
