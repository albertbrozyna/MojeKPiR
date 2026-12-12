using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Akcje : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "akcje_dostosowania",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    typ_zasobu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kod_akcji = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ukryta = table.Column<bool>(type: "boolean", nullable: false),
                    etykieta = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    kolejnosc = table.Column<int>(type: "integer", nullable: true),
                    grupa = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ikona = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    potwierdzenie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    skrot = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    styl = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_akcje_dostosowania", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "akcje_wlasne",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    typ_zasobu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kod = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    etykieta = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    typ_handlera = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    konfiguracja = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    sekret_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    wlaczona = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_akcje_wlasne", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_akcje_dostosowania_firma",
                table: "akcje_dostosowania",
                columns: new[] { "tenant_id", "typ_zasobu", "kod_akcji" },
                unique: true,
                filter: "uzytkownik_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_akcje_dostosowania_uzytkownik",
                table: "akcje_dostosowania",
                columns: new[] { "tenant_id", "uzytkownik_id", "typ_zasobu", "kod_akcji" },
                unique: true,
                filter: "uzytkownik_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_akcje_wlasne_tenant_id_kod",
                table: "akcje_wlasne",
                columns: new[] { "tenant_id", "kod" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("akcje_dostosowania"));
            migrationBuilder.Sql(TenantRls.Enable("akcje_wlasne"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON akcje_dostosowania TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON akcje_wlasne TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "akcje_dostosowania");

            migrationBuilder.DropTable(
                name: "akcje_wlasne");
        }
    }
}
