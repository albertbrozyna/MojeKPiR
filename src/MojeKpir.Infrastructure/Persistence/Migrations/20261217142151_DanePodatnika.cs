using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DanePodatnika : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "firma_dane_podatnika",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dane_osobowe_zaszyfrowane = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    kody_urzedu = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firma_dane_podatnika", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_firma_dane_podatnika_tenant_id",
                table: "firma_dane_podatnika",
                column: "tenant_id",
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("firma_dane_podatnika"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON firma_dane_podatnika TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "firma_dane_podatnika");
        }
    }
}
