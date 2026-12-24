using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KsefZakupy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ksef_importy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    srodowisko = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    nip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    automatyczny = table.Column<bool>(type: "boolean", nullable: false),
                    od_dnia = table.Column<DateOnly>(type: "date", nullable: false),
                    interwal_minut = table.Column<int>(type: "integer", nullable: false),
                    domyslna_kategoria = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    punkt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hwm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    nastepny_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wstrzymany_do = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zajety_do = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    przebieg = table.Column<int>(type: "integer", nullable: false),
                    rozpoczety_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    kompletny_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    nowe = table.Column<int>(type: "integer", nullable: false),
                    proby = table.Column<int>(type: "integer", nullable: false),
                    kod_bledu = table.Column<int>(type: "integer", nullable: true),
                    opis_bledu = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    zlecono_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_importy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_zakupy",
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
                    sprzedawca_nazwa = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    netto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vat = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    brutto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kod_systemowy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    skrot = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    samofakturowanie = table.Column<bool>(type: "boolean", nullable: false),
                    zalacznik = table.Column<bool>(type: "boolean", nullable: false),
                    wykryto_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status_pliku = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    proby = table.Column<int>(type: "integer", nullable: false),
                    nastepna_proba_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    problem = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    opis_problemu = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: true),
                    powiazana = table.Column<bool>(type: "boolean", nullable: false),
                    powod = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    rozpatrzyl_kto = table.Column<Guid>(type: "uuid", nullable: true),
                    rozpatrzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_zakupy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ksef_zakupy_pliki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    faktura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    skrot = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false),
                    tresc = table.Column<byte[]>(type: "bytea", nullable: false),
                    pobrano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ksef_zakupy_pliki", x => x.id);
                    table.ForeignKey(
                        name: "fk_ksef_zakupy_pliki_ksef_zakupy_faktura_id",
                        column: x => x.faktura_id,
                        principalTable: "ksef_zakupy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_ksef_importy_srodowisko",
                table: "ksef_importy",
                columns: new[] { "tenant_id", "srodowisko" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ksef_zakupy_tenant_id_data_nadania",
                table: "ksef_zakupy",
                columns: new[] { "tenant_id", "data_nadania" });

            migrationBuilder.CreateIndex(
                name: "ix_ksef_zakupy_tenant_id_dokument_id",
                table: "ksef_zakupy",
                columns: new[] { "tenant_id", "dokument_id" },
                filter: "dokument_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_ksef_zakupy_tenant_id_nastepna_proba_o",
                table: "ksef_zakupy",
                columns: new[] { "tenant_id", "nastepna_proba_o" },
                filter: "nastepna_proba_o IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_ksef_zakupy_numer",
                table: "ksef_zakupy",
                columns: new[] { "tenant_id", "srodowisko", "numer_ksef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_ksef_zakupy_pliki_faktura",
                table: "ksef_zakupy_pliki",
                column: "faktura_id",
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE ksef_importy ADD CONSTRAINT ck_ksef_importy CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND nip ~ '^[0-9]{10}$' AND interwal_minut BETWEEN 15 AND 1440 AND nowe >= 0 AND proby >= 0 AND przebieg >= 0);
ALTER TABLE ksef_zakupy ADD CONSTRAINT ck_ksef_zakupy CHECK (
  srodowisko IN ('Test', 'Demo', 'Produkcja') AND status IN ('Wykryta', 'Zaimportowana', 'Pominieta') AND status_pliku IN ('Oczekuje', 'Pobrany', 'Blad') AND length(numer_ksef) > 0
  AND sprzedawca_nip ~ '^[0-9]{10}$' AND length(skrot) = 44 AND proby >= 0 AND (status = 'Zaimportowana') = (dokument_id IS NOT NULL) AND (status = 'Pominieta') = (powod IS NOT NULL)
  AND (NOT powiazana OR status = 'Zaimportowana') AND (status_pliku = 'Oczekuje') = (nastepna_proba_o IS NOT NULL) AND (status_pliku <> 'Blad' OR problem IS NOT NULL));
ALTER TABLE ksef_zakupy_pliki ADD CONSTRAINT ck_ksef_zakupy_pliki CHECK (octet_length(tresc) > 0 AND skrot = encode(sha256(tresc), 'base64'));
CREATE FUNCTION ksef_zakupy_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    pole text;
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NOT EXISTS (SELECT 1 FROM ksef_zakupy z WHERE z.id = NEW.faktura_id AND z.tenant_id = NEW.tenant_id AND z.skrot = NEW.skrot) THEN
            RAISE EXCEPTION 'Skrót pliku nie zgadza się z danymi faktury z KSeF.' USING ERRCODE = 'check_violation';
        END IF;
        RETURN NEW;
    END IF;
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    IF TG_OP = 'DELETE' OR TG_TABLE_NAME = 'ksef_zakupy_pliki' THEN
        RAISE EXCEPTION 'Archiwum KSeF jest niezmienne.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    FOREACH pole IN ARRAY ARRAY['id', 'tenant_id', 'srodowisko', 'numer_ksef', 'numer_faktury', 'data_wystawienia', 'data_nadania', 'data_zapisu', 'sprzedawca_nip', 'sprzedawca_nazwa',
        'netto', 'vat', 'brutto', 'waluta', 'rodzaj', 'kod_systemowy', 'skrot', 'samofakturowanie', 'zalacznik', 'wykryto_o'] LOOP
        IF to_jsonb(NEW) -> pole IS DISTINCT FROM to_jsonb(OLD) -> pole THEN
            RAISE EXCEPTION 'Danych faktury z KSeF nie można zmienić (%).', pole USING ERRCODE = 'insufficient_privilege';
        END IF;
    END LOOP;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER ksef_zakupy_ochrona BEFORE UPDATE OR DELETE ON ksef_zakupy FOR EACH ROW EXECUTE FUNCTION ksef_zakupy_ochrona();
CREATE TRIGGER ksef_zakupy_pliki_ochrona BEFORE INSERT OR UPDATE OR DELETE ON ksef_zakupy_pliki FOR EACH ROW EXECUTE FUNCTION ksef_zakupy_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("ksef_importy"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_zakupy"));
            migrationBuilder.Sql(TenantRls.Enable("ksef_zakupy_pliki"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ksef_importy, ksef_zakupy, ksef_zakupy_pliki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ksef_importy");

            migrationBuilder.DropTable(
                name: "ksef_zakupy_pliki");

            migrationBuilder.DropTable(
                name: "ksef_zakupy");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS ksef_zakupy_ochrona();");
        }
    }
}
