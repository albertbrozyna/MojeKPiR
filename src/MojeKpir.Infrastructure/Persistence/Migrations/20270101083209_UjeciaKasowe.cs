using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UjeciaKasowe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "bez_metody_kasowej",
                table: "kpir_autoksiegowanie",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "kpir_ujecia_kasowe",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rozrachunek_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platnosc_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    przypisano = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    przychod = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    cofa_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cofniete = table.Column<bool>(type: "boolean", nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    koszty = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kpir_ujecia_kasowe", x => x.id);
                    table.ForeignKey(
                        name: "fk_kpir_ujecia_kasowe_platnosci_platnosc_id",
                        column: x => x.platnosc_id,
                        principalTable: "platnosci",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_kpir_ujecia_kasowe_rozrachunki_rozrachunek_id",
                        column: x => x.rozrachunek_id,
                        principalTable: "rozrachunki",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kpir_ujecia_kasowe_platnosc_id",
                table: "kpir_ujecia_kasowe",
                column: "platnosc_id");

            migrationBuilder.CreateIndex(
                name: "ix_kpir_ujecia_kasowe_rozrachunek_id",
                table: "kpir_ujecia_kasowe",
                column: "rozrachunek_id");

            migrationBuilder.CreateIndex(
                name: "ux_kpir_ujecia_kasowe_cofa",
                table: "kpir_ujecia_kasowe",
                columns: new[] { "tenant_id", "cofa_id" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE kpir_ujecia_kasowe ADD CONSTRAINT ck_kpir_ujecia_kasowe CHECK (przypisano <> 0 AND NOT (cofniete AND cofa_id IS NOT NULL));
CREATE FUNCTION kpir_ujecia_kasowe_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['cofniete', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Ujęcia kasowego nie można usunąć — cofnij płatność.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF NOT OLD.cofniete AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Zapisane ujęcie kasowe jest niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;
CREATE TRIGGER kpir_ujecia_kasowe_ochrona BEFORE UPDATE OR DELETE ON kpir_ujecia_kasowe FOR EACH ROW EXECUTE FUNCTION kpir_ujecia_kasowe_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("kpir_ujecia_kasowe"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON kpir_ujecia_kasowe TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kpir_ujecia_kasowe");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS kpir_ujecia_kasowe_ochrona();");

            migrationBuilder.DropColumn(
                name: "bez_metody_kasowej",
                table: "kpir_autoksiegowanie");
        }
    }
}
