START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki_wersje ADD skanowano_o timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki ADD etykieta_wlasciciela character varying(300);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki ADD opis character varying(1000);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki ADD tekst_szukania character varying(2000) NOT NULL DEFAULT '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE TABLE zalaczniki_tagi (
        id uuid NOT NULL,
        tenant_id uuid NOT NULL,
        zalacznik_id uuid NOT NULL,
        tag character varying(40) NOT NULL,
        CONSTRAINT pk_zalaczniki_tagi PRIMARY KEY (id),
        CONSTRAINT fk_zalaczniki_tagi_zalaczniki_zalacznik_id FOREIGN KEY (zalacznik_id) REFERENCES zalaczniki (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE INDEX ix_zalaczniki_tenant_id_retencja_do ON zalaczniki (tenant_id, retencja_do) WHERE retencja_do IS NOT NULL AND NOT usuniety;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE INDEX ix_zalaczniki_tagi_tenant_id_tag ON zalaczniki_tagi (tenant_id, tag);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE UNIQUE INDEX ix_zalaczniki_tagi_zalacznik_id_tag ON zalaczniki_tagi (zalacznik_id, tag);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki_tagi ENABLE ROW LEVEL SECURITY;
    ALTER TABLE zalaczniki_tagi FORCE ROW LEVEL SECURITY;
    CREATE POLICY tenant_isolation ON zalaczniki_tagi
        USING (tenant_id = NULLIF(current_setting('app.current_tenant', true), '')::uuid)
        WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant', true), '')::uuid);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON zalaczniki_tagi TO mojekpir_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE EXTENSION IF NOT EXISTS unaccent;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE EXTENSION IF NOT EXISTS pg_trgm;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE OR REPLACE FUNCTION mojekpir_unaccent(text) RETURNS text
      LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
      AS $$ SELECT unaccent('unaccent'::regdictionary, $1) $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki NO FORCE ROW LEVEL SECURITY;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    UPDATE zalaczniki SET tekst_szukania = left(nazwa, 2000) WHERE tekst_szukania = '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    ALTER TABLE zalaczniki FORCE ROW LEVEL SECURITY;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE INDEX ix_zalaczniki_fts ON zalaczniki USING gin (to_tsvector('simple', mojekpir_unaccent(tekst_szukania)));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    CREATE INDEX ix_zalaczniki_tekst_trgm ON zalaczniki USING gin (mojekpir_unaccent(lower(tekst_szukania)) gin_trgm_ops);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261226011727_ZalacznikiPelne') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261226011727_ZalacznikiPelne', '10.0.16');
    END IF;
END $EF$;
COMMIT;

