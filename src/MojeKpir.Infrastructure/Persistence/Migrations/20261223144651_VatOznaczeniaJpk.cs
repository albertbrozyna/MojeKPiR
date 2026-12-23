using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VatOznaczeniaJpk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "data_operacji",
                table: "vat_zapisy",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "oznaczenia",
                table: "vat_zapisy",
                type: "jsonb",
                nullable: false,
                defaultValue: "{\"Dowod\": null, \"TypDokumentu\": null, \"Kody\": []}");

            // Oznaczenia JPK nie wpływają na kwoty, więc wolno je poprawić także po rozliczeniu (korekta samej ewidencji); reszta zapisu pozostaje niezmienna.
            migrationBuilder.Sql(Ochrona(@"
    IF TG_TABLE_NAME = 'vat_zapisy' AND (to_jsonb(NEW) - ARRAY['oznaczenia', 'xmin']) IS NOT DISTINCT FROM (to_jsonb(OLD) - ARRAY['oznaczenia', 'xmin']) THEN
        RETURN NEW;
    END IF;"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Ochrona(string.Empty));

            migrationBuilder.DropColumn(
                name: "data_operacji",
                table: "vat_zapisy");

            migrationBuilder.DropColumn(
                name: "oznaczenia",
                table: "vat_zapisy");
        }

        private static string Ochrona(string wyjatek) => @"CREATE OR REPLACE FUNCTION vat_ochrona() RETURNS trigger LANGUAGE plpgsql AS $fn$
DECLARE
    zmienne text[] := ARRAY['status', 'miesiac', 'data_vat', 'powod_oczekiwania', 'uzasadnienie', 'rozliczenie_id', 'oznaczenia', 'xmin'];
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF TG_TABLE_NAME = 'vat_zapisy' AND to_jsonb(OLD) ->> 'rozliczenie_id' IS NULL THEN
            RETURN OLD;
        END IF;
        IF current_user <> session_user AND OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
            RETURN OLD;
        END IF;
        RAISE EXCEPTION 'Rozliczonych danych VAT nie można usunąć.' USING ERRCODE = 'insufficient_privilege';
    END IF;" + wyjatek + @"
    IF TG_TABLE_NAME = 'vat_zapisy' AND to_jsonb(OLD) ->> 'rozliczenie_id' IS NULL
        AND (to_jsonb(NEW) - zmienne) IS NOT DISTINCT FROM (to_jsonb(OLD) - zmienne) THEN
        RETURN NEW;
    END IF;
    RAISE EXCEPTION 'Rozliczone dane VAT i treść zapisów są niezmienne.' USING ERRCODE = 'insufficient_privilege';
END;
$fn$;";
    }
}
