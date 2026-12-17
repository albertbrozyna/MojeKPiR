using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KpirEwidencje : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kpir_ewidencje_sprzedazy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    miesiac = table.Column<int>(type: "integer", nullable: false),
                    suma = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    uwagi = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pozycje = table.Column<string>(type: "jsonb", nullable: false),
                    wpisy_kpir = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_ewidencje_sprzedazy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kpir_faktury_kasowe",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_wystawienia = table.Column<DateOnly>(type: "date", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    numer = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kontrahent = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    kwota_naleznosci = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    uregulowano = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    data_uregulowania = table.Column<DateOnly>(type: "date", nullable: true),
                    uwagi = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    uregulowania = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_faktury_kasowe", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kpir_metoda_kasowa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    przychod_poprzedniego_roku = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    data_oswiadczenia = table.Column<DateOnly>(type: "date", nullable: true),
                    kontynuacja = table.Column<bool>(type: "boolean", nullable: false),
                    rozpoczecie_dzialalnosci = table.Column<DateOnly>(type: "date", nullable: true),
                    uwagi = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_metoda_kasowa", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kpir_ewidencje_sprzedazy_tenant_id_rodzaj_rok_miesiac",
                table: "kpir_ewidencje_sprzedazy",
                columns: new[] { "tenant_id", "rodzaj", "rok", "miesiac" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kpir_faktury_kasowe_tenant_id_rok_numer",
                table: "kpir_faktury_kasowe",
                columns: new[] { "tenant_id", "rok", "numer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kpir_metoda_kasowa_tenant_id_rok",
                table: "kpir_metoda_kasowa",
                columns: new[] { "tenant_id", "rok" },
                unique: true);

            foreach (var tabela in new[] { "kpir_ewidencje_sprzedazy", "kpir_faktury_kasowe", "kpir_metoda_kasowa" })
            {
                migrationBuilder.Sql(TenantRls.Enable(tabela));
                migrationBuilder.Sql($@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON {tabela} TO mojekpir_app;
  END IF;
END $$;");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kpir_ewidencje_sprzedazy");

            migrationBuilder.DropTable(
                name: "kpir_faktury_kasowe");

            migrationBuilder.DropTable(
                name: "kpir_metoda_kasowa");
        }
    }
}
