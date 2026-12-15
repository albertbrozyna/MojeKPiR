using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Kpir : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kpir_okresy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    miesiac = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_okresy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kpir_wpisy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wersja_wzoru = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    data_zdarzenia = table.Column<DateOnly>(type: "date", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    miesiac = table.Column<int>(type: "integer", nullable: false),
                    lp = table.Column<int>(type: "integer", nullable: true),
                    lp_miesiac = table.Column<int>(type: "integer", nullable: true),
                    zbiorczy = table.Column<bool>(type: "boolean", nullable: false),
                    kod_kraju_identyfikatora = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    podstawa_dowodu_wewnetrznego = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    powiazany_wpis_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    wersja_tresci = table.Column<int>(type: "integer", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zaksiegowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dane_dowodu_wewnetrznego = table.Column<string>(type: "jsonb", nullable: false),
                    kwoty = table.Column<string>(type: "jsonb", nullable: false),
                    teksty = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_wpisy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kpir_wpisy_wersje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wpis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    teksty = table.Column<string>(type: "jsonb", nullable: false),
                    kod_kraju_identyfikatora = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    podstawa_dowodu_wewnetrznego = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    dane_dowodu_wewnetrznego = table.Column<string>(type: "jsonb", nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    zastapiono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zastapil_uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_wpisy_wersje", x => x.id);
                    table.ForeignKey(
                        name: "fk_kpir_wpisy_wersje_kpir_wpisy_wpis_id",
                        column: x => x.wpis_id,
                        principalTable: "kpir_wpisy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kpir_okresy_tenant_id_rok_miesiac",
                table: "kpir_okresy",
                columns: new[] { "tenant_id", "rok", "miesiac" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kpir_wpisy_tenant_id_rok_miesiac_status",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "rok", "miesiac", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_kpir_wpisy_lp",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "rok", "lp" },
                unique: true,
                filter: "lp IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_kpir_wpisy_lp_miesiac",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "rok", "miesiac", "lp_miesiac" },
                unique: true,
                filter: "lp_miesiac IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_kpir_wpisy_storno",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "powiazany_wpis_id" },
                unique: true,
                filter: "powiazany_wpis_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_kpir_wpisy_wersje_tenant_id_wpis_id_wersja",
                table: "kpir_wpisy_wersje",
                columns: new[] { "tenant_id", "wpis_id", "wersja" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kpir_wpisy_wersje_wpis_id",
                table: "kpir_wpisy_wersje",
                column: "wpis_id");

            // Liczniki Lp poza modelem EF (stan techniczny, jak serie_numeracji_liczniki): miesiac 0 = licznik roczny.
            migrationBuilder.Sql(@"CREATE TABLE kpir_lp_liczniki (
  tenant_id uuid NOT NULL,
  rok integer NOT NULL CHECK (rok BETWEEN 2000 AND 2200),
  miesiac integer NOT NULL CHECK (miesiac BETWEEN 0 AND 12),
  ostatnia_lp integer NOT NULL CHECK (ostatnia_lp >= 0),
  PRIMARY KEY (tenant_id, rok, miesiac)
);");

            migrationBuilder.Sql(@"ALTER TABLE kpir_wpisy ADD CONSTRAINT ck_kpir_wpisy_status CHECK (
  (status = 'Roboczy' AND lp IS NULL AND lp_miesiac IS NULL AND zaksiegowano_o IS NULL)
  OR (status = 'Zaksiegowany' AND lp >= 1 AND lp_miesiac >= 1 AND zaksiegowano_o IS NOT NULL));
ALTER TABLE kpir_wpisy ADD CONSTRAINT ck_kpir_wpisy_storno CHECK ((rodzaj = 'Storno') = (powiazany_wpis_id IS NOT NULL));");

            // Defense-in-depth poza domeną (ADR-031): zaksięgowanego zapisu nie można usunąć ani zmienić kwot, daty, Lp, rodzaju czy wzoru;
            // jedyna dozwolona zmiana to korekta treści (wersja_tresci + 1). Wyjątek: purge_tenant (usunięcie firmy, SECURITY DEFINER).
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION kpir_wpisy_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.status = 'Zaksiegowany' THEN
            IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'Zaksięgowanego zapisu KPiR nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.status = 'Zaksiegowany' AND (
        NEW.status IS DISTINCT FROM OLD.status OR NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.rodzaj IS DISTINCT FROM OLD.rodzaj
        OR NEW.wersja_wzoru IS DISTINCT FROM OLD.wersja_wzoru OR NEW.data_zdarzenia IS DISTINCT FROM OLD.data_zdarzenia
        OR NEW.rok IS DISTINCT FROM OLD.rok OR NEW.miesiac IS DISTINCT FROM OLD.miesiac OR NEW.lp IS DISTINCT FROM OLD.lp
        OR NEW.lp_miesiac IS DISTINCT FROM OLD.lp_miesiac OR NEW.zbiorczy IS DISTINCT FROM OLD.zbiorczy OR NEW.kwoty IS DISTINCT FROM OLD.kwoty
        OR NEW.powiazany_wpis_id IS DISTINCT FROM OLD.powiazany_wpis_id OR NEW.uzasadnienie IS DISTINCT FROM OLD.uzasadnienie
        OR NEW.utworzono_o IS DISTINCT FROM OLD.utworzono_o OR NEW.zaksiegowano_o IS DISTINCT FROM OLD.zaksiegowano_o
        OR NEW.wersja_tresci <> OLD.wersja_tresci + 1) THEN
        RAISE EXCEPTION 'Zaksięgowany zapis KPiR jest niezmienny (dozwolona tylko korekta treści).' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER kpir_wpisy_ochrona BEFORE UPDATE OR DELETE ON kpir_wpisy FOR EACH ROW EXECUTE FUNCTION kpir_wpisy_ochrona();");

            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION kpir_wpisy_wersje_append_only() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'Tabela kpir_wpisy_wersje jest append-only (operacja % zabroniona).', TG_OP USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER kpir_wpisy_wersje_no_update_delete BEFORE UPDATE OR DELETE ON kpir_wpisy_wersje FOR EACH ROW EXECUTE FUNCTION kpir_wpisy_wersje_append_only();");

            migrationBuilder.Sql(TenantRls.Enable("kpir_wpisy"));
            migrationBuilder.Sql(TenantRls.Enable("kpir_wpisy_wersje"));
            migrationBuilder.Sql(TenantRls.Enable("kpir_okresy"));
            migrationBuilder.Sql(TenantRls.Enable("kpir_lp_liczniki"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON kpir_wpisy TO mojekpir_app;
    GRANT SELECT, INSERT ON kpir_wpisy_wersje TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE ON kpir_okresy, kpir_lp_liczniki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS kpir_lp_liczniki;");
            migrationBuilder.DropTable(
                name: "kpir_okresy");

            migrationBuilder.DropTable(
                name: "kpir_wpisy_wersje");

            migrationBuilder.DropTable(
                name: "kpir_wpisy");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS kpir_wpisy_ochrona(); DROP FUNCTION IF EXISTS kpir_wpisy_wersje_append_only();");
        }
    }
}
