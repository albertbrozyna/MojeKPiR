using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FirmaDanePodatnika : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kod_urzedu_skarbowego",
                table: "firmy",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "podatnik_data_urodzenia",
                table: "firmy",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "podatnik_imie",
                table: "firmy",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "podatnik_nazwisko",
                table: "firmy",
                type: "character varying(81)",
                maxLength: 81,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kod_urzedu_skarbowego",
                table: "firmy");

            migrationBuilder.DropColumn(
                name: "podatnik_data_urodzenia",
                table: "firmy");

            migrationBuilder.DropColumn(
                name: "podatnik_imie",
                table: "firmy");

            migrationBuilder.DropColumn(
                name: "podatnik_nazwisko",
                table: "firmy");
        }
    }
}
