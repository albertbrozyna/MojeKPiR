using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SrodkiTrwale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "srodki_trwale",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rodzaj = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    numer_inwentarzowy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    symbol_kst = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    data_nabycia = table.Column<DateOnly>(type: "date", nullable: false),
                    data_przyjecia = table.Column<DateOnly>(type: "date", nullable: false),
                    data_wprowadzenia = table.Column<DateOnly>(type: "date", nullable: false),
                    wartosc_poczatkowa = table.Column<decimal>(type: "numeric(15,2)", precision: 15, scale: 2, nullable: false),
                    dowod_nabycia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    metoda = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    algorytm = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wariant = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    stawka_wykazu_proc = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    wspolczynnik = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    stawka_proc = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    okres_odpisow = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    pierwszy_odpis = table.Column<DateOnly>(type: "date", nullable: false),
                    uwagi = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    data_zbycia = table.Column<DateOnly>(type: "date", nullable: true),
                    opis_zbycia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pola_wlasne = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    odpisy = table.Column<string>(type: "jsonb", nullable: false),
                    oswiadczenia = table.Column<string>(type: "jsonb", nullable: false),
                    zmiany = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_srodki_trwale", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_srodki_trwale_pola_wlasne_gin",
                table: "srodki_trwale",
                column: "pola_wlasne")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "jsonb_path_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_srodki_trwale_tenant_id_numer_inwentarzowy",
                table: "srodki_trwale",
                columns: new[] { "tenant_id", "numer_inwentarzowy" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("srodki_trwale"));
            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON srodki_trwale TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "srodki_trwale");
        }
    }
}
