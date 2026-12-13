using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KatalogIKursyWalut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kursy_walut",
                columns: table => new
                {
                    tabela = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    data_obowiazywania = table.Column<DateOnly>(type: "date", nullable: false),
                    numer_tabeli = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    kurs = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    zrodlo = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    pobrano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kursy_walut", x => new { x.tabela, x.waluta, x.data_obowiazywania });
                });

            migrationBuilder.CreateTable(
                name: "kursy_walut_pokrycie",
                columns: table => new
                {
                    tabela = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    data_od = table.Column<DateOnly>(type: "date", nullable: false),
                    data_do = table.Column<DateOnly>(type: "date", nullable: false),
                    pobrano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kursy_walut_pokrycie", x => new { x.tabela, x.waluta, x.data_od, x.data_do });
                });

            migrationBuilder.CreateTable(
                name: "pozycje_katalogu",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kod = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    jednostka = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cena_netto = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    stawka_vat = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    pkwiu = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    cn = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    opis = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    zarchiwizowana = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pola_wlasne = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pozycje_katalogu", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_pozycje_katalogu_pola_wlasne_gin",
                table: "pozycje_katalogu",
                column: "pola_wlasne")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_pozycje_katalogu_tenant_id_nazwa_id",
                table: "pozycje_katalogu",
                columns: new[] { "tenant_id", "nazwa", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_pozycje_katalogu_tenant_id_utworzono_o_id",
                table: "pozycje_katalogu",
                columns: new[] { "tenant_id", "utworzono_o", "id" });

            migrationBuilder.CreateIndex(
                name: "ux_pozycje_katalogu_kod",
                table: "pozycje_katalogu",
                columns: new[] { "tenant_id", "kod" },
                unique: true);

            // Katalog: tabela tenantowa — RLS jak pozostałe tabele z tenant_id.
            migrationBuilder.Sql(TenantRls.Enable("pozycje_katalogu"));

            // Kursy walut: dane referencyjne publikowane przez NBP, wspólne dla wszystkich firm (nie zawierają danych tenanta) — celowo BEZ tenant_id i BEZ RLS
            // (jak reguly_wartosci, ADR-021/ADR-059). Rola aplikacyjna: SELECT + INSERT (cache zasilany przez job i zapytania; opublikowany kurs jest niezmienny, więc bez UPDATE/DELETE).
            migrationBuilder.Sql("ALTER TABLE kursy_walut ADD CONSTRAINT ck_kursy_walut_kurs CHECK (kurs > 0 AND tabela IN ('A', 'B'));");
            migrationBuilder.Sql("ALTER TABLE kursy_walut_pokrycie ADD CONSTRAINT ck_kursy_walut_pokrycie CHECK (data_od <= data_do AND tabela IN ('A', 'B'));");
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON pozycje_katalogu TO mojekpir_app;
    GRANT SELECT, INSERT ON kursy_walut TO mojekpir_app;
    GRANT SELECT, INSERT ON kursy_walut_pokrycie TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kursy_walut");

            migrationBuilder.DropTable(
                name: "kursy_walut_pokrycie");

            migrationBuilder.DropTable(
                name: "pozycje_katalogu");
        }
    }
}
