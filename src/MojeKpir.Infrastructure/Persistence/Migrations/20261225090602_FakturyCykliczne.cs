using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FakturyCykliczne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "faktury_cykliczne",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rytm = table.Column<string>(type: "jsonb", nullable: false),
                    liczba_wystawien = table.Column<int>(type: "integer", nullable: true),
                    tresc = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    tryb = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    potwierdzenie = table.Column<string>(type: "jsonb", nullable: true),
                    nastepny_termin = table.Column<DateOnly>(type: "date", nullable: true),
                    nastepna_data = table.Column<DateOnly>(type: "date", nullable: true),
                    wystawiono = table.Column<int>(type: "integer", nullable: false),
                    ostatni_okres_od = table.Column<DateOnly>(type: "date", nullable: true),
                    ostatni_termin = table.Column<DateOnly>(type: "date", nullable: true),
                    powod = table.Column<string>(type: "jsonb", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    utworzyl_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pominiete = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_faktury_cykliczne", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "faktury_cykliczne_wystawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    harmonogram_id = table.Column<Guid>(type: "uuid", nullable: false),
                    termin = table.Column<DateOnly>(type: "date", nullable: false),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    okres_od = table.Column<DateOnly>(type: "date", nullable: false),
                    okres_do = table.Column<DateOnly>(type: "date", nullable: false),
                    wynik = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    faktura_id = table.Column<Guid>(type: "uuid", nullable: true),
                    brutto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    uwaga = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_faktury_cykliczne_wystawienia", x => x.id);
                    table.ForeignKey(
                        name: "fk_faktury_cykliczne_wystawienia_faktury_cykliczne_harmonogram",
                        column: x => x.harmonogram_id,
                        principalTable: "faktury_cykliczne",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_faktury_cykliczne_aktywne",
                table: "faktury_cykliczne",
                columns: new[] { "tenant_id", "nastepna_data" },
                filter: "status = 'Aktywny'");

            migrationBuilder.CreateIndex(
                name: "ix_faktury_cykliczne_tenant_id_kontrahent_id",
                table: "faktury_cykliczne",
                columns: new[] { "tenant_id", "kontrahent_id" });

            migrationBuilder.CreateIndex(
                name: "ix_faktury_cykliczne_wystawienia_harmonogram_id",
                table: "faktury_cykliczne_wystawienia",
                column: "harmonogram_id");

            migrationBuilder.CreateIndex(
                name: "ux_faktury_cykliczne_faktura",
                table: "faktury_cykliczne_wystawienia",
                columns: new[] { "tenant_id", "faktura_id" },
                unique: true,
                filter: "faktura_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_faktury_cykliczne_termin",
                table: "faktury_cykliczne_wystawienia",
                columns: new[] { "tenant_id", "harmonogram_id", "termin" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE faktury_cykliczne ADD CONSTRAINT ck_faktury_cykliczne CHECK (
  nazwa <> '' AND status IN ('Roboczy', 'Aktywny', 'Wstrzymany', 'Zakonczony') AND tryb IN ('Szkic', 'Wystaw', 'WystawIWyslij')
  AND jsonb_typeof(rytm) = 'object' AND jsonb_typeof(tresc) = 'object' AND jsonb_typeof(pominiete) = 'array' AND jsonb_array_length(tresc -> 'pozycje') > 0
  AND (tryb <> 'Szkic' OR potwierdzenie IS NULL) AND (nastepny_termin IS NULL) = (nastepna_data IS NULL) AND (status = 'Zakonczony' OR nastepny_termin IS NOT NULL)
  AND wystawiono >= 0 AND (liczba_wystawien IS NULL OR (liczba_wystawien > 0 AND wystawiono <= liczba_wystawien)));
ALTER TABLE faktury_cykliczne_wystawienia ADD CONSTRAINT ck_faktury_cykliczne_wystawienia CHECK (
  wynik IN ('Szkic', 'Wystawiona', 'ZaleglySzkic', 'Pominiety') AND okres_od <= okres_do AND (wynik <> 'Pominiety' OR faktura_id IS NULL)
  AND (wynik = 'Pominiety') = (brutto IS NULL) AND (wynik = 'Pominiety') = (waluta IS NULL));
CREATE FUNCTION faktury_cykliczne_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    IF TG_TABLE_NAME = 'faktury_cykliczne' AND to_jsonb(OLD) ->> 'status' = 'Roboczy' THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'Historia faktur cyklicznych jest niezmienna, a usunąć można tylko harmonogram roboczy.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER faktury_cykliczne_ochrona BEFORE DELETE ON faktury_cykliczne FOR EACH ROW EXECUTE FUNCTION faktury_cykliczne_ochrona();
CREATE TRIGGER faktury_cykliczne_wystawienia_ochrona BEFORE UPDATE OR DELETE ON faktury_cykliczne_wystawienia FOR EACH ROW EXECUTE FUNCTION faktury_cykliczne_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("faktury_cykliczne"));
            migrationBuilder.Sql(TenantRls.Enable("faktury_cykliczne_wystawienia"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON faktury_cykliczne TO mojekpir_app;
    GRANT SELECT, INSERT ON faktury_cykliczne_wystawienia TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "faktury_cykliczne_wystawienia");

            migrationBuilder.DropTable(
                name: "faktury_cykliczne");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS faktury_cykliczne_ochrona();");
        }
    }
}
