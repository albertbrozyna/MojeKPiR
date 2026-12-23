using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Zus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "zus_platnosci",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    miesiac = table.Column<DateOnly>(type: "date", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    kwota = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    spoleczne = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    zdrowotna = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    fundusze = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    opis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zus_platnosci", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zus_skladki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    miesiac = table.Column<DateOnly>(type: "date", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    kwoty = table.Column<string>(type: "jsonb", nullable: false),
                    razem = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zus_skladki", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zus_ustawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    obowiazuje_od = table.Column<DateOnly>(type: "date", nullable: false),
                    dane = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zus_ustawienia", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_zus_platnosci_tenant_id_data_id",
                table: "zus_platnosci",
                columns: new[] { "tenant_id", "data", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_zus_skladki_wersja",
                table: "zus_skladki",
                columns: new[] { "tenant_id", "miesiac", "wersja" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_zus_ustawienia_od",
                table: "zus_ustawienia",
                columns: new[] { "tenant_id", "obowiazuje_od" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE zus_ustawienia ADD CONSTRAINT ck_zus_ustawienia_od CHECK (EXTRACT(DAY FROM obowiazuje_od) = 1);
ALTER TABLE zus_skladki ADD CONSTRAINT ck_zus_skladki CHECK (EXTRACT(DAY FROM miesiac) = 1 AND razem >= 0 AND wersja >= 1 AND (wersja = 1 OR uzasadnienie IS NOT NULL));
ALTER TABLE zus_platnosci ADD CONSTRAINT ck_zus_platnosci CHECK (
  EXTRACT(DAY FROM miesiac) = 1 AND kwota > 0 AND spoleczne >= 0 AND zdrowotna >= 0 AND fundusze >= 0 AND spoleczne + zdrowotna + fundusze = kwota);");
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION zus_skladki_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
    IF TG_OP = 'DELETE' AND current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
        RETURN OLD;
    END IF;
    RAISE EXCEPTION 'Zatwierdzone składki ZUS są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER zus_skladki_ochrona BEFORE UPDATE OR DELETE ON zus_skladki FOR EACH ROW EXECUTE FUNCTION zus_skladki_ochrona();");

            migrationBuilder.Sql(TenantRls.Enable("zus_ustawienia"));
            migrationBuilder.Sql(TenantRls.Enable("zus_skladki"));
            migrationBuilder.Sql(TenantRls.Enable("zus_platnosci"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON zus_ustawienia, zus_skladki, zus_platnosci TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "zus_platnosci");

            migrationBuilder.DropTable(
                name: "zus_skladki");

            migrationBuilder.DropTable(
                name: "zus_ustawienia");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS zus_skladki_ochrona();");
        }
    }
}
