using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Wyglad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wyglad_firmy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    paleta = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wyglad_firmy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "wyglad_uzytkownika",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tryb = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    paleta = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wyglad_uzytkownika", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_wyglad_firmy_tenant",
                table: "wyglad_firmy",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_wyglad_uzytkownika_user",
                table: "wyglad_uzytkownika",
                column: "user_id",
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("wyglad_firmy"));

            // Wybór użytkownika należy do konta, nie do firmy: bez RLS po tenancie, zapytania zawsze filtrują po user_id bieżącej sesji (jak język konta).
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON wyglad_firmy TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON wyglad_uzytkownika TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wyglad_firmy");

            migrationBuilder.DropTable(
                name: "wyglad_uzytkownika");
        }
    }
}
