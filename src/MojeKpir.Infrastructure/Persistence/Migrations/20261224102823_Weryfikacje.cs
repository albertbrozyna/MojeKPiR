using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Weryfikacje : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "weryfikacje_cache",
                columns: table => new
                {
                    usluga = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    klucz = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    dzien = table.Column<DateOnly>(type: "date", nullable: false),
                    odpowiedz = table.Column<string>(type: "jsonb", nullable: false),
                    pobrano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_weryfikacje_cache", x => new { x.usluga, x.klucz, x.dzien });
                });

            migrationBuilder.CreateTable(
                name: "weryfikacje_kontrahentow",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rachunek_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rachunek_maskowany = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    rodzaj = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    identyfikator = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    na_dzien = table.Column<DateOnly>(type: "date", nullable: false),
                    wynik = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kod_statusu = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    identyfikator_zapytania = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    czas_zrodla = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    zrodlo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pobrano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    nieaktualna = table.Column<bool>(type: "boolean", nullable: false),
                    powod = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    wykonano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_weryfikacje_kontrahentow", x => x.id);
                    table.ForeignKey(
                        name: "fk_weryfikacje_kontrahentow_kontrahenci_kontrahent_id",
                        column: x => x.kontrahent_id,
                        principalTable: "kontrahenci",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weryfikacje_liczniki",
                columns: table => new
                {
                    usluga = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    dzien = table.Column<DateOnly>(type: "date", nullable: false),
                    liczba = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_weryfikacje_liczniki", x => new { x.usluga, x.dzien });
                });

            migrationBuilder.CreateIndex(
                name: "ix_weryfikacje_cache_dzien",
                table: "weryfikacje_cache",
                column: "dzien");

            migrationBuilder.CreateIndex(
                name: "ix_weryfikacje_kontrahentow_kontrahent_id",
                table: "weryfikacje_kontrahentow",
                column: "kontrahent_id");

            migrationBuilder.CreateIndex(
                name: "ix_weryfikacje_kontrahentow_tenant_id_kontrahent_id_wykonano_o",
                table: "weryfikacje_kontrahentow",
                columns: new[] { "tenant_id", "kontrahent_id", "wykonano_o" });

            migrationBuilder.Sql(@"ALTER TABLE weryfikacje_liczniki ADD CONSTRAINT ck_weryfikacje_liczniki CHECK (liczba >= 0);
ALTER TABLE weryfikacje_kontrahentow ADD CONSTRAINT ck_weryfikacje_kontrahentow CHECK (
  (wynik = 'Nieustalony') = (zrodlo = 'Brak') AND (zrodlo = 'Brak') = (pobrano_o IS NULL) AND (wynik <> 'Nieustalony' OR powod IS NOT NULL)
  AND (zrodlo <> 'Online' OR NOT nieaktualna));
CREATE FUNCTION weryfikacje_kontrahentow_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    dane_osobowe text[] := ARRAY['identyfikator', 'rachunek_maskowany', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Dowodu sprawdzenia kontrahenta nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    -- Jedyna dozwolona zmiana: anonimizacja RODO czyści numery kontrahenta.
    IF NEW.identyfikator = '[zanonimizowano]' AND NEW.rachunek_maskowany IS NULL AND (to_jsonb(NEW) - dane_osobowe) IS NOT DISTINCT FROM (to_jsonb(OLD) - dane_osobowe) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Dowód sprawdzenia kontrahenta jest niezmienny.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER weryfikacje_kontrahentow_ochrona BEFORE UPDATE OR DELETE ON weryfikacje_kontrahentow FOR EACH ROW EXECUTE FUNCTION weryfikacje_kontrahentow_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("weryfikacje_kontrahentow"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON weryfikacje_cache, weryfikacje_liczniki TO mojekpir_app;
    REVOKE UPDATE ON weryfikacje_kontrahentow FROM mojekpir_app;
    GRANT SELECT, INSERT, DELETE ON weryfikacje_kontrahentow TO mojekpir_app;
    GRANT UPDATE (identyfikator, rachunek_maskowany) ON weryfikacje_kontrahentow TO mojekpir_app;
    -- Numeru rachunku nadal nie da się zmienić, tylko wynik jego sprawdzenia.
    GRANT UPDATE (status_weryfikacji, ostatnia_weryfikacja) ON kontrahent_rachunki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "weryfikacje_cache");

            migrationBuilder.DropTable(
                name: "weryfikacje_kontrahentow");

            migrationBuilder.DropTable(
                name: "weryfikacje_liczniki");

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    REVOKE UPDATE (status_weryfikacji, ostatnia_weryfikacja) ON kontrahent_rachunki FROM mojekpir_app;
  END IF;
END $$;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS weryfikacje_kontrahentow_ochrona();");
        }
    }
}
