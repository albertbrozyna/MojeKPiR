using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParowanieWyciagow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "powod_pominiecia",
                table: "transakcje_bankowe",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stan",
                table: "transakcje_bankowe",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Nowa");

            migrationBuilder.CreateTable(
                name: "dopasowania_transakcji",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transakcja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    zapis_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zapis_utworzony = table.Column<bool>(type: "boolean", nullable: false),
                    okres = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    sposob = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    pewnosc = table.Column<decimal>(type: "numeric(5,4)", precision: 5, scale: 4, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    utworzyl_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cofnieto_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cofnal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uzasadnienia = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dopasowania_transakcji", x => x.id);
                    table.ForeignKey(
                        name: "fk_dopasowania_transakcji_transakcje_bankowe_transakcja_id",
                        column: x => x.transakcja_id,
                        principalTable: "transakcje_bankowe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "parowanie_ustawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dane = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parowanie_ustawienia", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_transakcje_bankowe_stan",
                table: "transakcje_bankowe",
                columns: new[] { "tenant_id", "stan", "data_ksiegowania" });

            migrationBuilder.CreateIndex(
                name: "ix_dopasowania_transakcji_transakcja_id",
                table: "dopasowania_transakcji",
                column: "transakcja_id");

            migrationBuilder.CreateIndex(
                name: "ux_dopasowania_transakcji_transakcja",
                table: "dopasowania_transakcji",
                columns: new[] { "tenant_id", "transakcja_id" },
                unique: true,
                filter: "cofnieto_o IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_dopasowania_transakcji_zapis",
                table: "dopasowania_transakcji",
                columns: new[] { "tenant_id", "zapis_id" },
                unique: true,
                filter: "cofnieto_o IS NULL AND zapis_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_parowanie_ustawienia_firma",
                table: "parowanie_ustawienia",
                column: "tenant_id",
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE transakcje_bankowe ADD CONSTRAINT ck_transakcje_bankowe_stan CHECK (
  stan IN ('Nowa', 'Dopasowana', 'Zignorowana') AND (stan = 'Zignorowana') = (powod_pominiecia IS NOT NULL));
ALTER TABLE dopasowania_transakcji ADD CONSTRAINT ck_dopasowania_transakcji CHECK (
  sposob IN ('Reczne', 'Propozycja', 'Automatyczne') AND (pewnosc IS NULL OR pewnosc BETWEEN 0 AND 1) AND (NOT zapis_utworzony OR zapis_id IS NOT NULL) AND jsonb_typeof(uzasadnienia) = 'array');
ALTER TABLE parowanie_ustawienia ADD CONSTRAINT ck_parowanie_ustawienia CHECK (jsonb_typeof(dane) = 'object');
CREATE FUNCTION dopasowania_transakcji_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['cofnieto_o', 'cofnal_id', 'xmin'];
BEGIN
    IF OLD.cofnieto_o IS NULL AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Dopasowanie jest niezmienne — można je tylko cofnąć.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER dopasowania_transakcji_ochrona BEFORE UPDATE ON dopasowania_transakcji FOR EACH ROW EXECUTE FUNCTION dopasowania_transakcji_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("dopasowania_transakcji"));
            migrationBuilder.Sql(TenantRls.Enable("parowanie_ustawienia"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dopasowania_transakcji, parowanie_ustawienia TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dopasowania_transakcji");

            migrationBuilder.DropTable(
                name: "parowanie_ustawienia");

            migrationBuilder.DropIndex(
                name: "ix_transakcje_bankowe_stan",
                table: "transakcje_bankowe");

            migrationBuilder.Sql("ALTER TABLE transakcje_bankowe DROP CONSTRAINT ck_transakcje_bankowe_stan;");

            migrationBuilder.DropColumn(
                name: "powod_pominiecia",
                table: "transakcje_bankowe");

            migrationBuilder.DropColumn(
                name: "stan",
                table: "transakcje_bankowe");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS dopasowania_transakcji_ochrona();");
        }
    }
}
