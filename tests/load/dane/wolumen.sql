-- Dane wolumenowe do pomiarów (etap 14b, ADR-106): powiela firmę demo na lokalnej bazie testowej. NIGDY na bazie z prawdziwymi danymi — wyłącza wyzwalacze i klucze obce.
-- Deterministyczne: identyfikatory kopii powstają z md5, więc dwa uruchomienia na tej samej bazie dają te same wiersze (drugie nic nie zmienia).
-- Użycie: psql -v kopie=300 -v firmy=20 -v kopie_firm=30 -f tests/load/dane/wolumen.sql <baza>
--   kopie      ile razy powielić dokumenty firmy demo (profil JDG)
--   firmy      ile dołożyć obcych firm (profil biura i sprawdzenie, że izolacja nie spowalnia)
--   kopie_firm ile kopii dokumentów w każdej obcej firmie
\set ON_ERROR_STOP on
\timing off
BEGIN;
SET LOCAL session_replication_role = replica;

CREATE TEMP TABLE wol_tabele(nazwa text PRIMARY KEY) ON COMMIT DROP;
INSERT INTO wol_tabele VALUES
  ('kontrahenci'), ('pozycje_katalogu'), ('faktury'), ('dokumenty_zakupu'), ('kpir_wpisy'), ('kpir_autoksiegowanie'), ('vat_zapisy'), ('rozrachunki'), ('platnosci'),
  ('platnosci_alokacje'), ('audit_entries'), ('outbox_messages');

-- Identyfikatory powielanych wierszy: kolumna uuid, której wartość jest na tej liście, dostaje identyfikator tej samej kopii (powiązania zostają spójne).
CREATE TEMP TABLE wol_id(id uuid PRIMARY KEY) ON COMMIT DROP;
CREATE TEMP TABLE wol_demo ON COMMIT DROP AS
  SELECT tenant_id AS id FROM faktury GROUP BY tenant_id ORDER BY count(*) DESC LIMIT 1;

DO $$
DECLARE t text;
BEGIN
  IF (SELECT count(*) FROM wol_demo) = 0 THEN RAISE EXCEPTION 'Brak firmy demo — uruchom najpierw seed-demo.'; END IF;
  FOR t IN SELECT nazwa FROM wol_tabele WHERE nazwa <> 'platnosci_alokacje' LOOP
    EXECUTE format('INSERT INTO wol_id SELECT id FROM %I WHERE tenant_id = (SELECT id FROM wol_demo) ON CONFLICT DO NOTHING', t);
  END LOOP;
END $$;

CREATE FUNCTION pg_temp.wol_uuid(klucz text) RETURNS uuid LANGUAGE sql IMMUTABLE AS $$ SELECT md5(klucz)::uuid $$;

-- Powiela każdą tabelę: p_firma = NULL oznacza firmę demo. Wartości tekstowe pod indeksem unikalnym dostają przyrostek kopii, daty cofają się o pełne lata.
CREATE FUNCTION pg_temp.wol_powiel(p_firma uuid, p_od int, p_do int) RETURNS void LANGUAGE plpgsql AS $$
DECLARE
  t text; kolumny text; wartosci text;
BEGIN
  FOR t IN SELECT nazwa FROM wol_tabele LOOP
    SELECT string_agg(quote_ident(column_name), ', ' ORDER BY ordinal_position),
           string_agg(CASE
             WHEN column_name = 'tenant_id' THEN 'coalesce($1, s.tenant_id)'
             WHEN data_type = 'uuid' THEN format('CASE WHEN s.%1$I IN (SELECT id FROM wol_id) THEN pg_temp.wol_uuid(s.%1$I::text || $1 || k.k) ELSE s.%1$I END', column_name)
             WHEN column_name IN ('numer', 'numer_normalny', 'numer_obcy') THEN format('s.%I || ''/K'' || k.k', column_name)
             WHEN column_name = 'identyfikator' THEN format('s.%I || ''-'' || k.k', column_name)
             WHEN column_name = 'nazwa' THEN format('s.%I || '' '' || k.k', column_name)
             WHEN column_name = 'kod' AND t = 'pozycje_katalogu' THEN format('s.%I || ''-'' || k.k', column_name)
             WHEN column_name = 'numer_ksef' THEN 'NULL'
             WHEN column_name IN ('lp', 'lp_miesiac') THEN format('s.%I + k.k * 100000', column_name)
             WHEN column_name = 'rok' THEN 's.rok - k.k % 3'
             WHEN column_name = 'seq' THEN 's.seq + k.k * 1000000'
             WHEN data_type = 'date' THEN format('(s.%I - make_interval(years => k.k %% 3))::date', column_name)
             ELSE 's.' || quote_ident(column_name) END, ', ' ORDER BY ordinal_position)
      INTO kolumny, wartosci
      FROM information_schema.columns WHERE table_schema = 'public' AND table_name = t AND is_generated = 'NEVER';
    EXECUTE format('INSERT INTO %1$I (%2$s) SELECT %3$s FROM %1$I s CROSS JOIN generate_series($2, $3) AS k(k) WHERE s.tenant_id = (SELECT id FROM wol_demo) AND %4$s ON CONFLICT DO NOTHING',
      t, kolumny, replace(wartosci, '|| $1 ||', '|| coalesce($1::text, '''') || ''/'' ||'),
      CASE WHEN t = 'platnosci_alokacje' THEN 's.platnosc_id IN (SELECT id FROM wol_id)' ELSE 's.id IN (SELECT id FROM wol_id)' END) USING p_firma, p_od, p_do;
  END LOOP;
END $$;

SELECT pg_temp.wol_powiel(pg_temp.wol_uuid('firma/' || f), 1, :kopie_firm) FROM generate_series(1, :firmy) AS f;
SELECT pg_temp.wol_powiel(NULL, 1, :kopie);
COMMIT;

VACUUM ANALYZE;
SELECT relname AS tabela, n_live_tup AS wierszy, pg_size_pretty(pg_total_relation_size(relid)) AS rozmiar FROM pg_stat_user_tables WHERE n_live_tup > 1000 ORDER BY 2 DESC;
