using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Ryczałt (16a, ADR-038): authz, ewidencja przychodów, faktury, storno i okresy, ryczałt miesięczny i kwartalny, odliczenia, zeznanie, niezmienność, kopia.</summary>
public sealed class RyczaltTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Ewidencja = "/api/v1/ewidencja-przychodow";
    private const string Okresy = "/api/v1/ryczalt/okresy";
    private const string Roczne = "/api/v1/ryczalt/rozliczenie-roczne";
    private const string Ustawienia = "/api/v1/firma/ustawienia-podatkowe";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private static readonly string[] TypyFv = ["FV"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

    private static decimal Kwota(JsonElement e) => decimal.Parse(e.GetString()!, CultureInfo.InvariantCulture);

    private static decimal Dec(JsonElement e, string pole) => Kwota(e.GetProperty(pole));

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static Dictionary<string, decimal> Mapa(JsonElement e, string pole) => e.GetProperty(pole).EnumerateObject().ToDictionary(p => p.Name, p => Kwota(p.Value));

    private static List<string> Ostrzezenia(JsonElement e) => [.. e.GetProperty("ostrzezenia").EnumerateArray().Select(x => x.GetString()!)];

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) => Tekst(await BodyAsync(r, expected), "code").ShouldBe(kod);

    private static async Task PoleAsync(HttpResponseMessage r, string pole)
    {
        var body = await BodyAsync(r, HttpStatusCode.BadRequest);
        body.GetProperty("errors").TryGetProperty(pole, out _).ShouldBeTrue($"{pole}: {body}");
    }

    private async Task<Stan> SetupAsync(string? stawka = "12", string forma = "Ryczalt", string start = "2026-10-01", ApiFactory? wlasna = null)
    {
        var f = wlasna ?? factory;
        f.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(f);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(f, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = start, dataRozpoczeciaDzialalnosci = start,
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        var s = new Stan(api, tenantId, owner, viewer.AccessToken, other);
        await UstawAsync(s, "forma-opodatkowania", forma, start);
        if (stawka is not null)
        {
            await UstawAsync(s, "stawka-ryczaltu", stawka, start);
        }

        return s;
    }

    private static async Task UstawAsync(Stan s, string ustawienie, string wartosc, string odDnia) =>
        await BodyAsync(await s.Api.PostAsync($"{Ustawienia}/{ustawienie}", new { odDnia, wartosc }, s.Owner), HttpStatusCode.OK);

    private static object Dane(string data, string numer = "D/1", params (string Stawka, string Kwota)[] kwoty) =>
        new { dataPrzychodu = data, numerDowodu = numer, kwoty = kwoty.ToDictionary(k => k.Stawka, k => k.Kwota) };

    private static async Task<Guid> SzkicAsync(Stan s, string data, params (string Stawka, string Kwota)[] kwoty) =>
        Id(await BodyAsync(await s.Api.PostAsync(Ewidencja, Dane(data, $"D/{data}", kwoty), s.Owner), HttpStatusCode.Created));

    private static async Task<JsonElement> WpisAsync(Stan s, string data, params (string Stawka, string Kwota)[] kwoty)
    {
        var id = await SzkicAsync(s, data, kwoty);
        return (await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { id } }, s.Owner), HttpStatusCode.OK))[0];
    }

    private static Task<HttpResponseMessage> ZatwierdzAsync(Stan s, string okres, string? uzasadnienie = null, string? ryczalt = null, string? token = null) =>
        s.Api.PostAsync($"{Okresy}/{okres}/zatwierdz", new { uzasadnienie, ryczalt }, token ?? s.Owner);

    private static Task<JsonElement> RyczaltAsync(Stan s, string okres) => s.Api.GetJsonAsync($"{Okresy}/{okres}", s.Owner);

    private static async Task ZusAsync(Stan s, string data, string spoleczne, string zdrowotna) => await BodyAsync(
        await s.Api.PostAsync("/api/v1/zus/platnosci", new { data, miesiac = "2026-10", kwota = "2000.00", spoleczne, zdrowotna }, s.Owner), HttpStatusCode.OK);

    [Fact]
    public async Task Zdrowie_ksiegi_pilnuje_limitu_przychodu()
    {
        // Osobna instancja: test przesuwa zegar na 2027 r., a zegara nie da się cofnąć dla pozostałych testów klasy.
        await using var wlasna = new ApiFactory();
        await wlasna.InitializeAsync();
        var s = await SetupAsync(wlasna: wlasna);
        var kolega = await s.Api.AddMemberAsync(wlasna, s.Owner, s.Tenant, "Viewer");
        async Task<List<(string?, string)>> LimitAsync(string okres, string? token = null) =>
        [
            .. (await s.Api.GetJsonAsync($"/api/v1/zdrowie-ksiegi?okres={okres}", token ?? s.Owner)).GetProperty("kontrole").EnumerateArray().Single(k => Tekst(k, "kod") == "limit_ryczaltu")
                .GetProperty("ustalenia").EnumerateArray().Select(u => (Tekst(u, "poziom"), Tekst(u, "tekst")!)),
        ];

        // Limit na 2027 r. to 2 000 000 euro po kursie z 1 października 2026 r.
        await WpisAsync(s, "2026-10-10", ("12", "1000000.00"));
        (await LimitAsync("2026-10")).ShouldBeEmpty();
        await WpisAsync(s, "2026-11-10", ("12", "6500000.00"));
        (await LimitAsync("2026-10")).ShouldBeEmpty("przychód z listopada nie dotyczy października");
        (await LimitAsync("2026-11")).ShouldHaveSingleItem().Item2.ShouldContain("zbliża się do limitu");
        await WpisAsync(s, "2026-12-10", ("12", "1500000.00"));
        var ponad = (await LimitAsync("2026-12")).ShouldHaveSingleItem();
        (ponad.Item1, ponad.Item2.Contains("2027", StringComparison.Ordinal)).ShouldBe(("Ostrzezenie", true));

        wlasna.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 5, 10, 0, 0, TimeSpan.Zero));
        var token = await s.Api.SwitchAsync((await s.Api.LoginAsync(kolega.Email)).AccessToken, s.Tenant);
        (await LimitAsync("2027-01", token)).ShouldHaveSingleItem().Item1.ShouldBe("Blad");
    }

    private static async Task<List<JsonElement>> ListaAsync(Stan s, string filtr = "", string? token = null) =>
        [.. (await s.Api.GetJsonAsync($"{Ewidencja}?rok=2026{filtr}", token ?? s.Owner)).GetProperty("items").EnumerateArray()];

    [Fact]
    public async Task Uklady_miesiecy_i_rozliczenia_rocznego_zmieniaja_metadane()
    {
        var s = await SetupAsync();
        var miesiace = new { zasob = "ryczalt.miesiace.lista", zakres = "ja", nazwa = "Miesiące", aktywuj = true, uklad = new { wersjaSchematu = 1, kolumny = new object[] { new { klucz = "przychod", kolejnosc = 1, etykieta = "Obrót" }, new { klucz = "miesiac", kolejnosc = 2 }, new { klucz = "szkice", widoczna = false } } } };
        await BodyAsync(await s.Api.PostAsync("/api/v1/uklady", miesiace, s.Owner), HttpStatusCode.Created);
        var kolumny = (await s.Api.GetJsonAsync($"{Ewidencja}/okresy/metadane-listy", s.Owner)).GetProperty("columns").EnumerateArray().Select(c => Tekst(c, "name")).ToList();
        kolumny[0].ShouldBe("przychod");
        kolumny.ShouldNotContain("szkice");

        var roczne = new { zasob = "ryczalt.rozliczenie_roczne", zakres = "ja", nazwa = "Rok", aktywuj = true, uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "nadplata", widoczne = true, etykieta = "Zwrot", sekcja = "s" } }, sekcje = new object[] { new { id = "s", etykieta = "Wynik", kolumny = 12 } } } };
        await BodyAsync(await s.Api.PostAsync("/api/v1/uklady", roczne, s.Owner), HttpStatusCode.Created);
        var meta = await s.Api.GetJsonAsync($"{Roczne}/metadane-formularza", s.Owner);
        Tekst(meta.GetProperty("pola").EnumerateArray().Single(p => Tekst(p, "name") == "nadplata"), "label").ShouldBe("Zwrot");
        meta.GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Object);
        meta.GetProperty("pola").EnumerateArray().ShouldAllBe(p => !p.GetProperty("editable").GetBoolean());
    }

    [Fact]
    public async Task Authz_brak_tokena_rola_i_obca_firma()
    {
        var s = await SetupAsync();
        var id = await SzkicAsync(s, "2026-11-10", ("12", "100.00"));
        foreach (var url in new[]
        {
            Ewidencja, $"{Ewidencja}/{id}", $"{Ewidencja}/okresy", $"{Ewidencja}/metadane-listy", $"{Ewidencja}/metadane-formularza", Okresy, $"{Okresy}/2026-11", $"{Okresy}/metadane-listy",
            $"{Okresy}/metadane-formularza", Roczne, $"{Ewidencja}/okresy/metadane-listy", $"{Roczne}/metadane-formularza",
        })
        {
            using var bez = await s.Api.SendAsync(HttpMethod.Get, url, null, null);
            bez.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
            using var podglad = await s.Api.SendAsync(HttpMethod.Get, url, null, s.Viewer);
            podglad.StatusCode.ShouldBe(HttpStatusCode.OK, url);
        }

        var zmiany = new (HttpMethod Metoda, string Url, object? Dane)[]
        {
            (HttpMethod.Post, Ewidencja, Dane("2026-11-10", kwoty: ("12", "1.00"))), (HttpMethod.Put, $"{Ewidencja}/{id}", Dane("2026-11-10", kwoty: ("12", "1.00"))), (HttpMethod.Delete, $"{Ewidencja}/{id}", null),
            (HttpMethod.Post, $"{Ewidencja}/zaksieguj", new { ids = new[] { id } }), (HttpMethod.Post, $"{Ewidencja}/{id}/storno", new { data = "2026-11-10", uzasadnienie = "x" }),
            (HttpMethod.Post, $"{Ewidencja}/okresy/2026/10/zamknij", null), (HttpMethod.Post, $"{Ewidencja}/okresy/2026/10/otworz", new { uzasadnienie = "x" }),
            (HttpMethod.Post, $"{Okresy}/2026-11/zatwierdz", new { }),
        };
        foreach (var (metoda, url, dane) in zmiany)
        {
            await BodyAsync(await s.Api.SendAsync(metoda, url, dane, null), HttpStatusCode.Unauthorized);
            await BodyAsync(await s.Api.SendAsync(metoda, url, dane, s.Viewer), HttpStatusCode.Forbidden);
        }

        (await ListaAsync(s, token: s.Other)).ShouldBeEmpty();
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Ewidencja}/{id}", null, s.Other), HttpStatusCode.NotFound, "ryczalt.wpis_nie_istnieje");
        await KodAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { id } }, s.Other), HttpStatusCode.NotFound, "ryczalt.wpis_nie_istnieje");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Okresy}/2026-11", null, s.Other), HttpStatusCode.UnprocessableEntity, "ryczalt.przed_dzialalnoscia");
    }

    [Fact]
    public async Task Zapis_przechodzi_od_szkicu_przez_ksiegowanie_do_storna()
    {
        var s = await SetupAsync();
        var id = await SzkicAsync(s, "2026-11-10", ("12", "100.00"), ("3", "50.00"));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Ewidencja}/{id}", Dane("2026-11-10", "D/2", ("12", "200.00"), ("3", "50.00")), s.Owner), HttpStatusCode.OK);
        var usuniety = await SzkicAsync(s, "2026-11-11", ("12", "1.00"));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Ewidencja}/{usuniety}", null, s.Owner), HttpStatusCode.NoContent);

        var wpisy = await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { okres = "2026-11" }, s.Owner), HttpStatusCode.OK);
        wpisy.GetArrayLength().ShouldBe(1);
        (wpisy[0].GetProperty("lp").GetInt32(), Tekst(wpisy[0], "dataWpisu"), Dec(wpisy[0], "razem")).ShouldBe((1, "2026-12-20", 250m));
        Mapa(wpisy[0], "kolumny").ShouldBe(new Dictionary<string, decimal> { ["12"] = 200m, ["3"] = 50m }, ignoreOrder: true);

        await KodAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Ewidencja}/{id}", Dane("2026-11-10", kwoty: ("12", "1.00")), s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.wpis_zaksiegowany");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Ewidencja}/{id}", null, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.wpis_zaksiegowany");
        await PoleAsync(await s.Api.PostAsync($"{Ewidencja}/{id}/storno", new { data = "2026-12-01", uzasadnienie = "" }, s.Owner), "uzasadnienie");
        var storno = await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/{id}/storno", new { data = "2026-12-01", uzasadnienie = "Pomyłka" }, s.Owner), HttpStatusCode.Created);
        (storno.GetProperty("lp").GetInt32(), Dec(storno, "razem"), storno.GetProperty("powiazanyWpisId").GetGuid()).ShouldBe((2, -250m, id));
        await KodAsync(await s.Api.PostAsync($"{Ewidencja}/{id}/storno", new { data = "2026-12-01", uzasadnienie = "Pomyłka" }, s.Owner), HttpStatusCode.Conflict, "ryczalt.juz_stornowany");

        var szczegoly = await s.Api.GetJsonAsync($"{Ewidencja}/{id}", s.Owner);
        szczegoly.ToString().ShouldContain("/storno");
        (await ListaAsync(s, "&miesiac=12")).Count.ShouldBe(1);
        (await ListaAsync(s, "&q=D/2")).Count.ShouldBe(2);
        (await ListaAsync(s, "&status=Roboczy")).ShouldBeEmpty();
        var strona = await s.Api.GetJsonAsync($"{Ewidencja}?rok=2026&limit=1", s.Owner);
        (await s.Api.GetJsonAsync($"{Ewidencja}?rok=2026&limit=1&cursor={Uri.EscapeDataString(Tekst(strona, "nextCursor")!)}", s.Owner)).GetProperty("items")[0].GetProperty("lp").GetInt32().ShouldBe(2);
        (await s.Api.GetJsonAsync("/api/v1/audyt?limit=100", s.Owner)).ToString().ShouldContain("wpis-ewidencji");
    }

    [Fact]
    public async Task Walidacja_zapisu_i_zamkniety_miesiac()
    {
        var s = await SetupAsync();
        await PoleAsync(await s.Api.PostAsync(Ewidencja, Dane("2026-11-10", "", ("12", "1.00")), s.Owner), "numerDowodu");
        await PoleAsync(await s.Api.PostAsync(Ewidencja, Dane("2026-11-10"), s.Owner), "kwoty");
        await PoleAsync(await s.Api.PostAsync(Ewidencja, Dane("2026-11-10", kwoty: ("13", "1.00")), s.Owner), "kwoty.13");
        await KodAsync(await s.Api.PostAsync(Ewidencja, Dane("2026-09-10", kwoty: ("12", "1.00")), s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.inna_forma");
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { }, s.Owner), HttpStatusCode.BadRequest);
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { okres = "2026-13" }, s.Owner), HttpStatusCode.BadRequest);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Ewidencja}?rok=2026&miesiac=13", null, s.Owner), HttpStatusCode.BadRequest);
        var przyszly = await SzkicAsync(s, "2026-12-31", ("12", "1.00"));
        await KodAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { przyszly } }, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.data_przyszla");

        var szkic = await SzkicAsync(s, "2026-10-10", ("12", "100.00"));
        await KodAsync(await s.Api.PostAsync($"{Ewidencja}/okresy/2026/10/zamknij", null, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.okres_szkice");
        await KodAsync(await s.Api.PostAsync($"{Ewidencja}/okresy/2026/12/zamknij", null, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.okres_szkice");
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { szkic } }, s.Owner), HttpStatusCode.OK);
        var okres = await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/okresy/2026/10/zamknij", null, s.Owner), HttpStatusCode.OK);
        (okres.GetProperty("zamkniety").GetBoolean(), Dec(okres, "przychod")).ShouldBe((true, 100m));
        await KodAsync(await s.Api.PostAsync(Ewidencja, Dane("2026-10-11", kwoty: ("12", "1.00")), s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.okres_zamkniety");
        await KodAsync(await s.Api.PostAsync($"{Ewidencja}/{szkic}/storno", new { data = "2026-10-11", uzasadnienie = "Pomyłka" }, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.okres_zamkniety");
        await KodAsync(
            await s.Api.PostAsync($"{Ustawienia}/forma-opodatkowania", new { odDnia = "2026-11-01", wartosc = "Skala" }, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.ustawienie_rok_rozliczony");

        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/okresy/2026/10/otworz", new { uzasadnienie = "" }, s.Owner), HttpStatusCode.BadRequest);
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/okresy/2026/10/otworz", new { uzasadnienie = "Brakujący dowód" }, s.Owner), HttpStatusCode.OK);
        await SzkicAsync(s, "2026-10-11", ("12", "1.00"));
        (await s.Api.GetJsonAsync($"{Ewidencja}/okresy?rok=2026", s.Owner)).GetArrayLength().ShouldBe(12);
    }

    [Fact]
    public async Task Prog_stawki_z_nadwyzka_dzieli_zapis_na_dwie_kolumny()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", ("8_5_12_5", "90000.00"));
        Mapa(await WpisAsync(s, "2026-11-10", ("8_5_12_5", "30000.00")), "kolumny").ShouldBe(new Dictionary<string, decimal> { ["8_5"] = 10000m, ["12_5"] = 20000m }, ignoreOrder: true);
        var r = await RyczaltAsync(s, "2026-11");
        (Dec(r, "podatek"), Dec(r, "poprzednie"), Dec(r, "ryczalt")).ShouldBe((11000m, 7650m, 3350m));
        var raport = await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/ryczalt.ewidencja/wykonaj", new { parametry = new { rok = "2026" } }, s.Owner), HttpStatusCode.OK);
        raport.ToString().ShouldContain("120000");
        raport.ToString().ShouldContain("Przychód 12,5%");
    }

    [Fact]
    public async Task Metoda_kasowa_dzieli_zaplacona_czesc_na_stawki()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, "/api/v1/kpir/metoda-kasowa/2026", new { przychodPoprzedniegoRoku = "1000", kontynuacja = true }, s.Owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(
            await s.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, s.Owner), HttpStatusCode.Created);
        var faktura = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = "2026-12-01", dataSprzedazy = "2026-12-01", kontrahentId = kontrahent,
            pozycje = new[]
            {
                new { nazwa = "Programowanie", jednostka = "h", ilosc = "2", cenaJednostkowa = "100.00", stawkaVat = "23", stawkaRyczaltu = (string?)null },
                new { nazwa = "Sprzęt", jednostka = "szt", ilosc = "1", cenaJednostkowa = "50.00", stawkaVat = "23", stawkaRyczaltu = (string?)"3" },
            },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{faktura}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await ListaAsync(s)).ShouldBeEmpty();

        var r = (await s.Api.GetJsonAsync($"/api/v1/rozrachunki?dokumentId={faktura}", s.Owner)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var alokacje = new[] { new { rozrachunekId = r, kwota = "123" } };
        await BodyAsync(await s.Api.PostAsync("/api/v1/platnosci", new { kierunek = "Wplyw", data = "2026-12-10", kwota = "123", forma = "przelew", alokacje }, s.Owner), HttpStatusCode.Created);
        await factory.DrainOutboxAsync();

        var wpis = (await ListaAsync(s)).ShouldHaveSingleItem();
        Tekst(wpis, "dataPrzychodu").ShouldBe("2026-12-10");
        Mapa(wpis, "kwoty").ShouldBe(new Dictionary<string, decimal> { ["12"] = 80m, ["3"] = 20m }, ignoreOrder: true);
    }

    [Fact]
    public async Task Faktury_trafiaja_do_ewidencji_wg_stawek_pozycji_a_nie_do_ksiegi()
    {
        var s = await SetupAsync();
        var kontrahent = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(
            await s.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, s.Owner), HttpStatusCode.Created);
        object Faktura(string? stawka) => new
        {
            dataWystawienia = "2026-12-18", dataSprzedazy = "2026-12-15", kontrahentId = kontrahent,
            pozycje = new[]
            {
                new { nazwa = "Programowanie", jednostka = "h", ilosc = "2", cenaJednostkowa = "100.00", stawkaVat = "23", stawkaRyczaltu = (string?)null },
                new { nazwa = "Sprzęt", jednostka = "szt", ilosc = "1", cenaJednostkowa = "50.00", stawkaVat = "23", stawkaRyczaltu = stawka },
            },
        };
        await PoleAsync(await s.Api.PostAsync("/api/v1/faktury", Faktura("13"), s.Owner), "pozycje[1].stawkaRyczaltu");
        var faktura = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", Faktura("3"), s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{faktura}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();

        var wpis = (await ListaAsync(s)).ShouldHaveSingleItem();
        (Tekst(wpis, "status"), Tekst(wpis, "dataPrzychodu"), Tekst(wpis, "identyfikatorKontrahenta"), Tekst(wpis, "kodKraju"), wpis.GetProperty("dokumentZrodlowyId").GetGuid())
            .ShouldBe(("Roboczy", "2026-12-15", "1234563218", "PL", faktura));
        Mapa(wpis, "kwoty").ShouldBe(new Dictionary<string, decimal> { ["12"] = 200m, ["3"] = 50m }, ignoreOrder: true);
        Tekst((await s.Api.GetJsonAsync("/api/v1/kpir/autoksiegowanie", s.Owner))[0], "link").ShouldBe($"/ewidencja-przychodow/{Id(wpis)}");
        (await s.Api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await s.Api.GetJsonAsync("/api/v1/faktury/metadane-formularza", s.Owner)).ToString().ShouldContain("stawkaRyczaltu");

        // „Zdrowie księgi” porównuje zapis z fakturą: zmiana stawki jest w porządku, zmiana kwoty i usunięcie nie.
        (await ZgodnoscAsync(s)).ShouldBeEmpty();
        object Zapis(string numer, string nip, params (string Stawka, string Kwota)[] kwoty) =>
            new { dataPrzychodu = "2026-12-15", numerDowodu = numer, kodKraju = "PL", identyfikatorKontrahenta = nip, kwoty = kwoty.ToDictionary(k => k.Stawka, k => k.Kwota) };
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Ewidencja}/{Id(wpis)}", Zapis("FV/1/2026", "1234563218", ("12", "250.00")), s.Owner), HttpStatusCode.OK);
        (await ZgodnoscAsync(s)).ShouldBeEmpty();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Ewidencja}/{Id(wpis)}", Zapis("FV/1/2026", "1234563218", ("12", "200.00")), s.Owner), HttpStatusCode.OK);
        var u = (await ZgodnoscAsync(s)).ShouldHaveSingleItem();
        (Tekst(u, "poziom"), Tekst(u, "link")).ShouldBe(("Ostrzezenie", $"/ewidencja-przychodow/{Id(wpis)}"));
        Tekst(u, "tekst")!.ShouldContain("250,00");

        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Ewidencja}/{Id(wpis)}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        u = (await ZgodnoscAsync(s)).ShouldHaveSingleItem();
        (Tekst(u, "poziom"), Tekst(u, "link")).ShouldBe(("Blad", $"/faktury/{faktura}"));
        (await ZgodnoscAsync(s, "zgodnosc_ksiegi")).ShouldBeEmpty();

        // Ręczny zapis z innym nabywcą nie zastępuje usuniętego, właściwy tak.
        await BodyAsync(await s.Api.PostAsync(Ewidencja, Zapis("FV/1/2026", "5261040828", ("12", "250.00")), s.Owner), HttpStatusCode.Created);
        (await ZgodnoscAsync(s)).Count.ShouldBe(1);
        var reczny = Id(await BodyAsync(await s.Api.PostAsync(Ewidencja, Zapis("FV/1/2026", "1234563218", ("12", "250.00")), s.Owner), HttpStatusCode.Created));
        (await ZgodnoscAsync(s)).ShouldBeEmpty();

        // Wystornowany zapis ręczny przestaje się liczyć.
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { reczny } }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/{reczny}/storno", new { data = "2026-12-16", uzasadnienie = "Pomyłka" }, s.Owner), HttpStatusCode.Created);
        (await ZgodnoscAsync(s)).Count.ShouldBe(1);
    }

    private static async Task<List<JsonElement>> ZgodnoscAsync(Stan s, string kod = "zgodnosc_ewidencji") =>
        [.. (await s.Api.GetJsonAsync("/api/v1/zdrowie-ksiegi?okres=2026-12", s.Owner)).GetProperty("kontrole").EnumerateArray().Single(k => Tekst(k, "kod") == kod).GetProperty("ustalenia").EnumerateArray()];

    [Fact]
    public async Task Ryczalt_odlicza_skladki_strate_i_wymaga_korekty_po_zmianie()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", ("12", "10000.00"));
        await WpisAsync(s, "2026-11-10", ("12", "10000.00"), ("3", "10000.00"));
        await ZusAsync(s, "2026-11-19", "1500.00", "500.00");

        var pazdziernik = await RyczaltAsync(s, "2026-10");
        (Dec(pazdziernik, "podstawa"), Dec(pazdziernik, "ryczalt"), Tekst(pazdziernik, "termin"), Tekst(pazdziernik, "status")).ShouldBe((10000m, 1200m, "2026-11-20", "Robocze"));

        // 1500 społecznych + połowa z 500 zdrowotnej, podzielone 2:1 między stawki 12% i 3%.
        var listopad = await RyczaltAsync(s, "2026-11");
        (Dec(listopad, "skladkiSpoleczne"), Dec(listopad, "skladkaZdrowotna"), Dec(listopad, "podstawa"), Dec(listopad, "podatek"), Dec(listopad, "ryczalt"), Tekst(listopad, "termin"))
            .ShouldBe((1500m, 250m, 28250m, 2542m, 1342m, "2026-12-21"));
        listopad.GetProperty("pozycje").EnumerateArray().Select(p => (Dec(p, "stopa"), Dec(p, "odliczenia"), Dec(p, "podstawa"))).ShouldBe([(12m, 1166.67m, 18833m), (3m, 583.33m, 9417m)]);
        Ostrzezenia(listopad).ShouldBe(["ryczalt.ostrzezenie.ewidencja_otwarta"]);

        await KodAsync(await ZatwierdzAsync(s, "2026-12"), HttpStatusCode.UnprocessableEntity, "ryczalt.okres_trwa");
        await KodAsync(await ZatwierdzAsync(s, "2026-10", ryczalt: "1.00"), HttpStatusCode.Conflict, "ryczalt.kwota_zmieniona");
        Tekst(await BodyAsync(await ZatwierdzAsync(s, "2026-10", ryczalt: "1200.00"), HttpStatusCode.OK), "status").ShouldBe("Zatwierdzone");
        await KodAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.UnprocessableEntity, "ryczalt.bez_zmian");
        await WpisAsync(s, "2026-10-20", ("12", "1000.00"));
        Tekst(await RyczaltAsync(s, "2026-10"), "status").ShouldBe("WymagaKorekty");
        await PoleAsync(await ZatwierdzAsync(s, "2026-10"), "uzasadnienie");
        var korekta = await BodyAsync(await ZatwierdzAsync(s, "2026-10", "Dodatkowa sprzedaż"), HttpStatusCode.OK);
        (Tekst(korekta, "status"), korekta.GetProperty("wersja").GetInt32(), Dec(korekta, "ryczalt")).ShouldBe(("Zatwierdzone", 2, 1320m));

        await BodyAsync(await s.Api.PostAsync("/api/v1/pit/wplaty", new { data = "2026-11-20", okres = "2026-10", kwota = "1320.00" }, s.Owner), HttpStatusCode.OK);
        Dec(await RyczaltAsync(s, "2026-10"), "doZaplaty").ShouldBe(0m);
        await PoleAsync(await s.Api.PostAsync("/api/v1/pit/odliczenia", new { rok = 2026, rodzaj = "Ikze", kwota = "1000.00", odMiesiaca = 10 }, s.Owner), "odMiesiaca");
        await PoleAsync(await s.Api.PostAsync("/api/v1/pit/odliczenia", new { rok = 2026, rodzaj = "InneOdDochodu", kwota = "1.00" }, s.Owner), "rodzaj");
        await BodyAsync(await s.Api.PostAsync("/api/v1/pit/odliczenia", new { rok = 2026, rodzaj = "Ikze", kwota = "1000.00" }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync("/api/v1/pit/odliczenia", new { rok = 2026, rodzaj = "InneOdPrzychodu", kwota = "100.00", odMiesiaca = 12 }, s.Owner), HttpStatusCode.OK);
        (Dec(await RyczaltAsync(s, "2026-11"), "odliczenia"), Dec(await RyczaltAsync(s, "2026-12"), "odliczenia")).ShouldBe((0m, 100m));

        var roczne = await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner);
        (Dec(roczne, "przychod"), Dec(roczne, "odliczenia"), Dec(roczne, "wplacono"), Tekst(roczne, "termin")).ShouldBe((31000m, 1100m, 1320m, "2027-04-30"));
        Ostrzezenia(roczne).ShouldContain("ryczalt.ostrzezenie.rok_w_toku");
        (await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/ryczalt.zeznanie/wykonaj", new { parametry = new { rok = "2026" } }, s.Owner), HttpStatusCode.OK)).ToString().ShouldContain("31000");
        (await s.Api.GetJsonAsync($"{Okresy}?rok=2026", s.Owner)).GetProperty("items").EnumerateArray().Select(x => Tekst(x, "okres")).ShouldBe(["2026-12", "2026-11", "2026-10"]);
        (await s.Api.GetJsonAsync($"{Okresy}?rok=2025", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Ryczalt_z_czasu_zawieszenia_placi_sie_najpozniej_w_terminie_ostatniego_okresu_roku()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", ("12", "10000.00"));
        await WpisAsync(s, "2026-11-10", ("12", "1000.00"));
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ulgi", new { rodzaj = "Zawieszenie", od = "2026-11-01" }, s.Owner), HttpStatusCode.Created);

        var listopad = await RyczaltAsync(s, "2026-11");
        Dec(listopad, "ryczalt").ShouldBe(0m);
        Ostrzezenia(listopad).ShouldContain("ryczalt.ostrzezenie.zawieszenie");
        await KodAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.UnprocessableEntity, "ryczalt.okres_zawieszenia");
        var grudzien = await RyczaltAsync(s, "2026-12");
        (Dec(grudzien, "poprzednie"), Dec(grudzien, "ryczalt"), Tekst(grudzien, "termin")).ShouldBe((1200m, 120m, "2027-01-20"));
    }

    [Fact]
    public async Task Kwartalnie_ze_stanem_poczatkowym_wg_stawki_domyslnej()
    {
        var s = await SetupAsync(stawka: null);
        await UstawAsync(s, "okres-zaliczek-pit", "Kwartalny", "2026-10-01");
        var wartosci = new
        {
            przychodNarastajaco = "20000", kosztyNarastajaco = "0", remanentPoczatkowy = "0", zaliczkiPitZaplacone = "1700", nadwyzkaVatDoPrzeniesienia = "0", skladkiSpoleczneZaplacone = "0",
            skladkiZdrowotneZaplacone = "0", straty = Array.Empty<object>(),
        };
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, "/api/v1/firma/stan-poczatkowy", new { rok = 2026, wartosci }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Post, "/api/v1/firma/stan-poczatkowy/zatwierdz?rok=2026", null, s.Owner), HttpStatusCode.OK);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Okresy}/2026-Q4", null, s.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.brak_stawki_domyslnej");
        await UstawAsync(s, "stawka-ryczaltu", "8_5", "2026-10-01");
        await WpisAsync(s, "2026-10-10", ("8_5", "10000.00"));
        var q = await RyczaltAsync(s, "2026-Q4");
        (Dec(q, "przychod"), Dec(q, "podatek"), Dec(q, "poprzednie"), Dec(q, "ryczalt"), Tekst(q, "termin")).ShouldBe((30000m, 2550m, 1700m, 850m, "2027-01-20"));
        Ostrzezenia(q).ShouldContain("ryczalt.ostrzezenie.stan_poczatkowy");
        foreach (var okres in new[] { "2026-10", "2026-99", "2026", "abc" })
        {
            await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Okresy}/{okres}", null, s.Owner), HttpStatusCode.BadRequest, "ryczalt.okres");
        }
    }

    [Fact]
    public async Task Firma_na_skali_nie_ma_ryczaltu_a_terminy_sa_w_kalendarzu_ryczaltowca()
    {
        var skala = await SetupAsync(forma: "Skala");
        (await skala.Api.GetJsonAsync(Okresy, skala.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        await KodAsync(
            await skala.Api.SendAsync(HttpMethod.Get, "/api/v1/ryczalt/rozliczenie-roczne?rok=2026", null, skala.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.rok_bez_ryczaltu");
        await KodAsync(await skala.Api.PostAsync(Ewidencja, Dane("2026-11-10", kwoty: ("12", "1.00")), skala.Owner), HttpStatusCode.UnprocessableEntity, "ryczalt.inna_forma");
        (await skala.Api.GetJsonAsync("/api/v1/faktury/metadane-formularza", skala.Owner)).ToString().ShouldNotContain("stawkaRyczaltu");

        var s = await SetupAsync();
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, "/api/v1/pit/zaliczki", null, s.Owner), HttpStatusCode.UnprocessableEntity, "pit.forma_nieobslugiwana");
    }

    [Fact]
    public async Task Baza_chroni_zapisy_metadane_i_kopia()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", ("12", "10000.00"));
        await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/okresy/2026/10/zamknij", null, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var sql in new[] { "UPDATE ryczalt_wpisy SET razem = 0", "DELETE FROM ryczalt_wpisy", "UPDATE ryczalt_zatwierdzone SET kwota = 0", "DELETE FROM ryczalt_zatwierdzone" })
            {
                (await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
            }
        }

        foreach (var url in new[] { $"{Ewidencja}/okresy/metadane-listy", $"{Roczne}/metadane-formularza" })
        {
            (await s.Api.GetJsonAsync(url, s.Owner)).ToString().ShouldNotContain("\"ryczalt.");
        }

        foreach (var url in new[] { Ewidencja, Okresy })
        {
            (await s.Api.GetJsonAsync($"{url}/metadane-listy", s.Owner)).ToString().ShouldNotContain("\"ryczalt.");
            (await s.Api.GetJsonAsync($"{url}/metadane-formularza", s.Owner)).ToString().ShouldNotContain("\"ryczalt.");
        }

        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var r = await s.Api.GetJsonAsync($"{Okresy}/2026-10", docelowy);
        (Tekst(r, "status"), Dec(r, "ryczalt")).ShouldBe(("Zatwierdzone", 1200m));
        Ostrzezenia(r).ShouldBeEmpty();
        var kolejny = Id(await BodyAsync(await s.Api.PostAsync(Ewidencja, Dane("2026-11-10", kwoty: ("12", "1.00")), docelowy), HttpStatusCode.Created));
        (await BodyAsync(await s.Api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { kolejny } }, docelowy), HttpStatusCode.OK))[0].GetProperty("lp").GetInt32().ShouldBe(2);
    }
}
