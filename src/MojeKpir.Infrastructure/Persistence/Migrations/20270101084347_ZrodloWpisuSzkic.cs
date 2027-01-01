using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZrodloWpisuSzkic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_kpir_wpisy_zrodlo",
                table: "kpir_wpisy");

            migrationBuilder.CreateIndex(
                name: "ux_kpir_wpisy_zrodlo",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "dokument_zrodlowy_id", "regula_zrodlowa" },
                unique: true,
                filter: "dokument_zrodlowy_id IS NOT NULL AND status = 'Roboczy'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_kpir_wpisy_zrodlo",
                table: "kpir_wpisy");

            migrationBuilder.CreateIndex(
                name: "ux_kpir_wpisy_zrodlo",
                table: "kpir_wpisy",
                columns: new[] { "tenant_id", "dokument_zrodlowy_id", "regula_zrodlowa" },
                unique: true,
                filter: "dokument_zrodlowy_id IS NOT NULL");
        }
    }
}
