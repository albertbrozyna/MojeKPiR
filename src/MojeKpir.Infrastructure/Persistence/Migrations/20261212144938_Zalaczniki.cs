using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Zalaczniki : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "zalaczniki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wlasciciel_typ = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    wlasciciel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    aktualna_wersja = table.Column<int>(type: "integer", nullable: false),
                    usuniety = table.Column<bool>(type: "boolean", nullable: false),
                    usunieto_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    usuniety_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    retencja_do = table.Column<DateOnly>(type: "date", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    utworzony_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zalaczniki", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zalaczniki_wersje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zalacznik_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer = table.Column<int>(type: "integer", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    klucz_obiektu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    klucz_pliku_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    typ_tresci = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    rozmiar = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status_skanu = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    dodany_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    dodano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zalaczniki_wersje", x => x.id);
                    table.ForeignKey(
                        name: "fk_zalaczniki_wersje_zalaczniki_zalacznik_id",
                        column: x => x.zalacznik_id,
                        principalTable: "zalaczniki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_tenant_id_utworzono_o_id",
                table: "zalaczniki",
                columns: new[] { "tenant_id", "utworzono_o", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_tenant_id_wlasciciel_typ_wlasciciel_id_utworzono",
                table: "zalaczniki",
                columns: new[] { "tenant_id", "wlasciciel_typ", "wlasciciel_id", "utworzono_o" });

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_wersje_tenant_id_sha256",
                table: "zalaczniki_wersje",
                columns: new[] { "tenant_id", "sha256" });

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_wersje_zalacznik_id_numer",
                table: "zalaczniki_wersje",
                columns: new[] { "zalacznik_id", "numer" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("zalaczniki"));
            migrationBuilder.Sql(TenantRls.Enable("zalaczniki_wersje"));

            // Załączników nie usuwa się fizycznie (usunięcie miękkie + retencja) — brak DELETE dla roli aplikacji.
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON zalaczniki, zalaczniki_wersje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "zalaczniki_wersje");

            migrationBuilder.DropTable(
                name: "zalaczniki");
        }
    }
}
