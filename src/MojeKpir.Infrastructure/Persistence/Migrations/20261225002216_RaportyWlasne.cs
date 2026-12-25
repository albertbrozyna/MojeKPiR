using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RaportyWlasne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "raporty_wlasne",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nazwa = table.Column<string>(type: "text", nullable: false),
                    opis = table.Column<string>(type: "text", nullable: false),
                    definicja = table.Column<string>(type: "text", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_raporty_wlasne", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "raporty_wlasne_wersje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    raport_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    numer = table.Column<int>(type: "integer", nullable: false),
                    nazwa = table.Column<string>(type: "text", nullable: false),
                    opis = table.Column<string>(type: "text", nullable: false),
                    definicja = table.Column<string>(type: "text", nullable: false),
                    autor = table.Column<Guid>(type: "uuid", nullable: true),
                    przywrocona_wersja = table.Column<int>(type: "integer", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_raporty_wlasne_wersje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_raporty_wlasne_zakres",
                table: "raporty_wlasne",
                columns: new[] { "tenant_id", "uzytkownik_id" });

            migrationBuilder.CreateIndex(
                name: "ux_raporty_wlasne_wersje",
                table: "raporty_wlasne_wersje",
                columns: new[] { "tenant_id", "raport_id", "numer" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("raporty_wlasne"));
            migrationBuilder.Sql(TenantRls.Enable("raporty_wlasne_wersje"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON raporty_wlasne TO mojekpir_app;
    GRANT SELECT, INSERT, DELETE ON raporty_wlasne_wersje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "raporty_wlasne");

            migrationBuilder.DropTable(
                name: "raporty_wlasne_wersje");
        }
    }
}
