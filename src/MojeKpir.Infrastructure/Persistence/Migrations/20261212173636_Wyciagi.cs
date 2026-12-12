using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Wyciagi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "importy_wyciagow",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rachunek_firmy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parser = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nazwa_pliku = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    zalacznik_id = table.Column<Guid>(type: "uuid", nullable: true),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    okres_od = table.Column<DateOnly>(type: "date", nullable: false),
                    okres_do = table.Column<DateOnly>(type: "date", nullable: false),
                    saldo_poczatkowe = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    saldo_koncowe = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    liczba_transakcji = table.Column<int>(type: "integer", nullable: false),
                    liczba_pominietych_duplikatow = table.Column<int>(type: "integer", nullable: false),
                    ostrzezenia_potwierdzone = table.Column<bool>(type: "boolean", nullable: false),
                    zaimportowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zaimportowal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importy_wyciagow", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "profile_csv",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    mapowanie = table.Column<string>(type: "jsonb", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_profile_csv", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "transakcje_bankowe",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    import_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rachunek_firmy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lp = table.Column<int>(type: "integer", nullable: false),
                    data_ksiegowania = table.Column<DateOnly>(type: "date", nullable: false),
                    data_operacji = table.Column<DateOnly>(type: "date", nullable: true),
                    kwota = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    kontrahent_nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    kontrahent_iban_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    kontrahent_iban_indeks = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    kontrahent_iban_maskowany = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    tytul = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    referencja = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    saldo_po = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transakcje_bankowe", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_importy_wyciagow_okres",
                table: "importy_wyciagow",
                columns: new[] { "tenant_id", "rachunek_firmy_id", "okres_do" });

            migrationBuilder.CreateIndex(
                name: "ux_importy_wyciagow_plik",
                table: "importy_wyciagow",
                columns: new[] { "tenant_id", "rachunek_firmy_id", "sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_profile_csv_nazwa",
                table: "profile_csv",
                columns: new[] { "tenant_id", "nazwa" });

            migrationBuilder.CreateIndex(
                name: "ix_transakcje_bankowe_data",
                table: "transakcje_bankowe",
                columns: new[] { "tenant_id", "rachunek_firmy_id", "data_ksiegowania" });

            migrationBuilder.CreateIndex(
                name: "ix_transakcje_bankowe_iban",
                table: "transakcje_bankowe",
                columns: new[] { "tenant_id", "kontrahent_iban_indeks" });

            migrationBuilder.CreateIndex(
                name: "ix_transakcje_bankowe_import",
                table: "transakcje_bankowe",
                columns: new[] { "tenant_id", "import_id", "lp" });

            migrationBuilder.CreateIndex(
                name: "ux_transakcje_bankowe_hash",
                table: "transakcje_bankowe",
                columns: new[] { "tenant_id", "rachunek_firmy_id", "hash" },
                unique: true);

            foreach (var tabela in new[] { "importy_wyciagow", "transakcje_bankowe", "profile_csv" })
            {
                migrationBuilder.Sql(TenantRls.Enable(tabela));
            }

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON importy_wyciagow TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON transakcje_bankowe TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON profile_csv TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "importy_wyciagow");

            migrationBuilder.DropTable(
                name: "profile_csv");

            migrationBuilder.DropTable(
                name: "transakcje_bankowe");
        }
    }
}
