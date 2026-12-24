using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Pojazdy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pojazdy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer_rejestracyjny = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    marka = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    model = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tytul = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    naped = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    emisja_co2 = table.Column<int>(type: "integer", nullable: true),
                    data_od = table.Column<DateOnly>(type: "date", nullable: false),
                    data_do = table.Column<DateOnly>(type: "date", nullable: true),
                    wartosc = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: true),
                    wartosc_ubezpieczenia = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: true),
                    srodek_trwaly_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uwagi = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    wersja_ewidencji = table.Column<int>(type: "integer", nullable: false),
                    ewidencja_zamknieta_do = table.Column<DateOnly>(type: "date", nullable: true),
                    pola_wlasne = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    okresy = table.Column<string>(type: "jsonb", nullable: false),
                    zamkniecia = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pojazdy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pojazdy_przejazdy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pojazd_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    cel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    trasa = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    km = table.Column<int>(type: "integer", nullable: false),
                    kierowca = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    udostepnienie = table.Column<bool>(type: "boolean", nullable: false),
                    licznik_wydania = table.Column<int>(type: "integer", nullable: true),
                    licznik_zwrotu = table.Column<int>(type: "integer", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pojazdy_przejazdy", x => x.id);
                    table.ForeignKey(
                        name: "fk_pojazdy_przejazdy_pojazdy_pojazd_id",
                        column: x => x.pojazd_id,
                        principalTable: "pojazdy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pojazdy_pola_wlasne_gin",
                table: "pojazdy",
                column: "pola_wlasne")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            migrationBuilder.CreateIndex(
                name: "ux_pojazdy_srodek_trwaly",
                table: "pojazdy",
                columns: new[] { "tenant_id", "srodek_trwaly_id" },
                unique: true,
                filter: "srodek_trwaly_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_pojazdy_uzywany_numer",
                table: "pojazdy",
                columns: new[] { "tenant_id", "numer_rejestracyjny" },
                unique: true,
                filter: "data_do IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_pojazdy_przejazdy_pojazd_id",
                table: "pojazdy_przejazdy",
                column: "pojazd_id");

            migrationBuilder.CreateIndex(
                name: "ix_pojazdy_przejazdy_tenant_id_pojazd_id_data",
                table: "pojazdy_przejazdy",
                columns: new[] { "tenant_id", "pojazd_id", "data" });

            migrationBuilder.Sql(@"ALTER TABLE pojazdy ADD CONSTRAINT ck_pojazdy CHECK (
  (emisja_co2 IS NULL OR emisja_co2 >= 0) AND (wartosc IS NULL OR wartosc > 0) AND (wartosc_ubezpieczenia IS NULL OR wartosc_ubezpieczenia > 0)
  AND (data_do IS NULL OR data_do >= data_od) AND jsonb_typeof(okresy) = 'array' AND jsonb_typeof(zamkniecia) = 'array'
  AND (ewidencja_zamknieta_do IS NULL) = (zamkniecia = '[]'::jsonb));
ALTER TABLE pojazdy_przejazdy ADD CONSTRAINT ck_pojazdy_przejazdy CHECK (
  km > 0 AND (udostepnienie OR trasa IS NOT NULL) AND udostepnienie = (licznik_wydania IS NOT NULL) AND udostepnienie = (licznik_zwrotu IS NOT NULL)
  AND (NOT udostepnienie OR km = licznik_zwrotu - licznik_wydania));
CREATE FUNCTION pojazdy_przejazdy_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zamknieta_do date;
BEGIN
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    SELECT ewidencja_zamknieta_do INTO zamknieta_do FROM pojazdy WHERE id = OLD.pojazd_id;
    IF OLD.data <= zamknieta_do OR (TG_OP = 'UPDATE' AND (NEW.data <= zamknieta_do OR NEW.pojazd_id <> OLD.pojazd_id)) THEN
        RAISE EXCEPTION 'Ewidencja przebiegu za ten miesiąc jest zamknięta.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF TG_OP = 'DELETE' THEN
        RETURN OLD;
    END IF;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER pojazdy_przejazdy_ochrona BEFORE UPDATE OR DELETE ON pojazdy_przejazdy FOR EACH ROW EXECUTE FUNCTION pojazdy_przejazdy_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("pojazdy"));
            migrationBuilder.Sql(TenantRls.Enable("pojazdy_przejazdy"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON pojazdy, pojazdy_przejazdy TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pojazdy_przejazdy");

            migrationBuilder.DropTable(
                name: "pojazdy");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pojazdy_przejazdy_ochrona();");
        }
    }
}
