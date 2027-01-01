using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UjecieKasoweKurs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "kurs",
                table: "kpir_ujecia_kasowe",
                type: "numeric(18,8)",
                precision: 18,
                scale: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tabela_nbp",
                table: "kpir_ujecia_kasowe",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "kurs",
                table: "kpir_ujecia_kasowe");

            migrationBuilder.DropColumn(
                name: "tabela_nbp",
                table: "kpir_ujecia_kasowe");
        }
    }
}
