using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Pit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pit_odliczenia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    od_miesiaca = table.Column<int>(type: "integer", nullable: true),
                    rok_straty = table.Column<int>(type: "integer", nullable: true),
                    opis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pit_odliczenia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pit_wplaty",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    okres = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    opis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pit_wplaty", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pit_zaliczki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    okres = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    kwoty = table.Column<string>(type: "jsonb", nullable: false),
                    poprzednie = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    zaliczka = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pit_zaliczki", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pit_odliczenia_tenant_id_rok_id",
                table: "pit_odliczenia",
                columns: new[] { "tenant_id", "rok", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_pit_wplaty_tenant_id_data_id",
                table: "pit_wplaty",
                columns: new[] { "tenant_id", "data", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_pit_zaliczki_wersja",
                table: "pit_zaliczki",
                columns: new[] { "tenant_id", "okres", "wersja" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE pit_zaliczki ADD CONSTRAINT ck_pit_zaliczki CHECK (
  okres ~ '^\d{4}-(\d{2}|Q[1-4])$' AND left(okres, 4)::int = rok AND poprzednie >= 0 AND zaliczka >= 0 AND wersja >= 1 AND (wersja = 1 OR uzasadnienie IS NOT NULL));
ALTER TABLE pit_wplaty ADD CONSTRAINT ck_pit_wplaty CHECK (okres ~ '^\d{4}(-(\d{2}|Q[1-4]))?$' AND left(okres, 4)::int = rok AND kwota > 0);
ALTER TABLE pit_odliczenia ADD CONSTRAINT ck_pit_odliczenia CHECK (kwota > 0 AND (od_miesiaca IS NULL OR od_miesiaca BETWEEN 1 AND 12) AND (rok_straty IS NULL OR rok_straty < rok));");
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION pit_zaliczki_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'Zatwierdzone zaliczki PIT są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER pit_zaliczki_ochrona BEFORE UPDATE OR DELETE ON pit_zaliczki FOR EACH ROW EXECUTE FUNCTION pit_zaliczki_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("pit_zaliczki"));
            migrationBuilder.Sql(TenantRls.Enable("pit_wplaty"));
            migrationBuilder.Sql(TenantRls.Enable("pit_odliczenia"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON pit_zaliczki, pit_wplaty, pit_odliczenia TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pit_odliczenia");

            migrationBuilder.DropTable(
                name: "pit_wplaty");

            migrationBuilder.DropTable(
                name: "pit_zaliczki");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pit_zaliczki_ochrona();");
        }
    }
}
