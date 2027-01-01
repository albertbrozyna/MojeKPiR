using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.ZdrowieKsiegi;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 20 (ADR-109): kontrole spójności ksiąg, uprawnienia modułów, raport i powiadomienia bez powtórzeń.</summary>
public sealed class ZdrowieKsiegiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Adres = "/api/v1/zdrowie-ksiegi";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] SamoZdrowie = ["zdrowie-ksiegi.odczyt"];
    private static readonly string[] SamaSkrzynka = ["powiadomienia.odczyt"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Kontrahent, Guid Seria);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync(string statusVat = "CzynnyPodatnik")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        var seria = Id(await BodyAsync(
            await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created));
        foreach (var (klucz, wartosc) in new[] { ("status-vat", statusVat), ("okres-vat", "Miesieczny") })
        {
            await BodyAsync(await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{klucz}", new { odDnia = "2026-01-01", wartosc }, owner), HttpStatusCode.OK);
        }

        return new Stan(api, tenant, owner, viewer.AccessToken, other, kontrahent, seria);
    }

    private static async Task<Guid> FakturaAsync(Stan s, string data, string netto = "1000", string stawka = "23")
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = data, dataSprzedazy = data, kontrahentId = s.Kontrahent, podstawaZwolnieniaKod = stawka == "zw" ? "art113ust1" : null,
            pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = netto, stawkaVat = stawka } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
        return id;
    }

    private static Task<JsonElement> ZdrowieAsync(Stan s, string? okres = "2026-11", string? token = null) =>
        s.Api.GetJsonAsync(okres is null ? Adres : $"{Adres}?okres={okres}", token ?? s.Owner);

    private static JsonElement Kontrola(JsonElement zdrowie, string kod) => zdrowie.GetProperty("kontrole").EnumerateArray().Single(k => Tekst(k, "kod") == kod);

    private static List<JsonElement> Ustalenia(JsonElement zdrowie, string kod) => [.. Kontrola(zdrowie, kod).GetProperty("ustalenia").EnumerateArray()];

    private async Task ZmarnujNumerAsync(Stan s)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        var uow = sp.GetRequiredService<IUnitOfWork>();
        await uow.BeginAsync(TestContext.Current.CancellationToken);
        await sp.GetRequiredService<ILicznikNumeracji>().NastepnyAsync(new SeriaNumeracjiId(s.Seria), "2026", TestContext.Current.CancellationToken);
        await uow.CommitAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Dokument_bez_zapisow_luka_w_numeracji_i_bufor()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-11-10");

        // Zdarzenie jeszcze nieprzetworzone: faktury nie ma ani w księdze, ani w ewidencji VAT.
        var przed = await ZdrowieAsync(s);
        Tekst(przed, "stan").ShouldBe("Bledy");
        Tekst(Ustalenia(przed, "ksiegowanie").ShouldHaveSingleItem(), "link").ShouldBe($"/faktury/{faktura}");
        var vat = Ustalenia(przed, "vat").ShouldHaveSingleItem();
        (Tekst(vat, "poziom"), Tekst(vat, "data"), Tekst(vat, "tekst")!.Contains("FV/1/2026", StringComparison.Ordinal)).ShouldBe(("Blad", "2026-11-10", true));

        await factory.DrainOutboxAsync();
        var po = await ZdrowieAsync(s);
        (Tekst(Kontrola(po, "ksiegowanie"), "stan"), Tekst(Kontrola(po, "vat"), "stan"), Tekst(Kontrola(po, "numeracja"), "stan")).ShouldBe(("Ok", "Ok", "Ok"));
        Ustalenia(po, "bufor_kpir").ShouldHaveSingleItem().GetProperty("data").GetString().ShouldBe("2026-11-30");
        Ustalenia(po, "terminy").ShouldNotBeEmpty();

        // Brak połączenia z KSeF: kontrola niewykonana, więc wynik nie jest pełny.
        Tekst(Kontrola(po, "ksef"), "stan").ShouldBe("Niesprawdzona");
        (Tekst(po, "stan"), po.GetProperty("pelne").GetBoolean(), po.GetProperty("bledy").GetInt32()).ShouldBe(("Ostrzezenia", false, 0));

        // Numer wydany bez dokumentu: luka 2 i kolejna faktura 3; widać ją w każdym miesiącu roku, bo licznik jest roczny.
        await ZmarnujNumerAsync(s);
        await FakturaAsync(s, "2026-12-10");
        await factory.DrainOutboxAsync();
        var luka = Ustalenia(await ZdrowieAsync(s), "numeracja").ShouldHaveSingleItem();
        Tekst(luka, "tekst").ShouldBe("Seria FV, okres 2026: brak dokumentów o numerach 2.");
        Ustalenia(await ZdrowieAsync(s, "2026"), "numeracja").Count.ShouldBe(1);
        Ustalenia(await ZdrowieAsync(s, "2025"), "numeracja").ShouldBeEmpty();
    }

    private static object WpisSprzedazy(string numer, string nip, string kwota) => new
    {
        dataZdarzenia = "2026-11-10", zbiorczy = false, kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = kwota },
        teksty = new Dictionary<string, string> { ["numer_dowodu"] = numer, ["identyfikator_podatkowy"] = nip, ["opis_zdarzenia"] = "Sprzedaż usług" }, kodKrajuIdentyfikatora = "PL",
    };

    [Fact]
    public async Task Ksiega_porownana_z_dokumentami()
    {
        const string wpisy = "/api/v1/kpir/wpisy";
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-11-10");
        await factory.DrainOutboxAsync();
        Tekst(Kontrola(await ZdrowieAsync(s), "zgodnosc_ksiegi"), "stan").ShouldBe("Ok");
        var wpis = Id((await s.Api.GetJsonAsync($"{wpisy}?rok=2026&miesiac=11", s.Owner)).GetProperty("items").EnumerateArray().Single());

        // Kwota szkicu zmieniona ręcznie.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{wpisy}/{wpis}", WpisSprzedazy("FV/1/2026", "1234563218", "900"), s.Owner), HttpStatusCode.OK);
        var u = Ustalenia(await ZdrowieAsync(s), "zgodnosc_ksiegi").ShouldHaveSingleItem();
        (Tekst(u, "poziom"), Tekst(u, "link")).ShouldBe(("Ostrzezenie", $"/kpir/zapis/{wpis}"));
        Tekst(u, "tekst")!.ShouldContain("900,00");
        Ustalenia(await ZdrowieAsync(s, "2026-12"), "zgodnosc_ksiegi").ShouldBeEmpty();

        // Szkic usunięty: dokumentu nie ma w księdze, choć auto-księgowanie go rozpatrzyło.
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{wpisy}/{wpis}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        u = Ustalenia(await ZdrowieAsync(s), "zgodnosc_ksiegi").ShouldHaveSingleItem();
        (Tekst(u, "poziom"), Tekst(u, "link")).ShouldBe(("Blad", $"/faktury/{faktura}"));

        // Ten sam numer, ale inny kontrahent, nie zastępuje zapisu; właściwy zapis ręczny zamyka sprawę.
        await BodyAsync(await s.Api.PostAsync(wpisy, WpisSprzedazy("FV/1/2026", "5261040828", "1000"), s.Owner), HttpStatusCode.Created);
        Ustalenia(await ZdrowieAsync(s), "zgodnosc_ksiegi").Count.ShouldBe(1);
        await BodyAsync(await s.Api.PostAsync(wpisy, WpisSprzedazy("FV/1/2026", "1234563218", "1000"), s.Owner), HttpStatusCode.Created);
        Ustalenia(await ZdrowieAsync(s), "zgodnosc_ksiegi").ShouldBeEmpty();
    }

    [Fact]
    public async Task Wystornowany_zapis_dokumentu_i_reczny_zapis_zamiast_odrzuconego()
    {
        const string wpisy = "/api/v1/kpir/wpisy";
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-11-10");
        await factory.DrainOutboxAsync();
        var wpis = Id((await s.Api.GetJsonAsync($"{wpisy}?rok=2026&miesiac=11", s.Owner)).GetProperty("items").EnumerateArray().Single());
        await BodyAsync(await s.Api.PostAsync($"{wpisy}/zaksieguj", new { ids = new[] { wpis } }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"{wpisy}/{wpis}/storno", new { data = "2026-11-30", uzasadnienie = "pomyłka" }, s.Owner), HttpStatusCode.Created);
        Tekst(Ustalenia(await ZdrowieAsync(s), "zgodnosc_ksiegi").ShouldHaveSingleItem(), "poziom").ShouldBe("Blad");

        // Zdarzenie drugiej faktury nie zostało przetworzone, ale ktoś wpisał ją do księgi sam.
        await FakturaAsync(s, "2026-11-12");
        Ustalenia(await ZdrowieAsync(s), "ksiegowanie").Count.ShouldBe(1);
        await BodyAsync(await s.Api.PostAsync(wpisy, WpisSprzedazy("FV/2/2026", "1234563218", "1000"), s.Owner), HttpStatusCode.Created);
        Ustalenia(await ZdrowieAsync(s), "ksiegowanie").ShouldBeEmpty();
    }

    [Fact]
    public async Task Ksiegowanie_odrzucone_podaje_powod()
    {
        var s = await SetupAsync();
        (await s.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/11/zamknij", s.Owner)).ShouldBe(HttpStatusCode.OK);
        await FakturaAsync(s, "2026-11-10");
        await factory.DrainOutboxAsync();
        var u = Ustalenia(await ZdrowieAsync(s), "ksiegowanie").ShouldHaveSingleItem();
        (Tekst(u, "poziom"), Tekst(u, "link")).ShouldBe(("Blad", "/kpir/autoksiegowanie"));
        Tekst(u, "tekst").ShouldNotBeNull().ShouldNotContain("kpir.okres_zamkniety");
        Ustalenia(await ZdrowieAsync(s, "2026-12"), "ksiegowanie").ShouldBeEmpty();
    }

    [Fact]
    public async Task Limit_zwolnienia_tylko_dla_zwolnionego()
    {
        var s = await SetupAsync("ZwolnionyPodmiotowo");
        await FakturaAsync(s, "2026-11-10", "200000", "zw");
        await factory.DrainOutboxAsync();
        var blisko = await ZdrowieAsync(s);
        Tekst(Ustalenia(blisko, "limit_vat").ShouldHaveSingleItem(), "poziom").ShouldBe("Ostrzezenie");
        Tekst(Kontrola(blisko, "vat"), "stan").ShouldBe("Ok"); // zwolniony nie prowadzi ewidencji, więc brak zapisu nie jest błędem
        await FakturaAsync(s, "2026-11-12", "40000.01", "zw");
        await factory.DrainOutboxAsync();
        var ponad = Ustalenia(await ZdrowieAsync(s), "limit_vat").ShouldHaveSingleItem();
        (Tekst(ponad, "poziom"), Tekst(ponad, "data")).ShouldBe(("Blad", "2026-11-12"));

        var czynny = await SetupAsync();
        await FakturaAsync(czynny, "2026-11-10", "300000");
        Tekst(Kontrola(await ZdrowieAsync(czynny), "limit_vat"), "stan").ShouldBe("Ok");
    }

    [Fact]
    public async Task Uprawnienia_izolacja_i_walidacja()
    {
        var s = await SetupAsync();
        using (var bez = await s.Api.SendAsync(HttpMethod.Get, Adres))
        {
            bez.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        // Dodanie członka opróżnia outbox, więc faktura (celowo nieprzetworzona) powstaje dopiero po nim.
        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        await FakturaAsync(s, "2026-11-10");
        (await s.Api.StatusOfAsync(HttpMethod.Get, Adres, czlonek.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Samo uprawnienie do ekranu nie ujawnia danych modułów.
        var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Tylko zdrowie", uprawnienia = SamoZdrowie }, s.Owner), HttpStatusCode.Created));
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        var puste = await ZdrowieAsync(s, token: czlonek.AccessToken);
        puste.GetProperty("kontrole").EnumerateArray().ShouldAllBe(k => Tekst(k, "stan") == "Niedostepna" && k.GetProperty("ustalenia").GetArrayLength() == 0);
        (puste.GetProperty("bledy").GetInt32(), puste.GetProperty("pelne").GetBoolean()).ShouldBe((0, false));

        Ustalenia(await ZdrowieAsync(s, token: s.Viewer), "vat").Count.ShouldBe(1);
        (await ZdrowieAsync(s, token: s.Other)).GetProperty("bledy").GetInt32().ShouldBe(0);

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Adres}?okres=2026-13", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Adres}?okres=listopad", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        var domyslny = await ZdrowieAsync(s, null);
        (Tekst(domyslny, "okres"), Tekst(domyslny, "od"), Tekst(domyslny, "do")).ShouldBe(("2026-11", "2026-11-01", "2026-11-30"));
        Tekst(await ZdrowieAsync(s, "2026-Q4"), "do").ShouldBe("2026-12-31");
    }

    [Fact]
    public async Task Raport_zawiera_te_same_sprawy_i_pominiete_kontrole()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-11-10");
        var raport = await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/zdrowie-ksiegi/wykonaj", new { parametry = new { okres = "2026-11" } }, s.Owner), HttpStatusCode.OK);
        var zdrowie = await ZdrowieAsync(s);
        var wiersze = raport.GetProperty("wiersze").EnumerateArray().ToList();
        wiersze.Count(w => w[1].GetString() != "Uwaga").ShouldBe(zdrowie.GetProperty("bledy").GetInt32() + zdrowie.GetProperty("ostrzezenia").GetInt32());
        wiersze.ShouldContain(w => w[0].GetString() == "Różnice z KSeF" && w[1].GetString() == "Uwaga");
        await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/zdrowie-ksiegi/wykonaj", new { parametry = new { okres = "zle" } }, s.Owner), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Powiadomienie_raz_na_zestaw_spraw_i_bez_cudzych_danych()
    {
        var s = await SetupAsync();
        var bezDostepu = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Sama skrzynka", uprawnienia = SamaSkrzynka }, s.Owner), HttpStatusCode.Created));
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{bezDostepu.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        await FakturaAsync(s, "2026-11-10");

        async Task UruchomAsync()
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ZdrowieKsiegiJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        }

        async Task<List<JsonElement>> SkrzynkaAsync(string token) =>
            [.. (await s.Api.GetJsonAsync("/api/v1/powiadomienia", token)).EnumerateArray().Where(p => Tekst(p, "typ") == "zdrowie-ksiegi")];

        await UruchomAsync();
        await UruchomAsync();
        var pierwsze = (await SkrzynkaAsync(s.Owner)).ShouldHaveSingleItem();
        (Tekst(pierwsze, "tytul"), Tekst(pierwsze, "link")).ShouldBe(("Księgi za 2026-11 wymagają sprawdzenia", "/zdrowie-ksiegi?okres=2026-11"));
        (await SkrzynkaAsync(s.Viewer)).Count.ShouldBe(1);
        (await SkrzynkaAsync(s.Other)).ShouldBeEmpty();

        // Zestaw spraw się zmienił (faktura zaksięgowana, został zapis roboczy) → nowe powiadomienie.
        await factory.DrainOutboxAsync();
        await UruchomAsync();
        (await SkrzynkaAsync(s.Owner)).Count.ShouldBe(2);
        (await SkrzynkaAsync(bezDostepu.AccessToken)).ShouldBeEmpty();
    }
}
