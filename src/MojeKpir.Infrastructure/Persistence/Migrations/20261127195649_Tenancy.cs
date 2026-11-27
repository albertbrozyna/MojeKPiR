using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Tenancy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "czlonkostwa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    dolaczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    role_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_czlonkostwa", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "role",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    opis = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    kod_szablonu = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    uprawnienia = table.Column<List<string>>(type: "text[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    utworzono_przez = table.Column<Guid>(type: "uuid", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zaproszenia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    rola = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    wygasa_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zaproszono_przez = table.Column<Guid>(type: "uuid", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zaproszenia", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_czlonkostwa_tenant_id_user_id",
                table: "czlonkostwa",
                columns: new[] { "tenant_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_czlonkostwa_user_id",
                table: "czlonkostwa",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_role_tenant_id_kod_szablonu",
                table: "role",
                columns: new[] { "tenant_id", "kod_szablonu" },
                unique: true,
                filter: "kod_szablonu IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_role_tenant_id_nazwa",
                table: "role",
                columns: new[] { "tenant_id", "nazwa" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_zaproszenia_token_hash",
                table: "zaproszenia",
                column: "token_hash",
                unique: true);

            // RLS: trzy warstwy izolacji (ADR-015). tenants to rejestr systemowy bez RLS.
            migrationBuilder.Sql(TenantRls.EnableWithUserRead("czlonkostwa", "user_id"));
            migrationBuilder.Sql(TenantRls.Enable("role"));
            migrationBuilder.Sql(TenantRls.Enable("zaproszenia"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON tenants, zaproszenia TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON czlonkostwa, role TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "czlonkostwa");

            migrationBuilder.DropTable(
                name: "role");

            migrationBuilder.DropTable(
                name: "tenants");

            migrationBuilder.DropTable(
                name: "zaproszenia");
        }
    }
}
