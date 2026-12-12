namespace MojeKpir.Infrastructure.Biuro;

/// <summary>
/// SQL RLS dla modułu Biuro (ADR-063). Dostęp opiera się WYŁĄCZNIE na zmiennych sesji ustawianych przez serwer po otwarciu połączenia
/// (<c>app.current_user</c>, <c>app.biuro_nowe</c> (lokalna dla transakcji; id właśnie tworzonego biura), <c>app.current_tenant</c>, <c>app.current_biura</c> = biura z aktywnym członkostwem użytkownika, <c>app.biuro_zaproszenie_hash</c>),
/// nigdy na parametrach żądania. Tabele <c>biuro_powiazania</c> i <c>biuro_dostepy</c> mają <c>tenant_id</c>, ale widzą je DWIE strony (firma klienta ALBO biuro).
/// </summary>
public static class BiuroRls
{
    public const string Up = """
        CREATE OR REPLACE FUNCTION app_user() RETURNS uuid LANGUAGE sql STABLE AS
            $$ SELECT NULLIF(current_setting('app.current_user', true), '')::uuid $$;
        CREATE OR REPLACE FUNCTION app_tenant() RETURNS uuid LANGUAGE sql STABLE AS
            $$ SELECT NULLIF(current_setting('app.current_tenant', true), '')::uuid $$;
        CREATE OR REPLACE FUNCTION app_biura() RETURNS uuid[] LANGUAGE sql STABLE AS
            $$ SELECT COALESCE(string_to_array(NULLIF(current_setting('app.current_biura', true), ''), ',')::uuid[], '{}'::uuid[]) $$;
        CREATE OR REPLACE FUNCTION app_biuro_zaproszenie_hash() RETURNS text LANGUAGE sql STABLE AS
            $$ SELECT NULLIF(current_setting('app.biuro_zaproszenie_hash', true), '') $$;
        CREATE OR REPLACE FUNCTION app_biuro_nowe() RETURNS uuid LANGUAGE sql STABLE AS
            $$ SELECT NULLIF(current_setting('app.biuro_nowe', true), '')::uuid $$;

        ALTER TABLE biura ENABLE ROW LEVEL SECURITY;
        ALTER TABLE biura FORCE ROW LEVEL SECURITY;
        CREATE POLICY biura_select ON biura FOR SELECT
            USING (id = ANY(app_biura()) OR (id = app_biuro_nowe() AND utworzono_przez = app_user()));
        CREATE POLICY biura_insert ON biura FOR INSERT WITH CHECK (utworzono_przez = app_user());
        CREATE POLICY biura_update ON biura FOR UPDATE USING (id = ANY(app_biura())) WITH CHECK (id = ANY(app_biura()));

        ALTER TABLE biuro_czlonkowie ENABLE ROW LEVEL SECURITY;
        ALTER TABLE biuro_czlonkowie FORCE ROW LEVEL SECURITY;
        CREATE POLICY czlonkowie_select ON biuro_czlonkowie FOR SELECT
            USING (user_id = app_user() OR biuro_id = ANY(app_biura()));
        CREATE POLICY czlonkowie_insert ON biuro_czlonkowie FOR INSERT WITH CHECK (
            user_id = app_user() AND (
                (biuro_id = app_biuro_nowe() AND EXISTS (SELECT 1 FROM biura b WHERE b.id = biuro_czlonkowie.biuro_id AND b.utworzono_przez = app_user()))
                OR EXISTS (SELECT 1 FROM biuro_zaproszenia z WHERE z.biuro_id = biuro_czlonkowie.biuro_id AND z.token_hash = app_biuro_zaproszenie_hash()
                           AND z.status IN ('Oczekujace', 'Zaakceptowane'))));
        CREATE POLICY czlonkowie_update ON biuro_czlonkowie FOR UPDATE USING (biuro_id = ANY(app_biura())) WITH CHECK (biuro_id = ANY(app_biura()));
        CREATE POLICY czlonkowie_delete ON biuro_czlonkowie FOR DELETE USING (biuro_id = ANY(app_biura()));

        ALTER TABLE biuro_grupy ENABLE ROW LEVEL SECURITY;
        ALTER TABLE biuro_grupy FORCE ROW LEVEL SECURITY;
        CREATE POLICY grupy_isolation ON biuro_grupy USING (biuro_id = ANY(app_biura())) WITH CHECK (biuro_id = ANY(app_biura()));

        ALTER TABLE biuro_zaproszenia ENABLE ROW LEVEL SECURITY;
        ALTER TABLE biuro_zaproszenia FORCE ROW LEVEL SECURITY;
        CREATE POLICY zaproszenia_select ON biuro_zaproszenia FOR SELECT
            USING (biuro_id = ANY(app_biura()) OR token_hash = app_biuro_zaproszenie_hash());
        CREATE POLICY zaproszenia_insert ON biuro_zaproszenia FOR INSERT WITH CHECK (biuro_id = ANY(app_biura()));
        CREATE POLICY zaproszenia_update ON biuro_zaproszenia FOR UPDATE
            USING (biuro_id = ANY(app_biura()) OR token_hash = app_biuro_zaproszenie_hash())
            WITH CHECK (biuro_id = ANY(app_biura()) OR token_hash = app_biuro_zaproszenie_hash());

        ALTER TABLE biuro_powiazania ENABLE ROW LEVEL SECURITY;
        ALTER TABLE biuro_powiazania FORCE ROW LEVEL SECURITY;
        CREATE POLICY powiazania_select ON biuro_powiazania FOR SELECT
            USING (tenant_id = app_tenant() OR biuro_id = ANY(app_biura()));
        CREATE POLICY powiazania_insert ON biuro_powiazania FOR INSERT WITH CHECK (
            (tenant_id = app_tenant() AND zainicjowal_strona = 'Klient') OR (biuro_id = ANY(app_biura()) AND zainicjowal_strona = 'Biuro'));
        CREATE POLICY powiazania_update ON biuro_powiazania FOR UPDATE
            USING (tenant_id = app_tenant() OR biuro_id = ANY(app_biura()))
            WITH CHECK (tenant_id = app_tenant() OR biuro_id = ANY(app_biura()));

        ALTER TABLE biuro_dostepy ENABLE ROW LEVEL SECURITY;
        ALTER TABLE biuro_dostepy FORCE ROW LEVEL SECURITY;
        CREATE POLICY dostepy_select ON biuro_dostepy FOR SELECT USING (tenant_id = app_tenant() OR biuro_id = ANY(app_biura()));
        CREATE POLICY dostepy_write ON biuro_dostepy FOR INSERT WITH CHECK (biuro_id = ANY(app_biura()));
        CREATE POLICY dostepy_update ON biuro_dostepy FOR UPDATE USING (biuro_id = ANY(app_biura())) WITH CHECK (biuro_id = ANY(app_biura()));
        CREATE POLICY dostepy_delete ON biuro_dostepy FOR DELETE USING (biuro_id = ANY(app_biura()));

        CREATE OR REPLACE FUNCTION biuro_powiazania_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
        DECLARE
            in_tenant boolean := app_tenant() IS NOT NULL AND app_tenant() = NEW.tenant_id;
            is_operator boolean := NEW.biuro_id = ANY(app_biura());
        BEGIN
            IF TG_OP = 'INSERT' THEN
                IF (NEW.zgoda_klienta_o IS NOT NULL OR NEW.dozwolone_role <> '[]'::jsonb) AND (NOT in_tenant OR is_operator) THEN
                    RAISE EXCEPTION 'Zgodę klienta i sufit ról ustawia wyłącznie właściciel firmy w kontekście firmy.' USING ERRCODE = 'insufficient_privilege';
                END IF;
                IF NEW.zgoda_biura_o IS NOT NULL AND (in_tenant OR NOT is_operator) THEN
                    RAISE EXCEPTION 'Zgodę biura ustawia wyłącznie operator biura poza kontekstem firmy.' USING ERRCODE = 'insufficient_privilege';
                END IF;
            ELSE
                IF (NEW.zgoda_klienta_o IS DISTINCT FROM OLD.zgoda_klienta_o OR NEW.dozwolone_role IS DISTINCT FROM OLD.dozwolone_role)
                   AND (NOT in_tenant OR is_operator) THEN
                    RAISE EXCEPTION 'Zgodę klienta i sufit ról zmienia wyłącznie właściciel firmy w kontekście firmy.' USING ERRCODE = 'insufficient_privilege';
                END IF;
                IF NEW.zgoda_biura_o IS DISTINCT FROM OLD.zgoda_biura_o AND (in_tenant OR NOT is_operator) THEN
                    RAISE EXCEPTION 'Zgodę biura zmienia wyłącznie operator biura poza kontekstem firmy.' USING ERRCODE = 'insufficient_privilege';
                END IF;
                IF NEW.tenant_id <> OLD.tenant_id OR NEW.biuro_id <> OLD.biuro_id THEN
                    RAISE EXCEPTION 'Tożsamość powiązania jest niezmienna.' USING ERRCODE = 'insufficient_privilege';
                END IF;
                IF OLD.status = 'Odwolane' AND NEW.status <> 'Odwolane' THEN
                    RAISE EXCEPTION 'Odwołanego powiązania nie można wskrzesić (utwórz nowe).' USING ERRCODE = 'insufficient_privilege';
                END IF;
            END IF;
            IF NEW.status = 'Aktywne' AND (NEW.zgoda_klienta_o IS NULL OR NEW.zgoda_biura_o IS NULL OR NEW.odwolano_o IS NOT NULL) THEN
                RAISE EXCEPTION 'Powiązanie jest aktywne wyłącznie po zgodzie obu stron i bez odwołania.' USING ERRCODE = 'insufficient_privilege';
            END IF;
            RETURN NEW;
        END;
        $fn$;
        CREATE TRIGGER biuro_powiazania_guard BEFORE INSERT OR UPDATE ON biuro_powiazania
            FOR EACH ROW EXECUTE FUNCTION biuro_powiazania_guard();

        DO $$ BEGIN
          IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
            GRANT SELECT, INSERT, UPDATE ON biura, biuro_powiazania TO mojekpir_app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON biuro_czlonkowie, biuro_grupy, biuro_zaproszenia, biuro_dostepy TO mojekpir_app;
          END IF;
        END $$;
        """;

    public const string Down = """
        DROP TRIGGER IF EXISTS biuro_powiazania_guard ON biuro_powiazania;
        DROP FUNCTION IF EXISTS biuro_powiazania_guard();
        """;
}
