using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Tlumaczenia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "etykieta",
                table: "pola_wlasne_definicje",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.CreateTable(
                name: "tlumaczenia_jezyk_firmy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    jezyk = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tlumaczenia_jezyk_firmy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tlumaczenia_jezyk_uzytkownika",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    jezyk = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tlumaczenia_jezyk_uzytkownika", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tlumaczenia_nadpisania",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    jezyk = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    klucz = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tekst = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tlumaczenia_nadpisania", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_tlumaczenia_jezyk_firmy_tenant",
                table: "tlumaczenia_jezyk_firmy",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tlumaczenia_jezyk_uzytkownika_user",
                table: "tlumaczenia_jezyk_uzytkownika",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tlumaczenia_nadpisania_klucz",
                table: "tlumaczenia_nadpisania",
                columns: new[] { "tenant_id", "jezyk", "klucz" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("tlumaczenia_nadpisania"));
            migrationBuilder.Sql(TenantRls.Enable("tlumaczenia_jezyk_firmy"));

            // Preferencja języka konta nie należy do tenanta (jak konto): bez RLS po tenancie, dostęp po user_id w zapytaniach aplikacji.
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON tlumaczenia_nadpisania TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON tlumaczenia_jezyk_firmy TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON tlumaczenia_jezyk_uzytkownika TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tlumaczenia_jezyk_firmy");

            migrationBuilder.DropTable(
                name: "tlumaczenia_jezyk_uzytkownika");

            migrationBuilder.DropTable(
                name: "tlumaczenia_nadpisania");

            migrationBuilder.AlterColumn<string>(
                name: "etykieta",
                table: "pola_wlasne_definicje",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000);
        }
    }
}
