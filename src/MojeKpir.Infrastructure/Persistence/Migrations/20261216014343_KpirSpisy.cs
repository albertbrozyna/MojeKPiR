using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KpirSpisy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kpir_spisy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    przyczyna = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    data_spisu = table.Column<DateOnly>(type: "date", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    wlasciciel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wskaznik_kosztow_ubocznych_proc = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    wartosc_pozycji = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    pomniejszenie_art22p = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    pomniejszenie_nieuregulowane = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    wartosc_spisu = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    uwagi = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    data_zakonczenia = table.Column<DateOnly>(type: "date", nullable: true),
                    data_wyceny = table.Column<DateOnly>(type: "date", nullable: true),
                    wpis_kpir_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    pozycje = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_spisy", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kpir_spisy_tenant_id_rok_data_spisu",
                table: "kpir_spisy",
                columns: new[] { "tenant_id", "rok", "data_spisu" });

            // Spis z natury (ADR-066): niezmienność zatwierdzonego spisu także poza domeną; powiązanie z zapisem księgi (odroczone, bez cyklu przy wstawianiu).
            migrationBuilder.Sql(@"ALTER TABLE kpir_spisy ADD CONSTRAINT ck_kpir_spisy_status CHECK (
  (status = 'Roboczy' AND data_zakonczenia IS NULL AND data_wyceny IS NULL AND zatwierdzono_o IS NULL AND wpis_kpir_id IS NULL)
  OR (status = 'Zatwierdzony' AND data_zakonczenia IS NOT NULL AND data_wyceny IS NOT NULL AND zatwierdzono_o IS NOT NULL));
ALTER TABLE kpir_spisy ADD CONSTRAINT ck_kpir_spisy_wartosc CHECK (wartosc_spisu = wartosc_pozycji - pomniejszenie_art22p - pomniejszenie_nieuregulowane AND wartosc_spisu >= 0);
ALTER TABLE kpir_spisy ADD CONSTRAINT fk_kpir_spisy_wpis FOREIGN KEY (wpis_kpir_id) REFERENCES kpir_wpisy (id) ON DELETE SET NULL DEFERRABLE INITIALLY DEFERRED;");

            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION kpir_spisy_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.status = 'Zatwierdzony' THEN
            IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'Zatwierdzonego spisu z natury nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.status = 'Zatwierdzony' THEN
        IF NEW.status = 'Roboczy' THEN
            IF OLD.wpis_kpir_id IS NOT NULL OR NEW.wpis_kpir_id IS NOT NULL THEN
                RAISE EXCEPTION 'Spis wpisany do księgi nie może wrócić do edycji.' USING ERRCODE = 'insufficient_privilege';
            END IF;
            RETURN NEW;
        END IF;
        IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.przyczyna IS DISTINCT FROM OLD.przyczyna OR NEW.data_spisu IS DISTINCT FROM OLD.data_spisu
            OR NEW.rok IS DISTINCT FROM OLD.rok OR NEW.wlasciciel IS DISTINCT FROM OLD.wlasciciel OR NEW.pozycje IS DISTINCT FROM OLD.pozycje
            OR NEW.wartosc_pozycji IS DISTINCT FROM OLD.wartosc_pozycji OR NEW.wartosc_spisu IS DISTINCT FROM OLD.wartosc_spisu
            OR NEW.pomniejszenie_art22p IS DISTINCT FROM OLD.pomniejszenie_art22p OR NEW.pomniejszenie_nieuregulowane IS DISTINCT FROM OLD.pomniejszenie_nieuregulowane
            OR NEW.wskaznik_kosztow_ubocznych_proc IS DISTINCT FROM OLD.wskaznik_kosztow_ubocznych_proc OR NEW.uwagi IS DISTINCT FROM OLD.uwagi
            OR NEW.data_zakonczenia IS DISTINCT FROM OLD.data_zakonczenia OR NEW.data_wyceny IS DISTINCT FROM OLD.data_wyceny
            OR NEW.utworzono_o IS DISTINCT FROM OLD.utworzono_o OR NEW.zatwierdzono_o IS DISTINCT FROM OLD.zatwierdzono_o THEN
            RAISE EXCEPTION 'Zatwierdzony spis z natury jest niezmienny.' USING ERRCODE = 'insufficient_privilege';
        END IF;
    END IF;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER kpir_spisy_ochrona BEFORE UPDATE OR DELETE ON kpir_spisy FOR EACH ROW EXECUTE FUNCTION kpir_spisy_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("kpir_spisy"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON kpir_spisy TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kpir_spisy");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS kpir_spisy_ochrona();");
        }
    }
}
