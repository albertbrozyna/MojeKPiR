using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DaneEwidencjiSrodkow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "numer_ksef_zbycia",
                table: "srodki_trwale",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "przyczyna_wykreslenia",
                table: "srodki_trwale",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sposob_nabycia",
                table: "srodki_trwale",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "numer_ksef_zbycia",
                table: "srodki_trwale");

            migrationBuilder.DropColumn(
                name: "przyczyna_wykreslenia",
                table: "srodki_trwale");

            migrationBuilder.DropColumn(
                name: "sposob_nabycia",
                table: "srodki_trwale");
        }
    }
}
