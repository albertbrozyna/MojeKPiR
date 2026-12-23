using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KalendarzWykonane : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kalendarz_wykonane",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    klucz = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    wykonano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kalendarz_wykonane", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_kalendarz_wykonane_klucz",
                table: "kalendarz_wykonane",
                columns: new[] { "tenant_id", "klucz" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("kalendarz_wykonane"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON kalendarz_wykonane TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kalendarz_wykonane");
        }
    }
}
