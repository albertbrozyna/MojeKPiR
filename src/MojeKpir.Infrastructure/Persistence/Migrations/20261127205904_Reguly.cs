using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Reguly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reguly_wartosci",
                columns: table => new
                {
                    klucz = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    obowiazuje_od = table.Column<DateOnly>(type: "date", nullable: false),
                    obowiazuje_do = table.Column<DateOnly>(type: "date", nullable: true),
                    wartosc = table.Column<string>(type: "jsonb", nullable: false),
                    zrodlo_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    zrodlo_akt = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    zrodlo_jednostka = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    zweryfikowano_dnia = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reguly_wartosci", x => new { x.klucz, x.obowiazuje_od });
                });

            // Przedziały obowiązywania tego samego klucza nie mogą się nakładać (daterange domknięty; NULL = bezterminowo).
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            migrationBuilder.Sql(@"ALTER TABLE reguly_wartosci ADD CONSTRAINT reguly_wartosci_bez_nakladania
    EXCLUDE USING gist (klucz WITH =, daterange(obowiazuje_od, obowiazuje_do, '[]') WITH &&);");

            // Dane reguł zmienia wyłącznie migrator/seeder (rola owner); aplikacja ma tylko odczyt.
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT ON reguly_wartosci TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reguly_wartosci");
        }
    }
}
