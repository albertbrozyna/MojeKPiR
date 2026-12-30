using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RaportZgodnosci : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "zlecenia_raportu_zgodnosci",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_od = table.Column<DateOnly>(type: "date", nullable: false),
                    data_do = table.Column<DateOnly>(type: "date", nullable: false),
                    sekcje = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    blad = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    kompletny = table.Column<bool>(type: "boolean", nullable: false),
                    nazwa_pliku = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    rozmiar = table.Column<long>(type: "bigint", nullable: true),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    manifest_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    hash_glowy_audytu = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    lancuch_audytu_poprawny = table.Column<bool>(type: "boolean", nullable: false),
                    liczba_plikow = table.Column<int>(type: "integer", nullable: false),
                    klucz_podpisu_zaszyfrowany = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    tresc = table.Column<byte[]>(type: "bytea", nullable: true),
                    utworzyl_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zakonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wygasa_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zlecenia_raportu_zgodnosci", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_zlecenia_raportu_zgodnosci_status",
                table: "zlecenia_raportu_zgodnosci",
                columns: new[] { "tenant_id", "status", "utworzono_o" });

            migrationBuilder.CreateIndex(
                name: "ix_zlecenia_raportu_zgodnosci_wygasa",
                table: "zlecenia_raportu_zgodnosci",
                column: "wygasa_o");

            migrationBuilder.Sql(TenantRls.Enable("zlecenia_raportu_zgodnosci"));
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT SELECT, INSERT, UPDATE, DELETE ON zlecenia_raportu_zgodnosci TO mojekpir_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "zlecenia_raportu_zgodnosci");
        }
    }
}
