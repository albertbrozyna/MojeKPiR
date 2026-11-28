using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Kontrahenci : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kontrahenci",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    rodzaj_identyfikatora = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    identyfikator = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    kraj_identyfikatora = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    adres = table.Column<string>(type: "jsonb", nullable: true),
                    kraj = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    telefon = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    dostawca = table.Column<bool>(type: "boolean", nullable: false),
                    odbiorca = table.Column<bool>(type: "boolean", nullable: false),
                    domyslny_termin_platnosci_dni = table.Column<int>(type: "integer", nullable: true),
                    notatki = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    zarchiwizowany = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kontrahenci", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kontrahent_rachunki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    numer_indeks = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    numer_maskowany = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    status_weryfikacji = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ostatnia_weryfikacja = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kontrahent_rachunki", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kontrahenci_tenant_id_nazwa_id",
                table: "kontrahenci",
                columns: new[] { "tenant_id", "nazwa", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_kontrahenci_tenant_id_utworzono_o_id",
                table: "kontrahenci",
                columns: new[] { "tenant_id", "utworzono_o", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_kontrahenci_aktywny_nip",
                table: "kontrahenci",
                columns: new[] { "tenant_id", "identyfikator" },
                unique: true,
                filter: "rodzaj_identyfikatora = 'Nip' AND NOT zarchiwizowany");

            migrationBuilder.CreateIndex(
                name: "ix_kontrahent_rachunki_tenant_id_kontrahent_id_numer_indeks",
                table: "kontrahent_rachunki",
                columns: new[] { "tenant_id", "kontrahent_id", "numer_indeks" },
                unique: true);

            // Wyszukiwanie po fragmencie nazwy (ILIKE '%fraza%') — indeks trigramowy.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
            migrationBuilder.Sql("CREATE INDEX ix_kontrahenci_nazwa_trgm ON kontrahenci USING gin (nazwa gin_trgm_ops);");

            migrationBuilder.Sql(TenantRls.Enable("kontrahenci"));
            migrationBuilder.Sql(TenantRls.Enable("kontrahent_rachunki"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON kontrahenci TO mojekpir_app;
    GRANT SELECT, INSERT, DELETE ON kontrahent_rachunki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kontrahenci");

            migrationBuilder.DropTable(
                name: "kontrahent_rachunki");
        }
    }
}
