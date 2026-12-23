using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WalutyFaktur : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kurs",
                table: "faktury",
                type: "jsonb",
                nullable: true);

            // Wystawiona faktura w walucie obcej musi mieć kurs (art. 31a ustawy o VAT, ADR-076).
            migrationBuilder.Sql("ALTER TABLE faktury ADD CONSTRAINT ck_faktury_kurs CHECK (status <> 'Wystawiona' OR waluta = 'PLN' OR kurs IS NOT NULL);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE faktury DROP CONSTRAINT ck_faktury_kurs;");
            migrationBuilder.DropColumn(
                name: "kurs",
                table: "faktury");
        }
    }
}
