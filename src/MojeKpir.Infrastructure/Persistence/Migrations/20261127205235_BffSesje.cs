using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BffSesje : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "amr",
                table: "sesje_uzytkownikow",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<Guid>(
                name: "aktywny_tenant",
                table: "sesje_uzytkownikow",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "uchwyt_hash",
                table: "sesje_uzytkownikow",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_sesje_uzytkownikow_uchwyt_hash",
                table: "sesje_uzytkownikow",
                column: "uchwyt_hash",
                unique: true,
                filter: "uchwyt_hash IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sesje_uzytkownikow_uchwyt_hash",
                table: "sesje_uzytkownikow");

            migrationBuilder.DropColumn(
                name: "aktywny_tenant",
                table: "sesje_uzytkownikow");

            migrationBuilder.DropColumn(
                name: "uchwyt_hash",
                table: "sesje_uzytkownikow");

            migrationBuilder.AlterColumn<string>(
                name: "amr",
                table: "sesje_uzytkownikow",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);
        }
    }
}
