using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KosztZbyciaSrodka : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "koszt_zbycia",
                table: "srodki_trwale",
                type: "numeric(15,2)",
                precision: 15,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "wpis_kpir_zbycia_id",
                table: "srodki_trwale",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "koszt_zbycia",
                table: "srodki_trwale");

            migrationBuilder.DropColumn(
                name: "wpis_kpir_zbycia_id",
                table: "srodki_trwale");
        }
    }
}
