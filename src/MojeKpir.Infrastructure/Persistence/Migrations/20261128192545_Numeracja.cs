using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Numeracja : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "serie_numeracji",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    nazwa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wzorzec = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reset = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    aktywna = table.Column<bool>(type: "boolean", nullable: false),
                    typy_dokumentow = table.Column<List<string>>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_serie_numeracji", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_serie_numeracji_tenant_id_kod",
                table: "serie_numeracji",
                columns: new[] { "tenant_id", "kod" },
                unique: true);

            // Liczniki poza modelem EF (stan techniczny): zwiększane atomowo INSERT … ON CONFLICT DO UPDATE … RETURNING.
            migrationBuilder.Sql(@"CREATE TABLE serie_numeracji_liczniki (
  tenant_id uuid NOT NULL,
  seria_id uuid NOT NULL,
  okres varchar(8) NOT NULL,
  ostatni_numer bigint NOT NULL CHECK (ostatni_numer >= 0),
  PRIMARY KEY (tenant_id, seria_id, okres)
);");

            migrationBuilder.Sql(TenantRls.Enable("serie_numeracji"));
            migrationBuilder.Sql(TenantRls.Enable("serie_numeracji_liczniki"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON serie_numeracji, serie_numeracji_liczniki TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "serie_numeracji");

            migrationBuilder.Sql("DROP TABLE IF EXISTS serie_numeracji_liczniki;");
        }
    }
}
