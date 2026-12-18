using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Faktury : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "faktury",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    typ_dokumentu = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    data_sprzedazy = table.Column<DateOnly>(type: "date", nullable: true),
                    sprzedawca = table.Column<string>(type: "jsonb", nullable: true),
                    nabywca = table.Column<string>(type: "jsonb", nullable: true),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    metoda_liczenia = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    metoda_sumowania_vat = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    mechanizm_podzielonej_platnosci = table.Column<bool>(type: "boolean", nullable: false),
                    podstawa_zwolnienia_kod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    podstawa_zwolnienia = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    termin_platnosci = table.Column<DateOnly>(type: "date", nullable: true),
                    uwagi = table.Column<string>(type: "character varying(3500)", maxLength: 3500, nullable: true),
                    netto_razem = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    vat_razem = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    brutto_razem = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    wystawiono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    pola_wlasne = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    podsumowanie = table.Column<string>(type: "jsonb", nullable: false),
                    pozycje = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_faktury", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_faktury_pola_wlasne_gin",
                table: "faktury",
                column: "pola_wlasne")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_faktury_tenant_id_data_wystawienia_id",
                table: "faktury",
                columns: new[] { "tenant_id", "data_wystawienia", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_faktury_tenant_id_kontrahent_id",
                table: "faktury",
                columns: new[] { "tenant_id", "kontrahent_id" });

            migrationBuilder.CreateIndex(
                name: "ux_faktury_numer",
                table: "faktury",
                columns: new[] { "tenant_id", "typ_dokumentu", "numer" },
                unique: true,
                filter: "numer IS NOT NULL");

            // Faktura (ADR-073): spójność statusu i numeru oraz niezmienność wystawionej faktury także poza domeną (korekta wyłącznie nowym dokumentem — 05b).
            migrationBuilder.Sql(@"ALTER TABLE faktury ADD CONSTRAINT ck_faktury_status CHECK (
  (status = 'Szkic' AND numer IS NULL AND wystawiono_o IS NULL)
  OR (status = 'Wystawiona' AND numer IS NOT NULL AND wystawiono_o IS NOT NULL));
ALTER TABLE faktury ADD CONSTRAINT ck_faktury_sumy CHECK (brutto_razem = netto_razem + vat_razem);");
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION faktury_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF OLD.status = 'Wystawiona' THEN
            IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'Wystawionej faktury nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.status = 'Wystawiona' AND (to_jsonb(NEW) - 'pola_wlasne' - 'xmin') IS DISTINCT FROM (to_jsonb(OLD) - 'pola_wlasne' - 'xmin') THEN
        RAISE EXCEPTION 'Wystawiona faktura jest niezmienna (zmiana wyłącznie fakturą korygującą).' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$fn$;
CREATE TRIGGER faktury_ochrona BEFORE UPDATE OR DELETE ON faktury FOR EACH ROW EXECUTE FUNCTION faktury_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("faktury"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON faktury TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "faktury");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS faktury_ochrona();");
        }
    }
}
