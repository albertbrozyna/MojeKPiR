using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07a-1: rdzeń księgi — bufor, księgowanie z Lp, korekta treści, storno, okresy, sumy (ADR-031; wzór 2026 z danych <c>kpir.wzor</c>).</summary>
public sealed class KsiegaKpirTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Wpisy = "/api/v1/kpir/wpisy";
    private static readonly string[] KodyPkd = ["62.01.Z"];

    private static string Kwota(decimal kwota) => kwota.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static object Sprzedaz(string data, decimal kwota, string dowod = "FV 1/2026", string nip = "5261040828") => new
    {
        dataZdarzenia = data,
        zbiorczy = false,
        teksty = new Dictionary<string, string> { ["numer_dowodu"] = dowod, ["identyfikator_podatkowy"] = nip, ["opis_zdarzenia"] = "Sprzedaż usług" },
        kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = Kwota(kwota) },
    };

    private static object Koszt(string data, decimal kwota) => new
    {
        dataZdarzenia = data,
        zbiorczy = false,
        teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FZ 7/2026", ["kontrahent_nazwa"] = "Jan Kowalski", ["kontrahent_adres"] = "Kraków", ["opis_zdarzenia"] = "Usługa księgowa" },
        kwoty = new Dictionary<string, string> { ["pozostale_wydatki"] = Kwota(kwota) },
    };

    private async Task<(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Accountant, string Other, string BezFirmy)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var bezFirmy = await api.RegisterAndLoginAsync();
        return (api, tenantId, token, viewer.AccessToken, accountant.AccessToken, otherToken, bezFirmy.AccessToken);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<JsonElement> UtworzAsync(AuthApi api, string token, object dane)
    {
        using var response = await api.PostAsync(Wpisy, dane, token);
        return await JsonAsync(response, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_rola_i_obca_firma()
    {
        var (api, _, owner, viewer, accountant, other, bezFirmy) = await SetupAsync();
        var wpis = await UtworzAsync(api, owner, Sprzedaz("2026-03-05", 100m));
        var id = wpis.GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}?rok=2026", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, string.Empty, Sprzedaz("2026-03-05", 1m))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}?rok=2026", bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);

        // Podgląd: odczyt tak, zmiany nie.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}?rok=2026", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}/{id}", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/okresy?rok=2026", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/podsumowanie?okres=2026-03", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, viewer, Sprzedaz("2026-03-05", 1m))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wpisy}/{id}", viewer, Sprzedaz("2026-03-05", 1m))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wpisy}/{id}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/zaksieguj", viewer, new { ids = new[] { id } })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/{id}/storno", viewer, new { data = "2026-03-20", uzasadnienie = "Błąd" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/{id}/korekta-tresci", viewer, new { tresc = new { }, uzasadnienie = "Błąd" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/zamknij", viewer)).ShouldBe(HttpStatusCode.Forbidden);

        // Księgowy: zamyka okres, ale nie odblokowuje (tylko właściciel).
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/zamknij", accountant)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/odblokuj", accountant, new { uzasadnienie = "Korekta" })).ShouldBe(HttpStatusCode.Forbidden);

        // Obca firma nie widzi zapisu ani nie może go zmienić.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wpisy}/{id}", other, Sprzedaz("2026-03-05", 1m))).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wpisy}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/zaksieguj", other, new { ids = new[] { id } })).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync($"{Wpisy}?rok=2026", other)).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Okres zamknięty w firmie właściciela (02/2026) jest w obcej firmie nadal otwarty i obca firma zamyka własny niezależnie.
        (await api.GetJsonAsync("/api/v1/kpir/okresy?rok=2026", other))[1].GetProperty("status").GetString().ShouldBe("Otwarty");
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/odblokuj", other, new { uzasadnienie = "Korekta" })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/zamknij", other)).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync("/api/v1/kpir/okresy?rok=2026", owner))[1].GetProperty("status").GetString().ShouldBe("Zamkniety");
    }

    [Fact]
    public async Task Walidacja_wejscia_i_zgodnosci_ze_wzorem()
    {
        var (api, _, owner, _, _, _, _) = await SetupAsync();

        using (var niezgodny = await api.PostAsync(Wpisy, new
        {
            dataZdarzenia = "2026-03-05",
            zbiorczy = true,
            teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 1", ["opis_zdarzenia"] = "x", ["nie_ma"] = "y" },
            kwoty = new Dictionary<string, string> { ["przychod_razem"] = "1" },
        }, owner))
        {
            var blad = await JsonAsync(niezgodny, HttpStatusCode.BadRequest);
            blad.GetProperty("code").GetString().ShouldBe("kpir.wpis_niepoprawny");
            var pola = blad.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToList();
            pola.ShouldContain("teksty.nie_ma");
            pola.ShouldContain("teksty.numer_dowodu");
            pola.ShouldContain("kwoty.przychod_razem");
        }

        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, owner, Sprzedaz("1999-12-31", 1m))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, owner, Sprzedaz("2024-06-01", 1m))).ShouldBe(HttpStatusCode.NotFound); // brak wzoru w danych na 2024
        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, owner, Sprzedaz("2026-03-05", 1m, nip: "1234567890"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, Wpisy, owner)).ShouldBe(HttpStatusCode.BadRequest); // brak roku
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}?rok=1999", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}?rok=2026&status=Nieznany", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}?rok=2026&cursor=zly", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/podsumowanie?okres=2026-13", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/okresy?rok=1999", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/zaksieguj", owner, new { ids = new[] { Guid.CreateVersion7() }, okres = "2026-03" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/zaksieguj", owner, new { okres = "2026-3" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/zaksieguj", owner, new { ids = new[] { Guid.CreateVersion7() } })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/{Guid.CreateVersion7()}/storno", owner, new { data = "2026-03-20" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/13/zamknij", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/3/odblokuj", owner, new { uzasadnienie = "" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wpisy}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Bufor_ksiegowanie_korekta_storno_okresy_i_sumy()
    {
        var (api, tenant, owner, _, _, _, _) = await SetupAsync();
        var marzecKoszt = await UtworzAsync(api, owner, Koszt("2026-03-15", 200m));
        var marzecSprzedaz = await UtworzAsync(api, owner, Sprzedaz("2026-03-02", 1000m));
        var luty = await UtworzAsync(api, owner, Sprzedaz("2026-02-10", 500m, "FV 2/2026"));
        marzecSprzedaz.GetProperty("status").GetString().ShouldBe("Roboczy");
        marzecSprzedaz.GetProperty("kwoty").GetProperty("przychod_razem").GetString().ShouldBe("1000.00");

        // Zmiana i usunięcie w buforze.
        var doUsuniecia = await UtworzAsync(api, owner, Koszt("2026-03-20", 1m));
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wpisy}/{doUsuniecia.GetProperty("id").GetGuid()}", owner)).ShouldBe(HttpStatusCode.NoContent);
        var idKosztu = marzecKoszt.GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wpisy}/{idKosztu}", owner, Koszt("2026-03-16", 250m))).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync($"{Wpisy}?rok=2026&miesiac=3&status=Roboczy", owner)).GetProperty("items").GetArrayLength().ShouldBe(2);

        // Księgowanie miesiąca — Lp wg chronologii; potem luty wskazanym ID (Lp roczna ciągła, miesięczna od 1).
        using (var marzec = await api.PostAsync($"{Wpisy}/zaksieguj", new { okres = "2026-03" }, owner))
        {
            var wynik = (await JsonAsync(marzec, HttpStatusCode.OK)).EnumerateArray().ToList();
            wynik.Select(w => (w.GetProperty("id").GetGuid(), w.GetProperty("lp").GetInt32(), w.GetProperty("lpMiesiac").GetInt32()))
                .ShouldBe([(marzecSprzedaz.GetProperty("id").GetGuid(), 1, 1), (idKosztu, 2, 2)]);
        }

        var idLuty = luty.GetProperty("id").GetGuid();
        using (var lutyKsieguj = await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { idLuty } }, owner))
        {
            (await JsonAsync(lutyKsieguj, HttpStatusCode.OK))[0].GetProperty("lp").GetInt32().ShouldBe(3);
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/zaksieguj", owner, new { ids = new[] { idLuty } })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wpisy}/{idLuty}", owner, Sprzedaz("2026-02-10", 1m))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wpisy}/{idLuty}", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Lista: zaksięgowane wg Lp; szczegół z akcjami zależnymi od stanu.
        var lista = (await api.GetJsonAsync($"{Wpisy}?rok=2026&q=FV 2", owner)).GetProperty("items");
        lista.GetArrayLength().ShouldBe(1);
        var szczegol = await api.GetJsonAsync($"{Wpisy}/{idLuty}", owner);
        szczegol.GetProperty("data").GetProperty("lpMiesiac").GetInt32().ShouldBe(1);
        szczegol.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldBe(["koryguj-tresc", "storno"], ignoreOrder: true);

        // Korekta treści (§ 6 ust. 2 pkt 1): nowa wersja, poprzednia w historii, kwoty bez zmian.
        using (var korekta = await api.PostAsync($"{Wpisy}/{idLuty}/korekta-tresci", new
        {
            tresc = new { teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 2/02/2026", ["identyfikator_podatkowy"] = "5261040828", ["opis_zdarzenia"] = "Sprzedaż usług IT" } },
            uzasadnienie = "Błędny numer dowodu",
        }, owner))
        {
            var po = await JsonAsync(korekta, HttpStatusCode.OK);
            po.GetProperty("wersjaTresci").GetInt32().ShouldBe(2);
            po.GetProperty("teksty").GetProperty("numer_dowodu").GetString().ShouldBe("FV 2/02/2026");
            po.GetProperty("kwoty").GetProperty("przychod_sprzedaz").GetString().ShouldBe("500.00");
        }

        var wersje = await api.GetJsonAsync($"{Wpisy}/{idLuty}/wersje", owner);
        wersje.GetArrayLength().ShouldBe(1);
        wersje[0].GetProperty("teksty").GetProperty("numer_dowodu").GetString().ShouldBe("FV 2/2026");
        wersje[0].GetProperty("uzasadnienie").GetString().ShouldBe("Błędny numer dowodu");

        // Storno: nowy zaksięgowany zapis z minusem, tylko raz.
        using (var storno = await api.PostAsync($"{Wpisy}/{idLuty}/storno", new { data = "2026-03-25", uzasadnienie = "Faktura anulowana" }, owner))
        {
            var s = await JsonAsync(storno, HttpStatusCode.Created);
            (s.GetProperty("rodzaj").GetString(), s.GetProperty("lp").GetInt32(), s.GetProperty("lpMiesiac").GetInt32()).ShouldBe(("Storno", 4, 3));
            s.GetProperty("kwoty").GetProperty("przychod_razem").GetString().ShouldBe("-500.00");
            s.GetProperty("powiazanyWpisId").GetGuid().ShouldBe(idLuty);
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/{idLuty}/storno", owner, new { data = "2026-03-26", uzasadnienie = "Ponownie" })).ShouldBe(HttpStatusCode.Conflict);

        // Sumy (objaśnienie 19): marzec 1000 − 500 (storno); narastająco + luty 500.
        var suma = await api.GetJsonAsync("/api/v1/kpir/podsumowanie?okres=2026-03", owner);
        suma.GetProperty("wersjaWzoru").GetString().ShouldBe("2026");
        suma.GetProperty("liczbaZapisow").GetInt32().ShouldBe(3);
        var kolumny = suma.GetProperty("kolumny").EnumerateArray().ToDictionary(k => k.GetProperty("kod").GetString()!);
        (kolumny["przychod_razem"].GetProperty("miesiac").GetString(), kolumny["przychod_razem"].GetProperty("narastajaco").GetString()).ShouldBe(("500.00", "1000.00"));
        kolumny["wydatki_razem"].GetProperty("miesiac").GetString().ShouldBe("250.00");
        kolumny["przychod_razem"].GetProperty("kolumna").GetInt32().ShouldBe(11);

        // Okresy: zamknięcie blokuje zapisy i zmiany ustawień firmy od tego miesiąca; blokada → odblokowanie przez właściciela.
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/3/zamknij", owner)).ShouldBe(HttpStatusCode.OK);
        using (var zamkniety = await api.PostAsync(Wpisy, Sprzedaz("2026-03-30", 10m), owner))
        {
            (await JsonAsync(zamkniety, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.okres_zamkniety");
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Wpisy}/{idKosztu}/storno", owner, new { data = "2026-03-31", uzasadnienie = "Błąd" })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", kodyPkd = KodyPkd, dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        })).ShouldBe(HttpStatusCode.OK);
        using (var ustawienie = await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-03-01", wartosc = "CzynnyPodatnik" }, owner))
        {
            (await JsonAsync(ustawienie, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.ustawienie_okres_zamkniety");
        }

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/3/zablokuj", owner)).ShouldBe(HttpStatusCode.OK);
        var okresy = await api.GetJsonAsync("/api/v1/kpir/okresy?rok=2026", owner);
        okresy.GetArrayLength().ShouldBe(12);
        (okresy[2].GetProperty("status").GetString(), okresy[2].GetProperty("zaksiegowane").GetInt32()).ShouldBe(("Zablokowany", 3));
        using (var odblokuj = await api.PostAsync("/api/v1/kpir/okresy/2026/3/odblokuj", new { uzasadnienie = "Korekta po kontroli" }, owner))
        {
            (await JsonAsync(odblokuj, HttpStatusCode.OK)).GetProperty("status").GetString().ShouldBe("Otwarty");
        }

        // Zamknięcie wymaga pustego bufora.
        await UtworzAsync(api, owner, Koszt("2026-04-02", 5m));
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/4/zamknij", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Ochrona w bazie (poza domeną): zaksięgowanego zapisu nie można zmienić kwot ani usunąć nawet bezpośrednim SQL.
        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenant.ToString());
            await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        foreach (var sql in new[]
        {
            "UPDATE kpir_wpisy SET kwoty = '{\"przychod_sprzedaz\": 1}'::jsonb WHERE id = @id",
            "UPDATE kpir_wpisy SET lp = 99 WHERE id = @id",
            "DELETE FROM kpir_wpisy WHERE id = @id",
        })
        {
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("id", idLuty);
            (await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
        }

        await using (var wersja = new NpgsqlCommand("UPDATE kpir_wpisy_wersje SET uzasadnienie = 'x' WHERE wpis_id = @id", conn))
        {
            wersja.Parameters.AddWithValue("id", idLuty);
            (await Should.ThrowAsync<PostgresException>(() => wersja.ExecuteNonQueryAsync(TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501");
        }
    }

    [Fact]
    public async Task Rownolegle_ksiegowanie_daje_ciagle_Lp_bez_luk()
    {
        var (api, _, owner, _, _, _, _) = await SetupAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            ids.Add((await UtworzAsync(api, owner, Sprzedaz($"2026-05-{i + 1:D2}", 10m + i, $"FV {i}"))).GetProperty("id").GetGuid());
        }

        var odpowiedzi = await Task.WhenAll(ids.Select(async id =>
        {
            using var r = await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { id } }, owner);
            return r.StatusCode;
        }));
        odpowiedzi.ShouldAllBe(s => s == HttpStatusCode.OK);

        var lista = (await api.GetJsonAsync($"{Wpisy}?rok=2026&miesiac=5&limit=100", owner)).GetProperty("items").EnumerateArray().ToList();
        lista.Select(w => w.GetProperty("lp").GetInt32()).Order().ShouldBe(Enumerable.Range(1, 8));
        lista.Select(w => w.GetProperty("lpMiesiac").GetInt32()).Order().ShouldBe(Enumerable.Range(1, 8));
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_zapisy_wersje_storno_okresy_i_licznik_lp()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (_, owner) = await api.CreateFirmAsync(login.AccessToken);
        var id = (await UtworzAsync(api, owner, Sprzedaz("2026-02-10", 500m))).GetProperty("id").GetGuid();
        await UtworzAsync(api, owner, Koszt("2026-02-11", 100m));
        using (var r = await api.PostAsync($"{Wpisy}/zaksieguj", new { okres = "2026-02" }, owner))
        {
            await JsonAsync(r, HttpStatusCode.OK);
        }

        using (var korekta = await api.PostAsync($"{Wpisy}/{id}/korekta-tresci", new
        {
            tresc = new { teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 2/02/2026", ["identyfikator_podatkowy"] = "5261040828", ["opis_zdarzenia"] = "Sprzedaż usług IT" } },
            uzasadnienie = "Błędny numer dowodu",
        }, owner))
        {
            await JsonAsync(korekta, HttpStatusCode.OK);
        }

        using (var storno = await api.PostAsync($"{Wpisy}/{id}/storno", new { data = "2026-02-20", uzasadnienie = "Faktura anulowana" }, owner))
        {
            await JsonAsync(storno, HttpStatusCode.Created);
        }

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/zamknij", owner)).ShouldBe(HttpStatusCode.OK);

        using var backupResponse = await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, owner);
        var backup = (await JsonAsync(backupResponse, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await api.GetJsonAsync($"/api/v1/kopie-zapasowe/{backup}", owner);
        stan.GetProperty("status").GetString().ShouldBe("Gotowy", stan.ToString());
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        var archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        var (_, docelowy) = await api.CreateFirmAsync(login.AccessToken, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("bardzo-dlugie-haslo-testowe-1"), "haslo");
        form.Add(new ByteArrayContent(archiwum), "plik", "kopia.mkbk");
        using var restore = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy);
        restore.StatusCode.ShouldBe(HttpStatusCode.Accepted, await restore.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var restoreId = (await restore.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var wynik = await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restoreId}", docelowy);
        wynik.GetProperty("status").GetString().ShouldBe("Gotowy", wynik.ToString());

        var zapisy = (await api.GetJsonAsync($"{Wpisy}?rok=2026&limit=100", docelowy)).GetProperty("items").EnumerateArray().ToList();
        zapisy.Select(w => w.GetProperty("lp").GetInt32()).ShouldBe([1, 2, 3]);
        var oryginal = zapisy.Single(w => w.GetProperty("wersjaTresci").GetInt32() == 2);
        var nowyId = oryginal.GetProperty("id").GetGuid();
        nowyId.ShouldNotBe(id);
        zapisy.Single(w => w.GetProperty("rodzaj").GetString() == "Storno").GetProperty("powiazanyWpisId").GetGuid().ShouldBe(nowyId);
        (await api.GetJsonAsync($"{Wpisy}/{nowyId}/wersje", docelowy)).GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync("/api/v1/kpir/okresy?rok=2026", docelowy))[1].GetProperty("status").GetString().ShouldBe("Zamkniety");

        // Licznik Lp odtworzony: kolejny zapis dostaje Lp 4.
        var nastepny = (await UtworzAsync(api, docelowy, Sprzedaz("2026-03-02", 10m))).GetProperty("id").GetGuid();
        using (var r = await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { nastepny } }, docelowy))
        {
            await JsonAsync(r, HttpStatusCode.OK);
        }

        (await api.GetJsonAsync($"{Wpisy}/{nastepny}", docelowy)).GetProperty("data").GetProperty("lp").GetInt32().ShouldBe(4);
    }
}
