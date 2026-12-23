using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RozniceKursowe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "kurs",
                table: "platnosci",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "roznice_kursowe",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platnosc_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rozrachunek_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    przypisano = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    udzial = table.Column<decimal>(type: "numeric(7,6)", precision: 7, scale: 6, nullable: false),
                    kwota_waluty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    kurs_dokumentu = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    kurs_zaplaty = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    kurs_faktyczny = table.Column<bool>(type: "boolean", nullable: false),
                    tabela_nbp = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    data_tabeli = table.Column<DateOnly>(type: "date", nullable: true),
                    kurs_do_wyjasnienia = table.Column<bool>(type: "boolean", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cofa_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cofnieta = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_roznice_kursowe", x => x.id);
                    table.ForeignKey(
                        name: "fk_roznice_kursowe_platnosci_platnosc_id",
                        column: x => x.platnosc_id,
                        principalTable: "platnosci",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_roznice_kursowe_rozrachunki_rozrachunek_id",
                        column: x => x.rozrachunek_id,
                        principalTable: "rozrachunki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_roznice_kursowe_platnosc_id",
                table: "roznice_kursowe",
                column: "platnosc_id");

            migrationBuilder.CreateIndex(
                name: "ix_roznice_kursowe_rozrachunek_id",
                table: "roznice_kursowe",
                column: "rozrachunek_id");

            migrationBuilder.CreateIndex(
                name: "ix_roznice_kursowe_tenant_id_data_id",
                table: "roznice_kursowe",
                columns: new[] { "tenant_id", "data", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_roznice_kursowe_cofa",
                table: "roznice_kursowe",
                columns: new[] { "tenant_id", "cofa_id" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE platnosci ADD CONSTRAINT ck_platnosci_kurs CHECK (kurs IS NULL OR (kurs > 0 AND waluta <> 'PLN'));
ALTER TABLE roznice_kursowe ADD CONSTRAINT ck_roznice_kursowe CHECK (
  waluta <> 'PLN' AND kurs_dokumentu > 0 AND kurs_zaplaty > 0 AND udzial BETWEEN 0 AND 1 AND (cofa_id IS NULL) = (kwota >= 0) AND NOT (cofnieta AND cofa_id IS NOT NULL));
CREATE FUNCTION roznice_kursowe_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['cofnieta', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Różnicy kursowej nie można usunąć — cofnij płatność.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NOT OLD.cofnieta AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Zapisana różnica kursowa jest niezmienna.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER roznice_kursowe_ochrona BEFORE UPDATE OR DELETE ON roznice_kursowe FOR EACH ROW EXECUTE FUNCTION roznice_kursowe_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("roznice_kursowe"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON roznice_kursowe TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "roznice_kursowe");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS roznice_kursowe_ochrona();");

            migrationBuilder.DropColumn(
                name: "kurs",
                table: "platnosci");
        }
    }
}
