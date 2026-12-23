using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WydrukiFaktur : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "faktury_wysylki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    faktura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adres = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    temat = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tresc = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    jezyk = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zlecono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zakonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    kod_bledu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_faktury_wysylki", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wydruki_ustawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    logo_zalacznik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    wyglad = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wydruki_ustawienia", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_faktury_wysylki_tenant_id_faktura_id_zlecono_o",
                table: "faktury_wysylki",
                columns: new[] { "tenant_id", "faktura_id", "zlecono_o" });

            migrationBuilder.CreateIndex(
                name: "ux_wydruki_ustawienia_wersja",
                table: "wydruki_ustawienia",
                columns: new[] { "tenant_id", "wersja" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE wydruki_ustawienia ADD CONSTRAINT ck_wydruki_ustawienia CHECK (wersja >= 1 AND jsonb_typeof(wyglad) = 'object');
ALTER TABLE faktury_wysylki ADD CONSTRAINT ck_faktury_wysylki_status CHECK (status IN ('Oczekuje', 'Wyslana', 'Nieudana') AND (status = 'Oczekuje') = (zakonczono_o IS NULL));
ALTER TABLE faktury_wysylki ADD CONSTRAINT fk_faktury_wysylki_faktury FOREIGN KEY (faktura_id) REFERENCES faktury (id);
CREATE FUNCTION wydruki_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
BEGIN
  RAISE EXCEPTION 'Zapisana wersja ustawień wydruku jest niezmienna' USING ERRCODE = 'check_violation';
END $fn$;
CREATE TRIGGER wydruki_ustawienia_ochrona BEFORE UPDATE ON wydruki_ustawienia FOR EACH ROW EXECUTE FUNCTION wydruki_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("wydruki_ustawienia"));
            migrationBuilder.Sql(TenantRls.Enable("faktury_wysylki"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON wydruki_ustawienia, faktury_wysylki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "faktury_wysylki");

            migrationBuilder.DropTable(
                name: "wydruki_ustawienia");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS wydruki_ochrona();");
        }
    }
}
