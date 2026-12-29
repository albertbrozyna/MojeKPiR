START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    DROP INDEX ix_outbox_messages_pending;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    CREATE INDEX ix_vat_zapisy_oczekujace ON vat_zapisy (tenant_id, data_vat) WHERE status = 'Oczekujacy';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    CREATE INDEX ix_outbox_messages_pending ON outbox_messages (occurred_at) WHERE processed_at IS NULL AND dead_lettered_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    CREATE INDEX ix_outbox_messages_processed ON outbox_messages (processed_at) WHERE processed_at IS NOT NULL AND dead_lettered_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    CREATE INDEX ix_kpir_autoksiegowanie_ostatnie ON kpir_autoksiegowanie (tenant_id, zmieniono_o DESC, id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
        GRANT DELETE ON outbox_messages, inbox_consumed TO mojekpir_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "migration_id" = '20261229152134_IndeksyIRetencjaOutboxa') THEN
    INSERT INTO "__EFMigrationsHistory" (migration_id, product_version)
    VALUES ('20261229152134_IndeksyIRetencjaOutboxa', '10.0.16');
    END IF;
END $EF$;
COMMIT;

