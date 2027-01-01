using MojeKpir.Testing.Postgres;
using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>
/// Przegląd katalogu PostgreSQL po wszystkich migracjach (O-14a-3): RLS, polityki, prawa roli aplikacji, tabele niezmienne i izolacja firm surowym SQL
/// dla każdej tabeli. Nowa tabela przechodzi bez zmian w testach, jeśli migracja użyła <c>TenantRls.Enable</c>; każde odstępstwo wymaga wpisu z uzasadnieniem.
/// </summary>
public sealed class KatalogBazyTests(PgFixture pg) : IClassFixture<PgFixture>
{
    private const string Tenant = "(NULLIF(current_setting('app.current_tenant'::text, true), ''::text))::uuid";
    private const string PolitykaStandardowa = $"tenant_isolation|ALL|(tenant_id = {Tenant})|(tenant_id = {Tenant})";

    /// <summary>Tabele z <c>tenant_id</c> bez RLS.</summary>
    private static readonly Dictionary<string, string> BezRls = new(StringComparer.Ordinal)
    {
        ["outbox_messages"] = "kolejka systemowa (ADR-015): proces wysyłki czyta zdarzenia wszystkich firm, tenant_id to metadana; treść nie wychodzi przez API firmy",
    };

    /// <summary>Tabele z RLS o własnych politykach — treść polityk opisana w migracji, zachowanie sprawdza test SQL poniżej oraz wskazana klasa.</summary>
    private static readonly Dictionary<string, string> WlasnePolityki = new(StringComparer.Ordinal)
    {
        ["audit_entries"] = "wpisy bez firmy widoczne wyłącznie bez kontekstu firmy (zdarzenia konta i instancji)",
        ["audit_chain_heads"] = "głowa łańcucha audytu bez firmy (zerowy uuid) dostępna wyłącznie bez kontekstu firmy",
        ["encryption_keys"] = "klucz systemowy (tenant_id NULL, owinięty KEK) czytają wszystkie konteksty; zapis tylko bez kontekstu firmy",
        ["czlonkostwa"] = "użytkownik czyta własne członkostwa bez kontekstu firmy („moje firmy”); RowLevelSecurityTests",
        ["biuro_powiazania"] = "widzą obie strony: firma i biuro; BiuroRlsTests",
        ["biuro_dostepy"] = "firma czyta, zapisuje tylko biuro; BiuroRlsTests",
        ["biura"] = "zasób biura, nie firmy; BiuroRlsTests",
        ["biuro_czlonkowie"] = "zasób biura, nie firmy; BiuroRlsTests",
        ["biuro_grupy"] = "zasób biura, nie firmy; BiuroRlsTests",
        ["biuro_zaproszenia"] = "zasób biura, nie firmy; BiuroRlsTests",
    };

    /// <summary>Tabele bez <c>tenant_id</c> i bez RLS (poza harmonogramem <c>qrtz_*</c>, który nie trzyma danych firm).</summary>
    private static readonly Dictionary<string, string> Globalne = new(StringComparer.Ordinal)
    {
        ["__EFMigrationsHistory"] = "historia migracji; rola aplikacji nie ma do niej żadnych praw",
        ["data_protection_keys"] = "klucze instancji",
        ["identity_signing_keys"] = "klucze instancji",
        ["identity_users"] = "konta są wspólne dla instancji, użytkownik może należeć do wielu firm",
        ["identity_user_claims"] = "j.w.",
        ["identity_user_logins"] = "j.w.",
        ["identity_user_tokens"] = "j.w.",
        ["mfa_konfiguracje"] = "drugi składnik konta, sekret zaszyfrowany kluczem systemowym",
        ["refresh_tokens"] = "sesje konta (same skróty tokenów), sprawdzane przed wyborem firmy",
        ["sesje_uzytkownikow"] = "j.w.",
        ["tenants"] = "rejestr firm czytany przed ustawieniem kontekstu; tylko nazwa i status, dostęp przez członkostwo w aplikacji",
        ["tlumaczenia_jezyk_uzytkownika"] = "ustawienie konta, nie firmy",
        ["wyglad_uzytkownika"] = "ustawienie konta, nie firmy (ADR-118); zapytania filtrują po użytkowniku sesji",
        ["inbox_consumed"] = "znaczniki przetworzonych zdarzeń (same identyfikatory)",
        ["kursy_walut"] = "publiczne kursy NBP",
        ["kursy_walut_pokrycie"] = "j.w.",
        ["reguly_wartosci"] = "publiczne reguły podatkowe, aplikacja tylko czyta",
        ["weryfikacje_cache"] = "publiczny wykaz VAT/VIES, klucz to skrót numeru",
        ["weryfikacje_liczniki"] = "dzienne limity zapytań do usług publicznych",
    };

