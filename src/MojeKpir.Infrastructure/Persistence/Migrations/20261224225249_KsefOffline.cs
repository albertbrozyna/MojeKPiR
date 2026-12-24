using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KsefOffline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "skrot_korygowanej",
                table: "ksef_wysylki",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "zadeklarowana_offline",
                table: "ksef_wysylki",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ksef_certyfikaty_offline",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer_seryjny = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    poswiadczenie_zaszyfrowane = table.Column<string>(type: "text", nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    opis_odcisk = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    opis_podmiot = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    opis_wazne_do = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    opis_wazne_od = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_certyfikaty_offline", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_komunikaty",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    od_dnia = table.Column<DateOnly>(type: "date", nullable: false),
                    do_dnia = table.Column<DateOnly>(type: "date", nullable: true),
                    podstawa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    uniewazniony = table.Column<bool>(type: "boolean", nullable: false),
                    wprowadzil_kto = table.Column<Guid>(type: "uuid", nullable: true),
                    wprowadzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_komunikaty", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_offline",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    faktura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wysylka_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer_faktury = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    tryb = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    komunikat_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    skrot_pierwotny = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    adres_certyfikatu = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    termin = table.Column<DateOnly>(type: "date", nullable: true),
                    po_terminie = table.Column<bool>(type: "boolean", nullable: false),
                    wystawil_kto = table.Column<Guid>(type: "uuid", nullable: true),
                    wystawiono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_offline", x => x.id);
                    table.ForeignKey(
                        name: "fk_ksef_offline_ksef_komunikaty_komunikat_id",
                        column: x => x.komunikat_id,
                        principalTable: "ksef_komunikaty",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ksef_offline_ksef_wysylki_wysylka_id",
                        column: x => x.wysylka_id,
                        principalTable: "ksef_wysylki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_ksef_certyfikaty_offline_srodowisko",
                table: "ksef_certyfikaty_offline",
                columns: new[] { "tenant_id", "srodowisko" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ksef_komunikaty_tenant_id_od_dnia",
                table: "ksef_komunikaty",
                columns: new[] { "tenant_id", "od_dnia" });

            migrationBuilder.CreateIndex(
                name: "ix_ksef_offline_komunikat_id",
                table: "ksef_offline",
                column: "komunikat_id");

            migrationBuilder.CreateIndex(
                name: "ix_ksef_offline_tenant_id_termin",
                table: "ksef_offline",
                columns: new[] { "tenant_id", "termin" });

            migrationBuilder.CreateIndex(
                name: "ix_ksef_offline_wysylka_id",
                table: "ksef_offline",
                column: "wysylka_id");

            migrationBuilder.CreateIndex(
                name: "ux_ksef_offline_faktura",
                table: "ksef_offline",
                columns: new[] { "tenant_id", "faktura_id", "srodowisko" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE ksef_wysylki ADD CONSTRAINT ck_ksef_wysylki_offline CHECK (skrot_korygowanej IS NULL OR (zadeklarowana_offline AND length(skrot_korygowanej) = 44));
ALTER TABLE ksef_certyfikaty_offline ADD CONSTRAINT ck_ksef_certyfikaty_offline CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND numer_seryjny ~ '^[0-9A-F]+$' AND length(poswiadczenie_zaszyfrowane) > 0 AND opis_wazne_do IS NOT NULL);
ALTER TABLE ksef_komunikaty ADD CONSTRAINT ck_ksef_komunikaty CHECK (
  rodzaj IN ('Niedostepnosc', 'Awaria', 'AwariaCalkowita') AND (do_dnia IS NULL OR do_dnia >= od_dnia) AND podstawa <> '');
ALTER TABLE ksef_offline ADD CONSTRAINT ck_ksef_offline CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND tryb IN ('Offline24', 'Niedostepnosc', 'Awaria') AND (tryb = 'Offline24') = (komunikat_id IS NULL)
  AND status IN ('Wystawiona', 'Oczekuje', 'Przyjeta', 'Odrzucona', 'Przeterminowana', 'Zwolniona') AND length(skrot_pierwotny) = 44 AND adres_certyfikatu LIKE 'https://%' AND uzasadnienie <> ''
  AND (status <> 'Przeterminowana' OR po_terminie) AND (NOT po_terminie OR termin IS NOT NULL) AND (status <> 'Zwolniona' OR termin IS NULL));
CREATE FUNCTION ksef_offline_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    stale text[];
    pole text;
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Historia faktur offline jest niezmienna.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF TG_TABLE_NAME = 'ksef_komunikaty' THEN
        stale := ARRAY['id', 'tenant_id', 'rodzaj', 'od_dnia', 'podstawa', 'wprowadzil_kto', 'wprowadzono_o'];
        IF to_jsonb(OLD) -> 'uniewazniony' = 'true'::jsonb THEN
            stale := stale || ARRAY['uniewazniony', 'do_dnia'];
        END IF;
    ELSE
        stale := ARRAY['id', 'tenant_id', 'faktura_id', 'numer_faktury', 'data_wystawienia', 'srodowisko', 'tryb', 'komunikat_id', 'uzasadnienie', 'skrot_pierwotny', 'wystawil_kto', 'wystawiono_o'];
        IF NEW.wysylka_id = OLD.wysylka_id THEN
            stale := stale || ARRAY['adres_certyfikatu'];
        END IF;
        IF OLD.status = 'Przyjeta' THEN
            stale := stale || ARRAY['status', 'wysylka_id', 'termin', 'po_terminie'];
        END IF;
    END IF;
    FOREACH pole IN ARRAY stale LOOP
        IF to_jsonb(NEW) -> pole IS DISTINCT FROM to_jsonb(OLD) -> pole THEN
            RAISE EXCEPTION 'Danych faktury offline nie można zmienić (%).', pole USING ERRCODE = 'insufficient_privilege';
        END IF;
    END LOOP;
    RETURN NEW;
END;
$fn$;
CREATE FUNCTION ksef_offline_wysylka() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM ksef_wysylki w WHERE w.id = NEW.wysylka_id AND w.tenant_id = NEW.tenant_id AND w.faktura_id = NEW.faktura_id AND w.srodowisko = NEW.srodowisko
        AND w.zadeklarowana_offline) THEN
        RAISE EXCEPTION 'Wysyłka nie należy do tej faktury offline.' USING ERRCODE = 'check_violation';
    END IF;
    RETURN NULL;
