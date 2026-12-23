using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Windykacja : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pisma_windykacyjne",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nalicza_obciazenie = table.Column<bool>(type: "boolean", nullable: false),
                    numer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wierzyciel_nazwa = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    wierzyciel_nip = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    wierzyciel_adres = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dluznik_nazwa = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    dluznik_nip = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    dluznik_adres = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    termin_zaplaty = table.Column<DateOnly>(type: "date", nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    rodzaj_odsetek = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    tresc = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    jezyk = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zaleglosc = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    odsetki = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    rekompensata = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    razem = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    anulowane = table.Column<bool>(type: "boolean", nullable: false),
                    powod_anulowania = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pozycje = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pisma_windykacyjne", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pisma_windykacyjne_wysylki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pismo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adres = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    temat = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tresc = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zlecono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zakonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    kod_bledu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pisma_windykacyjne_wysylki", x => x.id);
                    table.ForeignKey(
                        name: "fk_pisma_windykacyjne_wysylki_pisma_windykacyjne_pismo_id",
                        column: x => x.pismo_id,
                        principalTable: "pisma_windykacyjne",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pisma_windykacyjne_tenant_id_data_wystawienia_id",
                table: "pisma_windykacyjne",
                columns: new[] { "tenant_id", "data_wystawienia", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_pisma_windykacyjne_tenant_id_kontrahent_id",
                table: "pisma_windykacyjne",
                columns: new[] { "tenant_id", "kontrahent_id" });

            migrationBuilder.CreateIndex(
                name: "ux_pisma_windykacyjne_numer",
                table: "pisma_windykacyjne",
                columns: new[] { "tenant_id", "rodzaj", "numer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pisma_windykacyjne_wysylki_pismo_id",
                table: "pisma_windykacyjne_wysylki",
                column: "pismo_id");

            migrationBuilder.CreateIndex(
                name: "ix_pisma_windykacyjne_wysylki_tenant_id_pismo_id_zlecono_o",
                table: "pisma_windykacyjne_wysylki",
                columns: new[] { "tenant_id", "pismo_id", "zlecono_o" });

            migrationBuilder.Sql(@"ALTER TABLE pisma_windykacyjne ADD CONSTRAINT ck_pisma_windykacyjne CHECK (
  zaleglosc >= 0 AND odsetki >= 0 AND rekompensata >= 0 AND razem > 0 AND razem = odsetki + rekompensata + CASE WHEN nalicza_obciazenie THEN 0 ELSE zaleglosc END
  AND termin_zaplaty >= data_wystawienia AND anulowane = (powod_anulowania IS NOT NULL) AND jsonb_typeof(pozycje) = 'array');
ALTER TABLE pisma_windykacyjne_wysylki ADD CONSTRAINT ck_pisma_windykacyjne_wysylki_status CHECK (
  status IN ('Oczekuje', 'Wyslana', 'Nieudana') AND (status = 'Oczekuje') = (zakonczono_o IS NULL));
CREATE FUNCTION pisma_windykacyjne_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['anulowane', 'powod_anulowania', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Wystawionego pisma nie można usunąć — anuluj je.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NOT OLD.anulowane AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Wystawione pismo jest niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER pisma_windykacyjne_ochrona BEFORE UPDATE OR DELETE ON pisma_windykacyjne FOR EACH ROW EXECUTE FUNCTION pisma_windykacyjne_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("pisma_windykacyjne"));
            migrationBuilder.Sql(TenantRls.Enable("pisma_windykacyjne_wysylki"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON pisma_windykacyjne, pisma_windykacyjne_wysylki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pisma_windykacyjne_wysylki");

            migrationBuilder.DropTable(
                name: "pisma_windykacyjne");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pisma_windykacyjne_ochrona();");
        }
    }
}
