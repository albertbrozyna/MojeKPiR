using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KsefWysylka : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ksef_polaczenia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    metoda = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    nip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    poswiadczenie_zaszyfrowane = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sprawdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    opis_bledu = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    poswiadczenie_odcisk = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    poswiadczenie_podmiot = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    poswiadczenie_wazne_do = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    poswiadczenie_wazne_od = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_polaczenia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_sesje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    referencja = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kod_statusu = table.Column<int>(type: "integer", nullable: true),
                    opis_statusu = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    otwarta_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    wazna_do = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zamknieta_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_sesje", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_wysylki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    faktura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer_faktury = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    nip_sprzedawcy = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    skrot = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    rozmiar = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    proby = table.Column<int>(type: "integer", nullable: false),
                    nastepna_proba_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sesja_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ref_sesji = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ref_faktury = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    numer_ksef = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: true),
                    data_nadania = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    offline = table.Column<bool>(type: "boolean", nullable: false),
                    kod_bledu = table.Column<int>(type: "integer", nullable: true),
                    opis_bledu = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ma_upo = table.Column<bool>(type: "boolean", nullable: false),
                    zlecono_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    zlecono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    przeslano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zakonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    formularz_kod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    formularz_kod_systemowy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    formularz_wersja_schemy = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_wysylki", x => x.id);
                    table.ForeignKey(
                        name: "fk_ksef_wysylki_ksef_sesje_sesja_id",
                        column: x => x.sesja_id,
                        principalTable: "ksef_sesje",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ksef_pliki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wysylka_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    skrot = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    tresc = table.Column<byte[]>(type: "bytea", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_pliki", x => x.id);
                    table.ForeignKey(
                        name: "fk_ksef_pliki_ksef_wysylki_wysylka_id",
                        column: x => x.wysylka_id,
                        principalTable: "ksef_wysylki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ksef_pliki_wysylka_id",
                table: "ksef_pliki",
                column: "wysylka_id");

            migrationBuilder.CreateIndex(
                name: "ux_ksef_pliki_rodzaj",
                table: "ksef_pliki",
                columns: new[] { "tenant_id", "wysylka_id", "rodzaj" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ksef_polaczenia_firma",
                table: "ksef_polaczenia",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ksef_sesje_tenant_id_otwarta_o",
                table: "ksef_sesje",
                columns: new[] { "tenant_id", "otwarta_o" });

            migrationBuilder.CreateIndex(
                name: "ix_ksef_wysylki_sesja_id",
                table: "ksef_wysylki",
                column: "sesja_id");

            migrationBuilder.CreateIndex(
                name: "ix_ksef_wysylki_tenant_id_nastepna_proba_o",
                table: "ksef_wysylki",
                columns: new[] { "tenant_id", "nastepna_proba_o" },
                filter: "nastepna_proba_o IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_ksef_wysylki_tenant_id_zlecono_o",
                table: "ksef_wysylki",
                columns: new[] { "tenant_id", "zlecono_o" });

            migrationBuilder.CreateIndex(
                name: "ux_ksef_wysylki_aktywna",
                table: "ksef_wysylki",
                columns: new[] { "tenant_id", "faktura_id", "srodowisko" },
                unique: true,
                filter: "status <> 'Odrzucona'");

            migrationBuilder.CreateIndex(
                name: "ux_ksef_wysylki_numer",
                table: "ksef_wysylki",
                columns: new[] { "tenant_id", "srodowisko", "numer_ksef" },
                unique: true,
                filter: "numer_ksef IS NOT NULL");

            migrationBuilder.Sql(@"ALTER TABLE ksef_polaczenia ADD CONSTRAINT ck_ksef_polaczenia CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND metoda IN ('Token', 'Certyfikat') AND nip ~ '^[0-9]{10}$' AND length(poswiadczenie_zaszyfrowane) > 0);
ALTER TABLE ksef_sesje ADD CONSTRAINT ck_ksef_sesje CHECK (srodowisko IN ('Test', 'Demo', 'Produkcja') AND referencja <> '');
ALTER TABLE ksef_pliki ADD CONSTRAINT ck_ksef_pliki CHECK (rodzaj IN ('Faktura', 'Upo') AND octet_length(tresc) > 0 AND skrot = encode(sha256(tresc), 'base64'));
ALTER TABLE ksef_wysylki ADD CONSTRAINT ck_ksef_wysylki CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND status IN ('Oczekuje', 'Przesylana', 'Przetwarzana', 'Przyjeta', 'Odrzucona', 'Wstrzymana') AND rozmiar > 0 AND proby >= 0
  AND (status = 'Przyjeta') = (numer_ksef IS NOT NULL) AND (numer_ksef IS NULL) = (data_nadania IS NULL) AND (NOT ma_upo OR status = 'Przyjeta')
  AND (status NOT IN ('Przesylana', 'Przetwarzana') OR ref_sesji IS NOT NULL) AND (status <> 'Przetwarzana' OR ref_faktury IS NOT NULL)
  AND (status <> 'Oczekuje' OR ref_sesji IS NULL));
CREATE FUNCTION ksef_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    stale text[] := ARRAY['id', 'tenant_id', 'faktura_id', 'numer_faktury', 'data_wystawienia', 'nip_sprzedawcy', 'srodowisko', 'skrot', 'rozmiar', 'zlecono_przez', 'zlecono_o',
        'formularz_kod', 'formularz_kod_systemowy', 'formularz_wersja_schemy'];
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
    END IF;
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
$fn$;
CREATE TRIGGER ksef_wysylki_ochrona BEFORE UPDATE OR DELETE ON ksef_wysylki FOR EACH ROW EXECUTE FUNCTION ksef_ochrona();
CREATE TRIGGER ksef_pliki_ochrona BEFORE UPDATE OR DELETE ON ksef_pliki FOR EACH ROW EXECUTE FUNCTION ksef_ochrona();");
            migrationBuilder.Sql(OchronaVat(", 'numer_ksef'"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_polaczenia"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_sesje"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_wysylki"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_pliki"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ksef_polaczenia, ksef_sesje, ksef_wysylki, ksef_pliki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ksef_pliki");

            migrationBuilder.DropTable(
                name: "ksef_polaczenia");

            migrationBuilder.DropTable(
                name: "ksef_wysylki");

            migrationBuilder.DropTable(
                name: "ksef_sesje");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS ksef_ochrona();");
            migrationBuilder.Sql(OchronaVat(string.Empty));
        }

        /// <summary>Ochrona ewidencji VAT (jak w <c>VatOznaczeniaJpk</c>): numer KSeF faktury można dopisać, dopóki zapis nie jest rozliczony.</summary>
        private static string OchronaVat(string dodatkowe) => @"CREATE OR REPLACE FUNCTION vat_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['status', 'miesiac', 'data_vat', 'powod_oczekiwania', 'uzasadnienie', 'rozliczenie_id', 'oznaczenia', 'xmin'" + dodatkowe + @"];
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
    IF TG_TABLE_NAME = 'vat_zapisy' AND (to_jsonb(NEW) - ARRAY['oznaczenia', 'xmin']) IS NOT DISTINCT FROM (to_jsonb(OLD) - ARRAY['oznaczenia', 'xmin']) THEN
        RETURN NEW;
    END IF;
    IF TG_TABLE_NAME = 'vat_zapisy' AND to_jsonb(OLD) ->> 'rozliczenie_id' IS NULL
        AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Rozliczone dane VAT i treść zapisów są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;";
    }
}
