using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZakupZaplacony : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "forma_zaplaty",
                table: "dokumenty_zakupu",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "zaplacono_dnia",
                table: "dokumenty_zakupu",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "forma_zaplaty",
                table: "dokumenty_zakupu");

            migrationBuilder.DropColumn(
                name: "zaplacono_dnia",
                table: "dokumenty_zakupu");
        }
    }
}
