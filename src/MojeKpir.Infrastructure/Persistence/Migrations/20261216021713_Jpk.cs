using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Jpk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pliki_jpk",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kod_systemowy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    cel_zlozenia = table.Column<byte>(type: "smallint", nullable: false),
                    data_od = table.Column<DateOnly>(type: "date", nullable: false),
                    data_do = table.Column<DateOnly>(type: "date", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    tresc = table.Column<string>(type: "text", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    rozmiar_bajtow = table.Column<int>(type: "integer", nullable: false),
                    liczba_wierszy = table.Column<int>(type: "integer", nullable: false),
                    suma_przychodow = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    wygenerowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wyslano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    data_wyslania = table.Column<DateOnly>(type: "date", nullable: true),
                    numer_referencyjny = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    zastapiono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ostrzezenia = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pliki_jpk", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pliki_jpk_tenant_id_rodzaj_rok_wygenerowano_o",
                table: "pliki_jpk",
                columns: new[] { "tenant_id", "rodzaj", "rok", "wygenerowano_o" });

            // Archiwum JPK (ADR-067): treść, skrót i okres pliku są niezmienne także poza domeną; plik wysłany i zastąpiony jest w pełni niemutowalny; brak usuwania.
            migrationBuilder.Sql(@"ALTER TABLE pliki_jpk ADD CONSTRAINT ck_pliki_jpk_status CHECK (
  (status = 'Wygenerowany' AND zatwierdzono_o IS NULL AND wyslano_o IS NULL AND zastapiono_o IS NULL AND numer_referencyjny IS NULL AND data_wyslania IS NULL)
  OR (status = 'Zatwierdzony' AND zatwierdzono_o IS NOT NULL AND wyslano_o IS NULL AND zastapiono_o IS NULL AND numer_referencyjny IS NULL AND data_wyslania IS NULL)
  OR (status = 'Wyslany' AND zatwierdzono_o IS NOT NULL AND wyslano_o IS NOT NULL AND numer_referencyjny IS NOT NULL AND data_wyslania IS NOT NULL AND zastapiono_o IS NULL)
  OR (status = 'Zastapiony' AND zastapiono_o IS NOT NULL AND wyslano_o IS NULL));
ALTER TABLE pliki_jpk ADD CONSTRAINT ck_pliki_jpk_dane CHECK (cel_zlozenia IN (0, 1, 2) AND data_od <= data_do AND rok = EXTRACT(YEAR FROM data_od) AND sha256 ~ '^[0-9a-f]{64}$' AND liczba_wierszy >= 0);");

            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION pliki_jpk_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Pliku JPK nie można usunąć (archiwum jest niemutowalne).' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.rodzaj IS DISTINCT FROM OLD.rodzaj OR NEW.kod_systemowy IS DISTINCT FROM OLD.kod_systemowy
        OR NEW.cel_zlozenia IS DISTINCT FROM OLD.cel_zlozenia OR NEW.data_od IS DISTINCT FROM OLD.data_od OR NEW.data_do IS DISTINCT FROM OLD.data_do
        OR NEW.rok IS DISTINCT FROM OLD.rok OR NEW.tresc IS DISTINCT FROM OLD.tresc OR NEW.sha256 IS DISTINCT FROM OLD.sha256
        OR NEW.rozmiar_bajtow IS DISTINCT FROM OLD.rozmiar_bajtow OR NEW.liczba_wierszy IS DISTINCT FROM OLD.liczba_wierszy
        OR NEW.suma_przychodow IS DISTINCT FROM OLD.suma_przychodow OR NEW.wygenerowano_o IS DISTINCT FROM OLD.wygenerowano_o
        OR NEW.ostrzezenia IS DISTINCT FROM OLD.ostrzezenia THEN
        RAISE EXCEPTION 'Treść i okres pliku JPK są niezmienne.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF OLD.status IN ('Wyslany', 'Zastapiony') THEN
        RAISE EXCEPTION 'Wysłany lub zastąpiony plik JPK jest niemutowalny.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NOT ((OLD.status = 'Wygenerowany' AND NEW.status IN ('Wygenerowany', 'Zatwierdzony', 'Zastapiony'))
        OR (OLD.status = 'Zatwierdzony' AND NEW.status IN ('Zatwierdzony', 'Wyslany', 'Zastapiony'))) THEN
        RAISE EXCEPTION 'Niedozwolona zmiana statusu pliku JPK.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER pliki_jpk_ochrona BEFORE UPDATE OR DELETE ON pliki_jpk FOR EACH ROW EXECUTE FUNCTION pliki_jpk_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("pliki_jpk"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON pliki_jpk TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pliki_jpk");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pliki_jpk_ochrona();");
        }
    }
}
