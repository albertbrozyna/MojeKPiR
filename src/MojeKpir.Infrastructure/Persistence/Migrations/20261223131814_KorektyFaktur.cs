using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KorektyFaktur : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "korekta",
                table: "faktury",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "korygowana_faktura_id",
                table: "faktury",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "nr_korekty",
                table: "faktury",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_faktury_korekta",
                table: "faktury",
                columns: new[] { "tenant_id", "korygowana_faktura_id", "nr_korekty" },
                unique: true,
                filter: "korygowana_faktura_id IS NOT NULL");

            // Korekta (art. 106j): komplet danych albo żaden; faktura pierwotna musi istnieć.
            migrationBuilder.Sql(@"ALTER TABLE faktury ADD CONSTRAINT ck_faktury_korekta CHECK (
  (korygowana_faktura_id IS NULL AND nr_korekty IS NULL AND korekta IS NULL)
  OR (korygowana_faktura_id IS NOT NULL AND korygowana_faktura_id <> id AND nr_korekty >= 1 AND korekta IS NOT NULL));
ALTER TABLE faktury ADD CONSTRAINT fk_faktury_korygowana FOREIGN KEY (korygowana_faktura_id) REFERENCES faktury (id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE faktury DROP CONSTRAINT fk_faktury_korygowana, DROP CONSTRAINT ck_faktury_korekta;");
            migrationBuilder.DropIndex(
                name: "ux_faktury_korekta",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "korekta",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "korygowana_faktura_id",
                table: "faktury");

            migrationBuilder.DropColumn(
                name: "nr_korekty",
                table: "faktury");
        }
    }
}
