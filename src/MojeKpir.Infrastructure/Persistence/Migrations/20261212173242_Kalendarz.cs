using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MojeKpir.Infrastructure.Persistence;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Kalendarz : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "kalendarz_terminy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tytul = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    opis = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    czestotliwosc = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    interwal = table.Column<int>(type: "integer", nullable: false),
                    powtarzaj_do = table.Column<DateOnly>(type: "date", nullable: true),
                    liczba_wystapien = table.Column<int>(type: "integer", nullable: true),
                    przesuniecie = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    przypomnij_dni_wczesniej = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    adresat_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    aktywny = table.Column<bool>(type: "boolean", nullable: false),
                    ukonczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kalendarz_terminy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kalendarz_zrodla_ustawienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kod = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    wlaczone = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kalendarz_zrodla_ustawienia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "powiadomienia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    tytul = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tresc = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    poziom = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    link = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    klucz_dedup = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    przeczytano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    wyslano_email_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_powiadomienia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "powiadomienia_preferencje",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kanaly = table.Column<string>(type: "character varying(610)", maxLength: 610, nullable: false),
                    tryb = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wyciszone_typy = table.Column<string>(type: "character varying(1830)", maxLength: 1830, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_powiadomienia_preferencje", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kalendarz_terminy_data",
                table: "kalendarz_terminy",
                columns: new[] { "tenant_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ux_kalendarz_zrodla_ustawienia_kod",
                table: "kalendarz_zrodla_ustawienia",
                columns: new[] { "tenant_id", "kod" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_powiadomienia_uzytkownik",
                table: "powiadomienia",
                columns: new[] { "tenant_id", "user_id", "utworzono_o" });

            migrationBuilder.CreateIndex(
                name: "ux_powiadomienia_dedup",
                table: "powiadomienia",
                columns: new[] { "tenant_id", "user_id", "klucz_dedup" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_powiadomienia_preferencje_uzytkownik",
                table: "powiadomienia_preferencje",
                columns: new[] { "tenant_id", "user_id" },
                unique: true);

            migrationBuilder.Sql(TenantRls.Enable("kalendarz_terminy"));
            migrationBuilder.Sql(TenantRls.Enable("kalendarz_zrodla_ustawienia"));
            migrationBuilder.Sql(TenantRls.Enable("powiadomienia"));
            migrationBuilder.Sql(TenantRls.Enable("powiadomienia_preferencje"));

            migrationBuilder.Sql(@"DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON kalendarz_terminy TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON kalendarz_zrodla_ustawienia TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON powiadomienia TO mojekpir_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON powiadomienia_preferencje TO mojekpir_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kalendarz_terminy");

            migrationBuilder.DropTable(
                name: "kalendarz_zrodla_ustawienia");

            migrationBuilder.DropTable(
                name: "powiadomienia");

            migrationBuilder.DropTable(
                name: "powiadomienia_preferencje");
        }
    }
}
