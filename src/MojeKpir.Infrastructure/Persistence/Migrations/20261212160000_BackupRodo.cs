using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Etap 13b (ADR-051): rejestr kopii i operacji restore, dowody audytu z importu, znaczniki anonimizacji RODO, zlecenia usunięcia firmy
    /// oraz funkcja <c>purge_tenant</c>. Tabele operacyjne nie należą do modelu EF (surowy SQL w Infrastructure/Backup), więc bez snapshotu.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261212160000_BackupRodo")]
    public partial class BackupRodo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE backupy (
                    id uuid NOT NULL PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    status character varying(16) NOT NULL,
                    tryb_klucza character varying(16) NOT NULL,
                    utworzono_o timestamp with time zone NOT NULL,
                    utworzono_przez uuid NOT NULL,
                    haslo_zaszyfrowane text NULL,
                    rozmiar bigint NULL,
                    sha256 character varying(64) NULL,
                    manifest_sha256 character varying(64) NULL,
                    wygasa_o timestamp with time zone NULL,
                    pobrano_o timestamp with time zone NULL,
                    blad character varying(200) NULL,
                    zakonczono_o timestamp with time zone NULL,
                    wiersze jsonb NULL
                );
                CREATE INDEX ix_backupy_tenant_id_utworzono_o ON backupy (tenant_id, utworzono_o);

                CREATE TABLE restore_operacje (
                    id uuid NOT NULL PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    status character varying(16) NOT NULL,
                    utworzono_o timestamp with time zone NOT NULL,
                    utworzono_przez uuid NOT NULL,
                    haslo_zaszyfrowane text NULL,
                    zrodlo_tenant_id uuid NULL,
                    manifest_sha256 character varying(64) NULL,
                    blad character varying(200) NULL,
                    zakonczono_o timestamp with time zone NULL,
                    wiersze jsonb NULL,
                    lancuch_audytu_zweryfikowany boolean NULL,
                    wpisow_audytu bigint NULL
                );
                CREATE INDEX ix_restore_operacje_tenant_id_utworzono_o ON restore_operacje (tenant_id, utworzono_o);

                CREATE TABLE audyt_archiwalny (
                    id uuid NOT NULL PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    operacja_id uuid NULL,
                    zrodlo_tenant_id uuid NOT NULL,
                    seq bigint NOT NULL,
                    wpis jsonb NOT NULL
                );
                CREATE INDEX ix_audyt_archiwalny_tenant_id_seq ON audyt_archiwalny (tenant_id, zrodlo_tenant_id, seq);

                CREATE TABLE rodo_anonimizacje (
                    id uuid NOT NULL PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    typ character varying(32) NOT NULL,
                    podmiot_id uuid NOT NULL,
                    wykonal uuid NULL,
                    zanonimizowano_o timestamp with time zone NOT NULL,
                    CONSTRAINT uq_rodo_anonimizacje UNIQUE (tenant_id, typ, podmiot_id)
                );

                CREATE TABLE tenant_usuniecia (
                    tenant_id uuid NOT NULL PRIMARY KEY,
                    zlecono_o timestamp with time zone NOT NULL,
                    zlecono_przez uuid NOT NULL,
                    tryb character varying(32) NOT NULL,
                    potwierdzona_kopia_id uuid NULL,
                    potwierdzono_przejecie boolean NOT NULL
                );
                """);

            foreach (var table in new[] { "backupy", "restore_operacje", "audyt_archiwalny", "rodo_anonimizacje", "tenant_usuniecia" })
            {
                migrationBuilder.Sql(TenantRls.Enable(table));
            }

            migrationBuilder.Sql(AppendOnly.Enable("audyt_archiwalny"));
            migrationBuilder.Sql(AppendOnly.Enable("rodo_anonimizacje"));

            // Wyjątek od append-only wyłącznie dla purge_tenant (SECURITY DEFINER: current_user <> session_user, znacznik sesji = tenant wiersza).
            foreach (var table in new[] { "audit_entries", "firma_ustawienia", "audyt_archiwalny", "rodo_anonimizacje" })
            {
                migrationBuilder.Sql(AppendOnlyFunction(table, allowPurge: true));
            }

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION purge_tenant(p_tenant uuid) RETURNS bigint
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $fn$
                DECLARE
                    r record;
                    pending text[];
                    nextpending text[];
                    total bigint := 0;
                    n bigint;
                    progress boolean;
                BEGIN
                    IF p_tenant IS NULL THEN
                        RAISE EXCEPTION 'purge_tenant: brak identyfikatora tenanta';
                    END IF;
                    PERFORM set_config('app.current_tenant', p_tenant::text, true);
                    PERFORM set_config('mojekpir.purge_tenant', p_tenant::text, true);

                    SELECT array_agg(c.table_name::text ORDER BY c.table_name) INTO pending
                    FROM information_schema.columns c
                    JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
                    WHERE c.table_schema = 'public' AND c.column_name = 'tenant_id' AND c.table_name <> 'tenants';

                    LOOP
                        progress := false;
                        nextpending := ARRAY[]::text[];
                        FOR r IN SELECT unnest(pending) AS t LOOP
                            BEGIN
                                EXECUTE format('DELETE FROM %I WHERE tenant_id = $1', r.t) USING p_tenant;
                                GET DIAGNOSTICS n = ROW_COUNT;
                                total := total + n;
                                progress := true;
                            EXCEPTION WHEN foreign_key_violation THEN
                                nextpending := nextpending || r.t;
                            END;
                        END LOOP;
                        EXIT WHEN cardinality(nextpending) = 0;
                        IF NOT progress THEN
                            RAISE EXCEPTION 'purge_tenant: nie można usunąć tabel % (klucze obce)', nextpending;
                        END IF;
                        pending := nextpending;
                    END LOOP;

                    UPDATE tenants SET status = 'Usuniety', nazwa = '[usunięto ' || left(p_tenant::text, 8) || ']' WHERE id = p_tenant;
                    PERFORM set_config('mojekpir.purge_tenant', '', true);
                    RETURN total;
                END;
                $fn$;
                REVOKE ALL ON FUNCTION purge_tenant(uuid) FROM PUBLIC;
                """);

            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON backupy, restore_operacje TO mojekpir_app;
                    GRANT SELECT, INSERT ON audyt_archiwalny, rodo_anonimizacje TO mojekpir_app;
                    GRANT SELECT, INSERT, DELETE ON tenant_usuniecia TO mojekpir_app;
                    GRANT EXECUTE ON FUNCTION purge_tenant(uuid) TO mojekpir_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS purge_tenant(uuid);");
            foreach (var table in new[] { "audit_entries", "firma_ustawienia" })
            {
                migrationBuilder.Sql(AppendOnlyFunction(table, allowPurge: false));
            }

            foreach (var table in new[] { "tenant_usuniecia", "rodo_anonimizacje", "audyt_archiwalny", "restore_operacje", "backupy" })
            {
                migrationBuilder.Sql($"DROP TABLE IF EXISTS {table};");
            }

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS audyt_archiwalny_append_only();");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS rodo_anonimizacje_append_only();");
        }

        private static string AppendOnlyFunction(string table, bool allowPurge)
        {
            var wyjatek = allowPurge
                ? $"""
                    IF TG_OP = 'DELETE' AND current_user <> session_user THEN
                        IF OLD.tenant_id::text = current_setting('mojekpir.purge_tenant', true) THEN
                            RETURN OLD;
                        END IF;
                    END IF;
                    """
                : string.Empty;
            return $"""
                CREATE OR REPLACE FUNCTION {table}_append_only() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    {wyjatek}
                    RAISE EXCEPTION 'Tabela {table} jest append-only (operacja % zabroniona).', TG_OP USING ERRCODE = 'insufficient_privilege';
                END;
                $fn$;
                """;
        }
    }
}
