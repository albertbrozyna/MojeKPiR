using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UkladyUI : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "uklady_ui",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zasob = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    nazwa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    aktywny = table.Column<bool>(type: "boolean", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    wersja_schematu = table.Column<int>(type: "integer", nullable: false),
                    tresc = table.Column<string>(type: "text", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_uklady_ui", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "uklady_ui_wersje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uklad_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uzytkownik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    numer = table.Column<int>(type: "integer", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    tresc = table.Column<string>(type: "text", nullable: false),
                    wersja_schematu = table.Column<int>(type: "integer", nullable: false),
                    autor = table.Column<Guid>(type: "uuid", nullable: true),
                    powod = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_uklady_ui_wersje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_uklady_ui_zasob",
                table: "uklady_ui",
                columns: new[] { "tenant_id", "zasob", "uzytkownik_id" });

            migrationBuilder.CreateIndex(
                name: "ux_uklady_ui_wersje",
                table: "uklady_ui_wersje",
                columns: new[] { "tenant_id", "uklad_id", "numer" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("uklady_ui"));
            migrationBuilder.Sql(TenantRls.Enable("uklady_ui_wersje"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON uklady_ui TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON uklady_ui_wersje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "uklady_ui");

            migrationBuilder.DropTable(
                name: "uklady_ui_wersje");
        }
    }
}
