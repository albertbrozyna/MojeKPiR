using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DodatkiRekordy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dodatki_rekordy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dodatek = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kolekcja = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    dane = table.Column<string>(type: "jsonb", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dodatki_rekordy", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dodatki_rekordy_kolekcja",
                table: "dodatki_rekordy",
                columns: new[] { "tenant_id", "dodatek", "kolekcja", "utworzono_o" });

            // Dane dodatków (ADR-069) podlegają tej samej izolacji co tabele rdzenia: RLS po tenant_id + uprawnienia roli aplikacji.
            migrationBuilder.Sql(TenantRls.Enable("dodatki_rekordy"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON dodatki_rekordy TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dodatki_rekordy");
        }
    }
}