    /// <summary>Tabele, których wierszy aplikacja nie może zmienić ani usunąć: brak prawa albo trigger przed UPDATE i DELETE.</summary>
    private static readonly string[] Niezmienne =
    [
        "audit_entries", "audyt_archiwalny", "data_protection_keys", "dokumenty_zakupu", "faktury", "faktury_cykliczne_wystawienia", "firma_ustawienia", "identity_signing_keys",
        "kpir_spisy", "kpir_ujecia_kasowe", "kpir_wpisy", "kpir_wpisy_wersje", "ksef_offline", "ksef_pliki", "ksef_sprzedaz", "ksef_wysylki", "ksef_zakupy", "ksef_zakupy_pliki", "kursy_walut",
        "kursy_walut_pokrycie", "paczki_pliki", "paczki_pozycje", "paczki_przelewow", "pisma_windykacyjne", "pit_zaliczki", "platnosci", "pliki_jpk", "reguly_wartosci",
        "rodo_anonimizacje", "roznice_kursowe", "ryczalt_wpisy", "ryczalt_zatwierdzone", "vat_rozliczenia", "vat_ue_informacje", "vat_zapisy",
        "weryfikacje_kontrahentow", "wydruki_ustawienia", "zus_skladki",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Tabela(string Nazwa, bool MaTenanta, bool Rls);

    private static async Task<NpgsqlConnection> OtworzAsync(string connectionString, Guid? tenant = null)
    {
        var polaczenie = new NpgsqlConnection(connectionString);
        await polaczenie.OpenAsync(Ct);
        await SyntetyczneWiersze.WykonajAsync(
            polaczenie, $"SELECT set_config('app.current_tenant', '{tenant}', false), set_config('app.current_user', '', false), set_config('app.current_biura', '', false)", Ct);
        return polaczenie;
    }

    private static async Task<List<T>> ListaAsync<T>(NpgsqlConnection polaczenie, string sql, Func<NpgsqlDataReader, T> mapuj)
    {
        await using var command = new NpgsqlCommand(sql, polaczenie);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var wynik = new List<T>();
        while (await reader.ReadAsync(Ct))
        {
            wynik.Add(mapuj(reader));
        }

        return wynik;
    }

    private static Task<List<Tabela>> TabeleAsync(NpgsqlConnection polaczenie) => ListaAsync(polaczenie, """
        SELECT c.relname, EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped), c.relrowsecurity AND c.relforcerowsecurity
        FROM pg_class c WHERE c.relkind IN ('r', 'p') AND c.relnamespace = 'public'::regnamespace AND c.relname NOT LIKE 'qrtz\_%' ORDER BY 1
        """, r => new Tabela(r.GetString(0), r.GetBoolean(1), r.GetBoolean(2)));

    [Fact]
    public async Task Kazda_tabela_ma_wymuszone_RLS_ze_standardowa_polityka_albo_jawny_wyjatek()
    {
        await using var db = await OtworzAsync(pg.OwnerConnectionString);
        var tabele = await TabeleAsync(db);
        var polityki = (await ListaAsync(
                db,
                "SELECT tablename::text, policyname || '|' || cmd || '|' || coalesce(qual, '') || '|' || coalesce(with_check, '') FROM pg_policies WHERE schemaname = 'public'",
                r => (Tabela: r.GetString(0), Polityka: r.GetString(1))))
            .ToLookup(p => p.Tabela, p => p.Polityka);

        tabele.Count.ShouldBeGreaterThan(100);
        foreach (var t in tabele)
        {
            if (BezRls.ContainsKey(t.Nazwa) || Globalne.ContainsKey(t.Nazwa))
            {
                t.Rls.ShouldBeFalse($"{t.Nazwa} ma RLS — usuń z listy wyjątków");
                t.MaTenanta.ShouldBe(BezRls.ContainsKey(t.Nazwa), $"{t.Nazwa} jest na złej liście");
                continue;
            }

            t.Rls.ShouldBeTrue($"{t.Nazwa}: brak włączonego i wymuszonego RLS (TenantRls.Enable albo wyjątek z uzasadnieniem)");
            if (!WlasnePolityki.ContainsKey(t.Nazwa))
            {
                polityki[t.Nazwa].ShouldBe([PolitykaStandardowa], $"{t.Nazwa}: polityka inna niż w TenantRls.Enable");
            }
        }

        BezRls.Keys.Concat(Globalne.Keys).Concat(WlasnePolityki.Keys).Except(tabele.Select(t => t.Nazwa)).ShouldBeEmpty("wyjątek wskazuje nieistniejącą tabelę");
    }

    [Fact]
    public async Task Rola_aplikacji_nie_jest_wlascicielem_i_nie_omija_RLS_ani_nie_ma_zbednych_praw()
    {
        await using var db = await OtworzAsync(pg.OwnerConnectionString);

        (await ListaAsync(db, """
            SELECT rolname::text FROM pg_roles r WHERE rolname = 'mojekpir_app'
              AND NOT (rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication)
              AND NOT EXISTS (SELECT 1 FROM pg_auth_members m WHERE m.member = r.oid)
            """, r => r.GetString(0))).ShouldBe(["mojekpir_app"], "rola aplikacji ma uprawnienia administracyjne albo należy do innej roli");

        (await ListaAsync(db, "SELECT relname::text FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relowner = 'mojekpir_app'::regrole", r => r.GetString(0)))
            .ShouldBeEmpty("rola aplikacji jest właścicielem obiektu");

        (await ListaAsync(db, "SELECT nspname::text FROM pg_namespace WHERE nspname NOT LIKE 'pg\\_temp%' AND has_schema_privilege('mojekpir_app', oid, 'CREATE')", r => r.GetString(0)))
            .ShouldBeEmpty("rola aplikacji może tworzyć obiekty w schemacie");

        (await ListaAsync(db, """
            SELECT c.relname || ' ' || p FROM pg_class c, unnest(ARRAY['TRUNCATE', 'TRIGGER', 'REFERENCES']) p
            WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p') AND has_table_privilege('mojekpir_app', c.oid, p)
            UNION ALL
            SELECT c.relname || ' PUBLIC ' || a.privilege_type FROM pg_class c, aclexplode(c.relacl) a WHERE c.relnamespace = 'public'::regnamespace AND a.grantee = 0 AND c.relkind IN ('r', 'p')
            UNION ALL
            SELECT '__EFMigrationsHistory' WHERE has_table_privilege('mojekpir_app', '"__EFMigrationsHistory"', 'SELECT, INSERT, UPDATE, DELETE')
            UNION ALL
            SELECT 'reguly_wartosci' WHERE has_table_privilege('mojekpir_app', 'reguly_wartosci', 'INSERT, UPDATE, DELETE')
            """, r => r.GetString(0))).ShouldBeEmpty("zbędne prawa do tabel");

        // Widok bez security_invoker i funkcja SECURITY DEFINER działają z prawami właściciela, więc każdy taki obiekt musi być świadomą decyzją.
        (await ListaAsync(db, "SELECT relname::text FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind IN ('v', 'm', 'f')", r => r.GetString(0)))
            .ShouldBeEmpty("widok omija RLS, jeśli nie ma security_invoker — dopisz sprawdzenie");
        (await ListaAsync(db, """
            SELECT p.proname::text || ' ' || (p.proconfig::text LIKE '%search_path=%') || ' ' || EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) a WHERE a.grantee = 0)
            FROM pg_proc p WHERE p.pronamespace = 'public'::regnamespace AND p.prosecdef
            """, r => r.GetString(0))).ShouldBe(["purge_tenant true false"], "funkcja SECURITY DEFINER bez wpisu, bez stałego search_path albo dostępna dla PUBLIC");
    }

    [Fact]
    public async Task Tabele_niezmienne_nie_maja_prawa_zmiany_albo_maja_trigger()
    {
        await using var db = await OtworzAsync(pg.OwnerConnectionString);

        // tgtype: 1 = wierszowy, 2 = BEFORE, 8 = DELETE, 16 = UPDATE.
        var chronione = await ListaAsync(db, """
            SELECT c.relname::text FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p')
              AND NOT EXISTS (SELECT 1 FROM (VALUES ('UPDATE', 16), ('DELETE', 8)) v(prawo, bit)
                WHERE (has_table_privilege('mojekpir_app', c.oid, v.prawo) OR (v.prawo = 'UPDATE' AND has_any_column_privilege('mojekpir_app', c.oid, 'UPDATE')))
                  AND NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid = c.oid AND NOT t.tgisinternal AND t.tgenabled IN ('O', 'A') AND t.tgtype & 3 = 3 AND t.tgtype & v.bit <> 0))
            """, r => r.GetString(0));

        Niezmienne.Except(chronione).ShouldBeEmpty("tabela niezmienna, którą aplikacja może zmienić");
        var zTriggerem = await ListaAsync(db, """
            SELECT DISTINCT c.relname::text FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid
            WHERE NOT t.tgisinternal AND c.relnamespace = 'public'::regnamespace AND t.tgtype & 3 = 3 AND t.tgtype & 8 <> 0 AND t.tgtype & 16 <> 0
            """, r => r.GetString(0));
        zTriggerem.Intersect(chronione).Except(Niezmienne).Except(CzesciowoChronione).ShouldBeEmpty("tabela z triggerem ochronnym spoza listy — dopisz do Niezmienne");
    }

    /// <summary>Trigger pilnuje wybranych pól lub stanów, ale wiersze z założenia się zmieniają.</summary>
    private static readonly string[] CzesciowoChronione = ["dopasowania_transakcji", "ksef_komunikaty", "ksef_wyjasnienia", "pojazdy_przejazdy"];

    /// <summary>
    /// Izolacja surowym SQL dla każdej tabeli: jako rola aplikacji w kontekście firmy A nie widać, nie zmienia się, nie usuwa i nie dopisuje wierszy firmy B,
    /// a bez kontekstu nie widać niczego. Wiersze powstają z katalogu bazy, więc test obejmuje też tabele dodane później.
    /// </summary>
    [Fact]
    public async Task Firma_A_nie_dotyka_wierszy_firmy_B_w_zadnej_tabeli()
    {
        var (a, b) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await using var wlasna = new BazaRobocza();
        await wlasna.InitializeAsync();
        await using var owner = await OtworzAsync(wlasna.OwnerConnectionString);
        await SyntetyczneWiersze.PrzygotujAsync(owner, Ct);
        var tabele = (await TabeleAsync(owner)).Where(t => t.Rls).ToList();
        foreach (var t in tabele)
        {
            // Triggery biznesowe wyłączone, żeby odmowa pochodziła wyłącznie z RLS lub braku prawa.
            await SyntetyczneWiersze.WykonajAsync(owner, $"ALTER TABLE \"{t.Nazwa}\" DISABLE TRIGGER USER; ALTER TABLE \"{t.Nazwa}\" NO FORCE ROW LEVEL SECURITY", Ct);
            foreach (var (firma, ziarno) in new[] { (a, 1), (b, 2) })
            {
                await SyntetyczneWiersze.WykonajAsync(owner, await SyntetyczneWiersze.InsertAsync(owner, t.Nazwa, Firma(t, firma), ziarno, Ct), Ct);
            }

            await SyntetyczneWiersze.WykonajAsync(owner, $"ALTER TABLE \"{t.Nazwa}\" FORCE ROW LEVEL SECURITY", Ct);
        }

        var bledy = new List<string>();
        await using var jakoA = await OtworzAsync(wlasna.AppConnectionString, a);
        await using var bezFirmy = await OtworzAsync(wlasna.AppConnectionString);
        foreach (var t in tabele)
        {
            var n = $"\"{t.Nazwa}\"";
            Sprawdz(t.Nazwa + ": odczyt bez kontekstu", await LiczAsync(bezFirmy, $"SELECT count(*) FROM {n}") == 0);
            if (!t.MaTenanta)
            {
                Sprawdz(t.Nazwa + ": odczyt przez firmę", await LiczAsync(jakoA, $"SELECT count(*) FROM {n}") == 0);
                continue;
            }

            Sprawdz(t.Nazwa + ": odczyt własnych", await LiczAsync(jakoA, $"SELECT count(*) FROM {n}") == 1);
            Sprawdz(t.Nazwa + ": odczyt cudzych", await LiczAsync(jakoA, $"SELECT count(*) FROM {n} WHERE tenant_id = '{b}'") == 0);
            var kolumna = (await ListaAsync(owner, $"""
                SELECT attname::text FROM pg_attribute WHERE attrelid = 'public.{n}'::regclass AND attnum > 0 AND NOT attisdropped AND attgenerated = ''
                  AND has_column_privilege('mojekpir_app', attrelid, attnum, 'UPDATE') ORDER BY attnum LIMIT 1
                """, r => r.GetString(0))).FirstOrDefault();
            if (kolumna is not null)
            {
                Sprawdz(t.Nazwa + ": zmiana cudzych", await ProbaAsync(jakoA, $"UPDATE {n} SET \"{kolumna}\" = \"{kolumna}\" WHERE tenant_id = '{b}'") is 0 or null);
                Sprawdz(t.Nazwa + ": przeniesienie do cudzej firmy", await ProbaAsync(jakoA, $"UPDATE {n} SET tenant_id = '{b}' WHERE tenant_id = '{a}'") is 0 or null);
            }

            Sprawdz(t.Nazwa + ": usunięcie cudzych", await ProbaAsync(jakoA, $"DELETE FROM {n} WHERE tenant_id = '{b}'") is 0 or null);
            var obcy = await SyntetyczneWiersze.InsertAsync(owner, t.Nazwa, Firma(t, b), 3, Ct);
            Sprawdz(t.Nazwa + ": dopisanie do cudzej firmy", await ProbaAsync(jakoA, obcy) is null);
            Sprawdz(t.Nazwa + ": dopisanie bez kontekstu", await ProbaAsync(bezFirmy, obcy) is null);
        }

        tabele.Count.ShouldBeGreaterThan(100);
        bledy.ShouldBeEmpty();

        void Sprawdz(string opis, bool ok)
        {
            if (!ok)
            {
                bledy.Add(opis);
            }
        }
    }

    private static Dictionary<string, string> Firma(Tabela t, Guid firma) => t.MaTenanta ? new() { ["tenant_id"] = $"'{firma}'" } : [];

    private static async Task<long> LiczAsync(NpgsqlConnection polaczenie, string sql)
    {
        await using var command = new NpgsqlCommand(sql, polaczenie);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>Liczba zmienionych wierszy albo <c>null</c>, gdy baza odmówiła (42501: RLS lub brak prawa). Inny błąd przerywa test.</summary>
    private static async Task<int?> ProbaAsync(NpgsqlConnection polaczenie, string sql)
    {
        await using var tx = await polaczenie.BeginTransactionAsync(Ct);
        try
        {
            return await SyntetyczneWiersze.WykonajAsync(polaczenie, sql, Ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            return null;
        }
    }

    private sealed class BazaRobocza : PostgresFixture, IAsyncDisposable;
}
