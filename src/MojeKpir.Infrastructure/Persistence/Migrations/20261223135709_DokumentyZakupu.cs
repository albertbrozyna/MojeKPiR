using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DokumentyZakupu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dokumenty_zakupu",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    typ_dokumentu = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer_obcy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    numer_normalny = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    numer_ksef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    dostawca = table.Column<string>(type: "jsonb", nullable: true),
                    dostawca_nip = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    data_sprzedazy = table.Column<DateOnly>(type: "date", nullable: true),
                    data_wplywu = table.Column<DateOnly>(type: "date", nullable: true),
                    termin_platnosci = table.Column<DateOnly>(type: "date", nullable: true),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    kurs = table.Column<string>(type: "jsonb", nullable: true),
                    uwagi = table.Column<string>(type: "character varying(3500)", maxLength: 3500, nullable: true),
                    netto_razem = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    vat_razem = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    brutto_razem = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    vat_odliczony = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    koszt_razem = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    nie_duplikat = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    anulowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    powod_anulowania = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    pola_wlasne = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    pozycje = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dokumenty_zakupu", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kategorie_kosztow",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kod = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nazwa = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    pole_kpir = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    procent_vat = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    procent_kup = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    aktywna = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kategorie_kosztow", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dokumenty_zakupu_pola_wlasne_gin",
                table: "dokumenty_zakupu",
                column: "pola_wlasne")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_dokumenty_zakupu_tenant_id_data_wystawienia_id",
                table: "dokumenty_zakupu",
                columns: new[] { "tenant_id", "data_wystawienia", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_dokumenty_zakupu_tenant_id_kontrahent_id",
                table: "dokumenty_zakupu",
                columns: new[] { "tenant_id", "kontrahent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_dokumenty_zakupu_tenant_id_numer_normalny",
                table: "dokumenty_zakupu",
                columns: new[] { "tenant_id", "numer_normalny" });

            migrationBuilder.CreateIndex(
                name: "ux_dokumenty_zakupu_ksef",
                table: "dokumenty_zakupu",
                columns: new[] { "tenant_id", "numer_ksef" },
                unique: true,
                filter: "status = 'Zatwierdzony' AND numer_ksef IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dokumenty_zakupu_numer",
                table: "dokumenty_zakupu",
                columns: new[] { "tenant_id", "dostawca_nip", "numer_normalny", "rok" },
                unique: true,
                filter: "status = 'Zatwierdzony' AND dostawca_nip IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_kategorie_kosztow_kod",
                table: "kategorie_kosztow",
                columns: new[] { "tenant_id", "kod" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE dokumenty_zakupu ADD CONSTRAINT ck_dokumenty_zakupu_status CHECK (
  (status = 'Szkic' AND zatwierdzono_o IS NULL AND anulowano_o IS NULL)
  OR (status = 'Zatwierdzony' AND zatwierdzono_o IS NOT NULL AND anulowano_o IS NULL)
  OR (status = 'Anulowany' AND zatwierdzono_o IS NOT NULL AND anulowano_o IS NOT NULL AND powod_anulowania IS NOT NULL));
ALTER TABLE dokumenty_zakupu ADD CONSTRAINT ck_dokumenty_zakupu_sumy CHECK (
  brutto_razem = netto_razem + vat_razem AND netto_razem >= 0 AND vat_razem >= 0
  AND (status = 'Szkic' OR (koszt_razem IS NOT NULL AND vat_odliczony IS NOT NULL AND dostawca IS NOT NULL)));
ALTER TABLE kategorie_kosztow ADD CONSTRAINT ck_kategorie_kosztow_procenty CHECK (procent_vat BETWEEN 0 AND 100 AND procent_kup BETWEEN 0 AND 100);");
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION dokumenty_zakupu_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    pomijane text[] := ARRAY['pola_wlasne', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.status <> 'Szkic' THEN
            IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'Zatwierdzonego dokumentu zakupu nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.status = 'Szkic' THEN
        RETURN NEW;
    END IF;
    IF OLD.status = 'Zatwierdzony' AND NEW.status = 'Anulowany' THEN
        pomijane := pomijane || ARRAY['status', 'anulowano_o', 'powod_anulowania'];
    END IF;
    IF (to_jsonb(NEW) - pomijane) IS DISTINCT FROM (to_jsonb(OLD) - pomijane) THEN
        RAISE EXCEPTION 'Zatwierdzony dokument zakupu jest niezmienny (można go tylko anulować).' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER dokumenty_zakupu_ochrona BEFORE UPDATE OR DELETE ON dokumenty_zakupu FOR EACH ROW EXECUTE FUNCTION dokumenty_zakupu_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("dokumenty_zakupu"));
            migrationBuilder.Sql(TenantRls.Enable("kategorie_kosztow"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dokumenty_zakupu, kategorie_kosztow TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dokumenty_zakupu");

            migrationBuilder.DropTable(
                name: "kategorie_kosztow");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS dokumenty_zakupu_ochrona();");
        }
    }
}
