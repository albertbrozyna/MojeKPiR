using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Biuro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "biuro_id",
                table: "audit_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "biura",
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
                    table.PrimaryKey("pk_biura", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "biuro_dostepy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    biuro_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    powiazanie_id = table.Column<Guid>(type: "uuid", nullable: false),
                    podmiot_typ = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    podmiot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rola_id = table.Column<Guid>(type: "uuid", nullable: false),
                    przyznal_user = table.Column<Guid>(type: "uuid", nullable: false),
                    przyznano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_biuro_dostepy", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "biuro_powiazania",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    biuro_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    biuro_nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    klient_nazwa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    zainicjowal_strona = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zainicjowal_user = table.Column<Guid>(type: "uuid", nullable: false),
                    zgoda_klienta_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zgoda_biura_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    odwolano_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    odwolal_strona = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    odwolal_user = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    dozwolone_role = table.Column<string>(type: "jsonb", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_biuro_powiazania", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "biuro_czlonkowie",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    biuro_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rola = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    dolaczono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupy_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_biuro_czlonkowie", x => x.id);
                    table.ForeignKey(
                        name: "fk_biuro_czlonkowie_biura_biuro_id",
                        column: x => x.biuro_id,
                        principalTable: "biura",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "biuro_grupy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    biuro_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nazwa = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    opis = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_biuro_grupy", x => x.id);
                    table.ForeignKey(
                        name: "fk_biuro_grupy_biura_biuro_id",
                        column: x => x.biuro_id,
                        principalTable: "biura",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "biuro_zaproszenia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    biuro_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    rola = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    token_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    wygasa_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    zaproszono_przez = table.Column<Guid>(type: "uuid", nullable: false),
                    zaakceptowal_user = table.Column<Guid>(type: "uuid", nullable: true),
                    utworzono_o = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupy_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_biuro_zaproszenia", x => x.id);
                    table.ForeignKey(
                        name: "fk_biuro_zaproszenia_biura_biuro_id",
                        column: x => x.biuro_id,
                        principalTable: "biura",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entries_tenant_actor_type_seq",
                table: "audit_entries",
                columns: new[] { "tenant_id", "actor_type", "seq" });

            migrationBuilder.CreateIndex(
                name: "ix_biuro_czlonkowie_biuro_id_user_id",
                table: "biuro_czlonkowie",
                columns: new[] { "biuro_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_biuro_czlonkowie_user_id",
                table: "biuro_czlonkowie",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_biuro_dostepy_biuro_id",
                table: "biuro_dostepy",
                column: "biuro_id");

            migrationBuilder.CreateIndex(
                name: "ix_biuro_dostepy_powiazanie_id_podmiot_typ_podmiot_id_rola_id",
                table: "biuro_dostepy",
                columns: new[] { "powiazanie_id", "podmiot_typ", "podmiot_id", "rola_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_biuro_dostepy_tenant_id",
                table: "biuro_dostepy",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_biuro_grupy_biuro_id_nazwa",
                table: "biuro_grupy",
                columns: new[] { "biuro_id", "nazwa" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_biuro_powiazania_biuro_id",
                table: "biuro_powiazania",
                column: "biuro_id");

            migrationBuilder.CreateIndex(
                name: "ix_biuro_powiazania_tenant_id",
                table: "biuro_powiazania",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_biuro_zaproszenia_biuro_id",
                table: "biuro_zaproszenia",
                column: "biuro_id");

            migrationBuilder.CreateIndex(
                name: "ix_biuro_zaproszenia_token_hash",
                table: "biuro_zaproszenia",
                column: "token_hash",
                unique: true);

            migrationBuilder.Sql(MojeKpir.Infrastructure.Biuro.BiuroRls.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(MojeKpir.Infrastructure.Biuro.BiuroRls.Down);

            migrationBuilder.DropTable(
                name: "biuro_czlonkowie");

            migrationBuilder.DropTable(
                name: "biuro_dostepy");

            migrationBuilder.DropTable(
                name: "biuro_grupy");

            migrationBuilder.DropTable(
                name: "biuro_powiazania");

            migrationBuilder.DropTable(
                name: "biuro_zaproszenia");

            migrationBuilder.DropTable(
                name: "biura");

            migrationBuilder.DropIndex(
                name: "ix_audit_entries_tenant_actor_type_seq",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "biuro_id",
                table: "audit_entries");
        }
    }
}
