using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZalacznikiPelne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "skanowano_o",
                table: "zalaczniki_wersje",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "etykieta_wlasciciela",
                table: "zalaczniki",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "opis",
                table: "zalaczniki",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tekst_szukania",
                table: "zalaczniki",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "zalaczniki_tagi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zalacznik_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zalaczniki_tagi", x => x.id);
                    table.ForeignKey(
                        name: "fk_zalaczniki_tagi_zalaczniki_zalacznik_id",
                        column: x => x.zalacznik_id,
                        principalTable: "zalaczniki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_tenant_id_retencja_do",
                table: "zalaczniki",
                columns: new[] { "tenant_id", "retencja_do" },
                filter: "retencja_do IS NOT NULL AND NOT usuniety");

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_tagi_tenant_id_tag",
                table: "zalaczniki_tagi",
                columns: new[] { "tenant_id", "tag" });

            migrationBuilder.CreateIndex(
                name: "ix_zalaczniki_tagi_zalacznik_id_tag",
                table: "zalaczniki_tagi",
                columns: new[] { "zalacznik_id", "tag" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("zalaczniki_tagi"));

            // Tagi to jedyne dane załącznika kasowane fizycznie (zmiana zestawu); same załączniki i wersje nadal tylko SELECT/INSERT/UPDATE.
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON zalaczniki_tagi TO mojekpir_app;
  END IF;
END $$;");

            // Wyszukiwanie: unaccent (polskie znaki) opakowany w funkcję IMMUTABLE (wymóg indeksów wyrażeniowych), słownik 'simple' (brak słownika polskiego) + trigramy.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent;");
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
            migrationBuilder.Sql(@"CREATE OR REPLACE FUNCTION mojekpir_unaccent(text) RETURNS text
  LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
  AS $$ SELECT unaccent('unaccent'::regdictionary, $1) $$;");

            // Wiersze sprzed migracji: tekst wyszukiwania = nazwa (FORCE RLS wyłączone na czas jednorazowej aktualizacji wszystkich firm).
            migrationBuilder.Sql("ALTER TABLE zalaczniki NO FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("UPDATE zalaczniki SET tekst_szukania = left(nazwa, 2000) WHERE tekst_szukania = '';");
            migrationBuilder.Sql("ALTER TABLE zalaczniki FORCE ROW LEVEL SECURITY;");

            migrationBuilder.Sql("CREATE INDEX ix_zalaczniki_fts ON zalaczniki USING gin (to_tsvector('simple', mojekpir_unaccent(tekst_szukania)));");
            migrationBuilder.Sql("CREATE INDEX ix_zalaczniki_tekst_trgm ON zalaczniki USING gin (mojekpir_unaccent(lower(tekst_szukania)) gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_zalaczniki_tekst_trgm;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_zalaczniki_fts;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS mojekpir_unaccent(text);");

            migrationBuilder.DropTable(
                name: "zalaczniki_tagi");

            migrationBuilder.DropIndex(
                name: "ix_zalaczniki_tenant_id_retencja_do",
                table: "zalaczniki");

            migrationBuilder.DropColumn(
                name: "skanowano_o",
                table: "zalaczniki_wersje");

            migrationBuilder.DropColumn(
                name: "etykieta_wlasciciela",
                table: "zalaczniki");

            migrationBuilder.DropColumn(
                name: "opis",
                table: "zalaczniki");

            migrationBuilder.DropColumn(
                name: "tekst_szukania",
                table: "zalaczniki");
        }
    }
}
