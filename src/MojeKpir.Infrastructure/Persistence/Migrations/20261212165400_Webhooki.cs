using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Webhooki : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "consumer",
                table: "inbox_consumed",
                type: "character varying(600)",
                maxLength: 600,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(300)",
                oldMaxLength: 300);

            migrationBuilder.CreateTable(
                name: "webhooki_dostawy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subskrypcja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    typ_zdarzenia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ladunek = table.Column<string>(type: "character varying(65536)", maxLength: 65536, nullable: false),
                    test = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    proby = table.Column<int>(type: "integer", nullable: false),
                    kod_http = table.Column<int>(type: "integer", nullable: true),
                    odpowiedz = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ostatnia_proba_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dostarczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhooki_dostawy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "webhooki_subskrypcje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    typy_zdarzen = table.Column<string>(type: "character varying(5050)", maxLength: 5050, nullable: false),
                    sekret_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    aktywna = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sekret_zmieniono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhooki_subskrypcje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_webhooki_dostawy_status",
                table: "webhooki_dostawy",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_webhooki_dostawy_subskrypcja",
                table: "webhooki_dostawy",
                columns: new[] { "tenant_id", "subskrypcja_id", "utworzono_o" });

            migrationBuilder.Sql(TenantRls.Enable("webhooki_subskrypcje"));
            migrationBuilder.Sql(TenantRls.Enable("webhooki_dostawy"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON webhooki_subskrypcje TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON webhooki_dostawy TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "webhooki_dostawy");

            migrationBuilder.DropTable(
                name: "webhooki_subskrypcje");

            migrationBuilder.AlterColumn<string>(
                name: "consumer",
                table: "inbox_consumed",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(600)",
                oldMaxLength: 600);
        }
    }
}
