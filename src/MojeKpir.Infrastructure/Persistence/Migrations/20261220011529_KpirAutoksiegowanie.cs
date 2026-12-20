using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KpirAutoksiegowanie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "dokument_zrodlowy_id",
                table: "kpir_wpisy",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "regula_zrodlowa",
                table: "kpir_wpisy",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "kpir_autoksiegowanie",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    regula = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    kod_powodu = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    wpis_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_zdarzenia = table.Column<DateOnly>(type: "date", nullable: true),
                    liczba_prob = table.Column<int>(type: "integer", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_autoksiegowanie", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_kpir_wpisy_zrodlo",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "dokument_zrodlowy_id", "regula_zrodlowa" },
                unique: true,
                filter: "dokument_zrodlowy_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_kpir_autoksiegowanie_tenant_id_dokument_id_regula",
                table: "kpir_autoksiegowanie",
                columns: new[] { "tenant_id", "dokument_id", "regula" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kpir_autoksiegowanie_tenant_id_status_zmieniono_o",
                table: "kpir_autoksiegowanie",
                columns: new[] { "tenant_id", "status", "zmieniono_o" });

            migrationBuilder.Sql(TenantRls.Enable("kpir_autoksiegowanie"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON kpir_autoksiegowanie TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kpir_autoksiegowanie");

            migrationBuilder.DropIndex(
                name: "ux_kpir_wpisy_zrodlo",
                table: "kpir_wpisy");

            migrationBuilder.DropColumn(
                name: "dokument_zrodlowy_id",
                table: "kpir_wpisy");

            migrationBuilder.DropColumn(
                name: "regula_zrodlowa",
                table: "kpir_wpisy");
        }
    }
}
