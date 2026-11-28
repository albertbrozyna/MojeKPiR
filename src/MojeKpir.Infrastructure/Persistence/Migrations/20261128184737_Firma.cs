using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Firma : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "firmy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nip = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    regon = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    nazwa_pelna = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nazwa_skrocona = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    adres_siedziby = table.Column<string>(type: "jsonb", nullable: true),
                    adres_dzialalnosci = table.Column<string>(type: "jsonb", nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    telefon = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    data_rozpoczecia_dzialalnosci = table.Column<DateOnly>(type: "date", nullable: true),
                    data_rozpoczecia_ewidencji = table.Column<DateOnly>(type: "date", nullable: true),
                    kody_pkd = table.Column<List<string>>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firmy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "firma_ustawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    firma_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    obowiazuje_od = table.Column<DateOnly>(type: "date", nullable: false),
                    wartosc = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firma_ustawienia", x => x.id);
                    table.ForeignKey(
                        name: "fk_firma_ustawienia_firmy_firma_id",
                        column: x => x.firma_id,
                        principalTable: "firmy",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_firma_ustawienia_firma_id",
                table: "firma_ustawienia",
                column: "firma_id");

            migrationBuilder.CreateIndex(
                name: "ix_firma_ustawienia_tenant_id_firma_id_rodzaj_obowiazuje_od",
                table: "firma_ustawienia",
                columns: new[] { "tenant_id", "firma_id", "rodzaj", "obowiazuje_od" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_firmy_tenant_id",
                table: "firmy",
                column: "tenant_id",
                unique: true);

            // RLS (ADR-015); oś czasu ustawień jest append-only — korekta = nowy wpis z późniejszą datą.
            migrationBuilder.Sql(TenantRls.Enable("firmy"));
            migrationBuilder.Sql(TenantRls.Enable("firma_ustawienia"));
            migrationBuilder.Sql(AppendOnly.Enable("firma_ustawienia"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON firmy TO mojekpir_app;
    GRANT SELECT, INSERT ON firma_ustawienia TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "firma_ustawienia");

            migrationBuilder.DropTable(
                name: "firmy");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS firma_ustawienia_append_only();");
        }
    }
}
