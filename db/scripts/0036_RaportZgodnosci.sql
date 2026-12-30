START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261230012207_RaportZgodnosci') THEN
    CREATE TABLE zlecenia_raportu_zgodnosci (
        id uuid NOT NULL,
        tenant_id uuid NOT NULL,
        data_od date NOT NULL,
        data_do date NOT NULL,
        sekcje jsonb NOT NULL,
        status character varying(20) NOT NULL,
        blad character varying(200),
        kompletny boolean NOT NULL,
        nazwa_pliku character varying(120),
        rozmiar bigint,
        sha256 character varying(64),
        manifest_sha256 character varying(64),
        hash_glowy_audytu character varying(128),
        lancuch_audytu_poprawny boolean NOT NULL,
        liczba_plikow integer NOT NULL,
        klucz_podpisu_zaszyfrowany character varying(2000),
        tresc bytea,
        utworzyl_id uuid,
        utworzono_o timestamp with time zone NOT NULL,
        zakonczono_o timestamp with time zone,
        wygasa_o timestamp with time zone,
        CONSTRAINT pk_zlecenia_raportu_zgodnosci PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261230012207_RaportZgodnosci') THEN
    CREATE INDEX ix_zlecenia_raportu_zgodnosci_status ON zlecenia_raportu_zgodnosci (tenant_id, status, utworzono_o);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261230012207_RaportZgodnosci') THEN
    CREATE INDEX ix_zlecenia_raportu_zgodnosci_wygasa ON zlecenia_raportu_zgodnosci (wygasa_o);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261230012207_RaportZgodnosci') THEN
    ALTER TABLE zlecenia_raportu_zgodnosci ENABLE ROW LEVEL SECURITY;
    ALTER TABLE zlecenia_raportu_zgodnosci FORCE ROW LEVEL SECURITY;
    CREATE POLICY tenant_isolation ON zlecenia_raportu_zgodnosci
        USING (tenant_id = NULLIF(current_setting('app.current_tenant', true), '')::uuid)
        WITH CHECK (tenant_id = NULLIF(current_setting('app.current_tenant', true), '')::uuid);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261230012207_RaportZgodnosci') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON zlecenia_raportu_zgodnosci TO mojekpir_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261230012207_RaportZgodnosci') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261230012207_RaportZgodnosci', '10.0.16');
    END IF;
END $EF$;
COMMIT;

