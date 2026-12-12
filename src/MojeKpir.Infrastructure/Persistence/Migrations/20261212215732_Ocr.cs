using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Ocr : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ocr_zadania",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zalacznik_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numer_wersji = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    silnik = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ekstraktory = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    wynik_zaszyfrowany = table.Column<string>(type: "character varying(262144)", maxLength: 262144, nullable: true),
                    kod_bledu = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    kontrahent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    rozstrzygnieto_przez = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zakonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rozstrzygnieto_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wygasa_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ocr_zadania", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ocr_zadania_status",
                table: "ocr_zadania",
                columns: new[] { "tenant_id", "status", "utworzono_o" });

            migrationBuilder.CreateIndex(
                name: "ix_ocr_zadania_wygasa",
                table: "ocr_zadania",
                column: "wygasa_o");

            migrationBuilder.CreateIndex(
                name: "ix_ocr_zadania_zalacznik",
                table: "ocr_zadania",
                columns: new[] { "tenant_id", "zalacznik_id", "numer_wersji" });

            migrationBuilder.Sql(TenantRls.Enable("ocr_zadania"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON ocr_zadania TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ocr_zadania");
        }
    }
}
