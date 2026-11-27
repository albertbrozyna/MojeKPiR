using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MfaApiKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "amr",
                table: "sesje_uzytkownikow",
                type: "text",
                nullable: false,
                defaultValue: "pwd");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "auth_time",
                table: "sesje_uzytkownikow",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.CreateTable(
                name: "klucze_api",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    prefiks = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sekret_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    utworzony_przez = table.Column<Guid>(type: "uuid", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    wygasa_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ostatnio_uzyto = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    odwolany = table.Column<bool>(type: "boolean", nullable: false),
                    uprawnienia = table.Column<List<string>>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_klucze_api", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mfa_konfiguracje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sekret_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    potwierdzona = table.Column<bool>(type: "boolean", nullable: false),
                    ostatni_krok = table.Column<long>(type: "bigint", nullable: false),
                    bledne_proby = table.Column<int>(type: "integer", nullable: false),
                    blokada_do = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    kody_odzyskiwania = table.Column<List<string>>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mfa_konfiguracje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_klucze_api_tenant_id_prefiks",
                table: "klucze_api",
                columns: new[] { "tenant_id", "prefiks" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mfa_konfiguracje_user_id",
                table: "mfa_konfiguracje",
                column: "user_id",
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("klucze_api"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON klucze_api TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON mfa_konfiguracje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "klucze_api");

            migrationBuilder.DropTable(
                name: "mfa_konfiguracje");

            migrationBuilder.DropColumn(
                name: "amr",
                table: "sesje_uzytkownikow");

            migrationBuilder.DropColumn(
                name: "auth_time",
                table: "sesje_uzytkownikow");
        }
    }
}
