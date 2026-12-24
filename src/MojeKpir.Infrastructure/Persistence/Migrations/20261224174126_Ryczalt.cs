using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Ryczalt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "stawka_ryczaltu",
                table: "pozycje_katalogu",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ryczalt_okresy_ewidencji",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    miesiac = table.Column<int>(type: "integer", nullable: false),
                    zamkniety = table.Column<bool>(type: "boolean", nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ryczalt_okresy_ewidencji", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ryczalt_wpisy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    data_przychodu = table.Column<DateOnly>(type: "date", nullable: false),
                    data_wpisu = table.Column<DateOnly>(type: "date", nullable: true),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    miesiac = table.Column<int>(type: "integer", nullable: false),
                    lp = table.Column<int>(type: "integer", nullable: true),
                    numer_dowodu = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    numer_ksef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    kod_kraju = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    identyfikator_kontrahenta = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    zbiorczy = table.Column<bool>(type: "boolean", nullable: false),
                    razem = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    uwagi = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    powiazany_wpis_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    dokument_zrodlowy_id = table.Column<Guid>(type: "uuid", nullable: true),
                    regula_zrodlowa = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zaksiegowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    kolumny = table.Column<string>(type: "jsonb", nullable: false),
                    kwoty = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ryczalt_wpisy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ryczalt_zatwierdzone",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    okres = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    koniec_okresu = table.Column<DateOnly>(type: "date", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    kwoty = table.Column<string>(type: "jsonb", nullable: false),
                    poprzednie = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ryczalt_zatwierdzone", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ryczalt_okresy_ewidencji_tenant_id_rok_miesiac",
                table: "ryczalt_okresy_ewidencji",
                columns: new[] { "tenant_id", "rok", "miesiac" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ryczalt_wpisy_tenant_id_rok_miesiac_status",
                table: "ryczalt_wpisy",
                columns: new[] { "tenant_id", "rok", "miesiac", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_ryczalt_wpisy_lp",
                table: "ryczalt_wpisy",
                columns: new[] { "tenant_id", "rok", "lp" },
                unique: true,
                filter: "lp IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_ryczalt_wpisy_storno",
                table: "ryczalt_wpisy",
                columns: new[] { "tenant_id", "powiazany_wpis_id" },
                unique: true,
                filter: "powiazany_wpis_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_ryczalt_zatwierdzone_wersja",
                table: "ryczalt_zatwierdzone",
                columns: new[] { "tenant_id", "okres", "wersja" },
                unique: true);

            // Licznik Lp poza modelem EF (stan techniczny, jak kpir_lp_liczniki).
            migrationBuilder.Sql(@"CREATE TABLE ryczalt_lp_liczniki (
  tenant_id uuid NOT NULL,
  rok integer NOT NULL CHECK (rok BETWEEN 2000 AND 2200),
  ostatnia_lp integer NOT NULL CHECK (ostatnia_lp >= 0),
  PRIMARY KEY (tenant_id, rok)
);");

            migrationBuilder.Sql(@"ALTER TABLE ryczalt_wpisy ADD CONSTRAINT ck_ryczalt_wpisy_status CHECK (
  (status = 'Roboczy' AND lp IS NULL AND data_wpisu IS NULL AND zaksiegowano_o IS NULL)
  OR (status = 'Zaksiegowany' AND lp >= 1 AND data_wpisu IS NOT NULL AND zaksiegowano_o IS NOT NULL));
ALTER TABLE ryczalt_wpisy ADD CONSTRAINT ck_ryczalt_wpisy_storno CHECK ((rodzaj = 'Storno') = (powiazany_wpis_id IS NOT NULL));
ALTER TABLE ryczalt_wpisy ADD CONSTRAINT ck_ryczalt_wpisy_okres CHECK (rok = extract(year FROM data_przychodu) AND miesiac = extract(month FROM data_przychodu));
ALTER TABLE ryczalt_okresy_ewidencji ADD CONSTRAINT ck_ryczalt_okresy CHECK (rok BETWEEN 2000 AND 2200 AND miesiac BETWEEN 1 AND 12);
ALTER TABLE ryczalt_zatwierdzone ADD CONSTRAINT ck_ryczalt_zatwierdzone CHECK (
  okres ~ '^\d{4}-(\d{2}|Q[1-4])$' AND left(okres, 4)::int = rok AND poprzednie >= 0 AND kwota >= 0 AND wersja >= 1 AND (wersja = 1 OR uzasadnienie IS NOT NULL));");

            // Zaksięgowany zapis i zatwierdzony ryczałt są niezmienne także poza domeną (ADR-038). Wyjątek: purge_tenant (usunięcie firmy, SECURITY DEFINER).
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION ryczalt_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_TABLE_NAME = 'ryczalt_wpisy' THEN
        IF OLD.status <> 'Zaksiegowany' THEN
            RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
        END IF;
    END IF;
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'Zaksięgowane zapisy ewidencji przychodów i zatwierdzony ryczałt są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER ryczalt_wpisy_ochrona BEFORE UPDATE OR DELETE ON ryczalt_wpisy FOR EACH ROW EXECUTE FUNCTION ryczalt_ochrona();
CREATE TRIGGER ryczalt_zatwierdzone_ochrona BEFORE UPDATE OR DELETE ON ryczalt_zatwierdzone FOR EACH ROW EXECUTE FUNCTION ryczalt_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("ryczalt_wpisy"));
            migrationBuilder.Sql(TenantRls.Enable("ryczalt_okresy_ewidencji"));
            migrationBuilder.Sql(TenantRls.Enable("ryczalt_lp_liczniki"));
            migrationBuilder.Sql(TenantRls.Enable("ryczalt_zatwierdzone"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ryczalt_wpisy TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE ON ryczalt_okresy_ewidencji, ryczalt_lp_liczniki TO mojekpir_app;
    GRANT SELECT, INSERT ON ryczalt_zatwierdzone TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS ryczalt_lp_liczniki;");
            migrationBuilder.DropTable(
                name: "ryczalt_okresy_ewidencji");

            migrationBuilder.DropTable(
                name: "ryczalt_wpisy");

            migrationBuilder.DropTable(
                name: "ryczalt_zatwierdzone");

            migrationBuilder.DropColumn(
                name: "stawka_ryczaltu",
                table: "pozycje_katalogu");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS ryczalt_ochrona();");
        }
    }
}
