using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StanOtwarciaSrodkow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "otwarcie_do",
                table: "srodki_trwale",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "otwarcie_koszt",
                table: "srodki_trwale",
                type: "numeric(15,2)",
                precision: 15,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "otwarcie_umorzenie",
                table: "srodki_trwale",
                type: "numeric(15,2)",
                precision: 15,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "otwarcie_w_tym_roku",
                table: "srodki_trwale",
                type: "numeric(15,2)",
                precision: 15,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "otwarcie_do",
                table: "srodki_trwale");

            migrationBuilder.DropColumn(
                name: "otwarcie_koszt",
                table: "srodki_trwale");

            migrationBuilder.DropColumn(
                name: "otwarcie_umorzenie",
                table: "srodki_trwale");

            migrationBuilder.DropColumn(
                name: "otwarcie_w_tym_roku",
                table: "srodki_trwale");
        }
    }
}