END;
$fn$;
CREATE CONSTRAINT TRIGGER ksef_offline_wysylka AFTER INSERT OR UPDATE OF wysylka_id ON ksef_offline DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION ksef_offline_wysylka();
CREATE TRIGGER ksef_offline_ochrona BEFORE UPDATE OR DELETE ON ksef_offline FOR EACH ROW EXECUTE FUNCTION ksef_offline_ochrona();
CREATE TRIGGER ksef_komunikaty_ochrona BEFORE UPDATE OR DELETE ON ksef_komunikaty FOR EACH ROW EXECUTE FUNCTION ksef_offline_ochrona();");
            migrationBuilder.Sql(OchronaWysylek(
                ", 'skrot_korygowanej'",
                @"
    IF to_jsonb(NEW) -> 'zadeklarowana_offline' IS DISTINCT FROM to_jsonb(OLD) -> 'zadeklarowana_offline'
        AND (OLD.zadeklarowana_offline OR OLD.sesja_id IS NOT NULL OR OLD.status NOT IN ('Oczekuje', 'Wstrzymana')) THEN
        RAISE EXCEPTION 'Danych wysyłki do KSeF nie można zmienić (zadeklarowana_offline).' USING ERRCODE = 'insufficient_privilege';
    END IF;"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_certyfikaty_offline"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_komunikaty"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_offline"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ksef_certyfikaty_offline, ksef_komunikaty, ksef_offline TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(OchronaWysylek(string.Empty, string.Empty));
            migrationBuilder.DropTable(
                name: "ksef_certyfikaty_offline");

            migrationBuilder.DropTable(
                name: "ksef_offline");

            migrationBuilder.DropTable(
                name: "ksef_komunikaty");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS ksef_offline_ochrona(); DROP FUNCTION IF EXISTS ksef_offline_wysylka(); ALTER TABLE ksef_wysylki DROP CONSTRAINT IF EXISTS ck_ksef_wysylki_offline;");

            migrationBuilder.DropColumn(
                name: "skrot_korygowanej",
                table: "ksef_wysylki");

            migrationBuilder.DropColumn(
                name: "zadeklarowana_offline",
                table: "ksef_wysylki");
        }

        /// <summary>Ochrona archiwum wysyłek (jak w <c>KsefWysylka</c>) z polami trybu offline.</summary>
        private static string OchronaWysylek(string dodatkowe, string warunek) => @"CREATE OR REPLACE FUNCTION ksef_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    stale text[] := ARRAY['id', 'tenant_id', 'faktura_id', 'numer_faktury', 'data_wystawienia', 'nip_sprzedawcy', 'srodowisko', 'skrot', 'rozmiar', 'zlecono_przez', 'zlecono_o',
        'formularz_kod', 'formularz_kod_systemowy', 'formularz_wersja_schemy'" + dodatkowe + @"];
    pole text;
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Archiwum KSeF jest niezmienne.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF TG_TABLE_NAME = 'ksef_pliki' THEN
        RAISE EXCEPTION 'Archiwum KSeF jest niezmienne.' USING ERRCODE = 'insufficient_privilege';
    END IF;" + warunek + @"
    IF to_jsonb(OLD) ->> 'numer_ksef' IS NOT NULL THEN
        stale := stale || ARRAY['status', 'numer_ksef', 'data_nadania', 'offline', 'ref_sesji', 'ref_faktury'];
    ELSIF to_jsonb(OLD) ->> 'status' = 'Odrzucona' THEN
        stale := stale || ARRAY['status', 'numer_ksef', 'kod_bledu', 'opis_bledu'];
    END IF;
    FOREACH pole IN ARRAY stale LOOP
        IF to_jsonb(NEW) -> pole IS DISTINCT FROM to_jsonb(OLD) -> pole THEN
            RAISE EXCEPTION 'Danych wysyłki do KSeF nie można zmienić (%).', pole USING ERRCODE = 'insufficient_privilege';
        END IF;
    END LOOP;
    RETURN NEW;
END;
$fn$;";
    }
}
