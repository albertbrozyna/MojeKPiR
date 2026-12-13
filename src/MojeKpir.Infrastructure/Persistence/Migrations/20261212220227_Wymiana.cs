using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Wymiana : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "importy_wymiany",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    encja = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    format = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nazwa_pliku = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    odcisk = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    profil_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tryb = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wiersze = table.Column<int>(type: "integer", nullable: false),
                    utworzono = table.Column<int>(type: "integer", nullable: false),
                    zaktualizowano = table.Column<int>(type: "integer", nullable: false),
                    pominieto = table.Column<int>(type: "integer", nullable: false),
                    bledne = table.Column<int>(type: "integer", nullable: false),
                    zaimportowano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zaimportowal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importy_wymiany", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "profile_wymiany",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    encja = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    format = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    opcje = table.Column<string>(type: "jsonb", nullable: false),
                    mapowanie = table.Column<string>(type: "jsonb", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_profile_wymiany", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zadania_eksportu",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    encja = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    format = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    zlecenia_json = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    blad = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    wiersze = table.Column<int>(type: "integer", nullable: true),
                    rozmiar = table.Column<long>(type: "bigint", nullable: true),
                    nazwa_pliku = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    typ_tresci = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tresc = table.Column<byte[]>(type: "bytea", nullable: true),
                    utworzyl_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zakonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wygasa_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zadania_eksportu", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_importy_wymiany_data",
                table: "importy_wymiany",
                columns: new[] { "tenant_id", "zaimportowano_o" });

            migrationBuilder.CreateIndex(
                name: "ux_importy_wymiany_odcisk",
                table: "importy_wymiany",
                columns: new[] { "tenant_id", "encja", "odcisk" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_profile_wymiany_nazwa",
                table: "profile_wymiany",
                columns: new[] { "tenant_id", "encja", "nazwa" });

            migrationBuilder.CreateIndex(
                name: "ix_zadania_eksportu_status",
                table: "zadania_eksportu",
                columns: new[] { "tenant_id", "status", "utworzono_o" });

            migrationBuilder.CreateIndex(
                name: "ix_zadania_eksportu_wygasa",
                table: "zadania_eksportu",
                column: "wygasa_o");
            foreach (var tabela in new[] { "profile_wymiany", "importy_wymiany", "zadania_eksportu" })
            {
                migrationBuilder.Sql(TenantRls.Enable(tabela));
            }

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON profile_wymiany TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON importy_wymiany TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON zadania_eksportu TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "importy_wymiany");

            migrationBuilder.DropTable(
                name: "profile_wymiany");

            migrationBuilder.DropTable(
                name: "zadania_eksportu");
        }
    }
}
