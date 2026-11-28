using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FirmaRachunkiUlgiStan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "firma_rachunki",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    iban_zaszyfrowany = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    iban_indeks = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    iban_maskowany = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nazwa_banku = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    waluta = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    domyslny = table.Column<bool>(type: "boolean", nullable: false),
                    rachunek_vat = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firma_rachunki", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "firma_ulgi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    od = table.Column<DateOnly>(type: "date", nullable: false),
                    @do = table.Column<DateOnly>(name: "do", type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firma_ulgi", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stany_poczatkowe",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rok = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wartosci = table.Column<string>(type: "jsonb", nullable: false),
                    liczba_korekt = table.Column<int>(type: "integer", nullable: false),
                    ostatnia_korekta_powod = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stany_poczatkowe", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_firma_rachunki_tenant_id_iban_indeks",
                table: "firma_rachunki",
                columns: new[] { "tenant_id", "iban_indeks" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_firma_ulgi_tenant_id_rodzaj",
                table: "firma_ulgi",
                columns: new[] { "tenant_id", "rodzaj" });

            migrationBuilder.CreateIndex(
                name: "ix_stany_poczatkowe_tenant_id_rok",
                table: "stany_poczatkowe",
                columns: new[] { "tenant_id", "rok" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("firma_rachunki"));
            migrationBuilder.Sql(TenantRls.Enable("firma_ulgi"));
            migrationBuilder.Sql(TenantRls.Enable("stany_poczatkowe"));

            // Co najwyżej jeden rachunek domyślny na walutę; sprawdzane przy zatwierdzeniu transakcji (zamiana domyślnego w jednym zapisie).
            migrationBuilder.Sql(@"ALTER TABLE firma_rachunki ADD CONSTRAINT ex_firma_rachunki_jeden_domyslny
  EXCLUDE USING btree (tenant_id WITH =, waluta WITH =) WHERE (domyslny) DEFERRABLE INITIALLY DEFERRED;");

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON firma_rachunki TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE ON firma_ulgi, stany_poczatkowe TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "firma_rachunki");

            migrationBuilder.DropTable(
                name: "firma_ulgi");

            migrationBuilder.DropTable(
                name: "stany_poczatkowe");
        }
    }
}
