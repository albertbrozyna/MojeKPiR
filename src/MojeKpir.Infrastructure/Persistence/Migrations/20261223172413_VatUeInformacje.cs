using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VatUeInformacje : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vat_ue_informacje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    miesiac = table.Column<DateOnly>(type: "date", nullable: false),
                    wersja = table.Column<int>(type: "integer", nullable: false),
                    uzasadnienie = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    zatwierdzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pozycje = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vat_ue_informacje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_vat_ue_informacje_wersja",
                table: "vat_ue_informacje",
                columns: new[] { "tenant_id", "miesiac", "wersja" },
                unique: true);

            migrationBuilder.Sql(@"ALTER TABLE vat_ue_informacje ADD CONSTRAINT ck_vat_ue_informacje CHECK (wersja >= 1 AND EXTRACT(DAY FROM miesiac) = 1 AND jsonb_typeof(pozycje) = 'array');
CREATE TRIGGER vat_ue_informacje_ochrona BEFORE UPDATE OR DELETE ON vat_ue_informacje FOR EACH ROW EXECUTE FUNCTION vat_ochrona();");
            migrationBuilder.Sql(TenantRls.Enable("vat_ue_informacje"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON vat_ue_informacje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vat_ue_informacje");
        }
    }
}
