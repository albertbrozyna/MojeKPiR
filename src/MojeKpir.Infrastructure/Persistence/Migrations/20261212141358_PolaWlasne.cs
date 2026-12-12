using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PolaWlasne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "pola_wlasne",
                table: "kontrahenci",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.CreateTable(
                name: "pola_wlasne_definicje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    typ_encji = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    klucz = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    etykieta = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    typ = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    wymagane = table.Column<bool>(type: "boolean", nullable: false),
                    domyslna_json = table.Column<string>(type: "jsonb", nullable: true),
                    kolejnosc = table.Column<int>(type: "integer", nullable: false),
                    grupa = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    opcje_json = table.Column<string>(type: "jsonb", nullable: true),
                    wrazliwe = table.Column<bool>(type: "boolean", nullable: false),
                    przeszukiwalne = table.Column<bool>(type: "boolean", nullable: false),
                    zarchiwizowana = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pola_wlasne_definicje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kontrahenci_pola_wlasne_gin",
                table: "kontrahenci",
                column: "pola_wlasne")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_pola_wlasne_definicje_tenant_id_typ_encji_klucz",
                table: "pola_wlasne_definicje",
                columns: new[] { "tenant_id", "typ_encji", "klucz" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pola_wlasne_definicje_tenant_id_typ_encji_kolejnosc",
                table: "pola_wlasne_definicje",
                columns: new[] { "tenant_id", "typ_encji", "kolejnosc" });

            // Funkcje pomocnicze dla sortowania/filtrowania po polach własnych (klucz zawsze jako parametr; rzutowania chronione typem JSON).
            migrationBuilder.Sql(@"CREATE FUNCTION pola_wlasne_tekst(j jsonb, k text) RETURNS text
  LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$ SELECT j ->> k $$;");
            migrationBuilder.Sql(@"CREATE FUNCTION pola_wlasne_liczba(j jsonb, k text) RETURNS numeric
  LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$ SELECT CASE WHEN jsonb_typeof(j -> k) = 'number' THEN (j ->> k)::numeric END $$;");
            migrationBuilder.Sql(@"CREATE FUNCTION pola_wlasne_kwota(j jsonb, k text) RETURNS numeric
  LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$ SELECT CASE WHEN jsonb_typeof(j -> k -> 'kwota') = 'string' THEN (j -> k ->> 'kwota')::numeric END $$;");

            migrationBuilder.Sql(TenantRls.Enable("pola_wlasne_definicje"));

            // Definicji nigdy się nie usuwa (archiwizacja) — brak DELETE; wartości w kontrahenci.pola_wlasne objęte istniejącymi uprawnieniami tabeli.
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE ON pola_wlasne_definicje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pola_wlasne_definicje");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pola_wlasne_kwota(jsonb, text);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pola_wlasne_liczba(jsonb, text);");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pola_wlasne_tekst(jsonb, text);");

            migrationBuilder.DropIndex(
                name: "ix_kontrahenci_pola_wlasne_gin",
                table: "kontrahenci");

            migrationBuilder.DropColumn(
                name: "pola_wlasne",
                table: "kontrahenci");
        }
    }
}
