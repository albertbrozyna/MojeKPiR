using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 16b: JPK_EWP z ewidencji przychodów — uprawnienia, walidacja, zamknięte miesiące, złożenie i korekta, numery KSeF, termin oraz wykaz JPK_ST ryczałtowca (ADR-105).</summary>
public sealed class JpkEwpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Jpk = "/api/v1/jpk/ewp";
    private const string Metadane = "/api/v1/jpk/ewp/metadane-generowania";
    private const string Pliki = "/api/v1/kpir/jpk";
    private const string Ewidencja = "/api/v1/ewidencja-przychodow";
    private const string DaneNumeru = "5260250274-20261218-ABCDEF123456";
    private static readonly XNamespace Ns = "http://jpk.mf.gov.pl/wzor/2024/10/30/10301/";
    private static readonly string NumerKsef = $"{DaneNumeru}-{Domain.SharedKernel.Identyfikatory.NumerKsef.Suma(DaneNumeru)}";
    private static readonly string[] TypyFv = ["FV"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

    private static object Zlecenie(int cel, int? rok = 2026, string? od = null, string? @do = null) => new
    {
        celZlozenia = cel, rok, dataOd = od, dataDo = @do,
        podatnik = new { imiePierwsze = "Jan", nazwisko = "Kowalski", dataUrodzenia = "1980-05-10", kodUrzedu = "1471", kasowyPit = false },
    };

    private static async Task<JsonElement> WyslijAsync(AuthApi api, HttpMethod metoda, string sciezka, object? body, string token, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var response = await api.SendAsync(metoda, sciezka, body, token);
        var tresc = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(status, tresc);
        return tresc.Length == 0 ? default : JsonDocument.Parse(tresc).RootElement.Clone();
    }

    private static Task<JsonElement> PostAsync(Stan s, string sciezka, object? body, HttpStatusCode status = HttpStatusCode.OK) => WyslijAsync(s.Api, HttpMethod.Post, sciezka, body, s.Owner, status);

    private static async Task BladAsync(Stan s, object zlecenie, string kod, string? token = null) =>
        (await WyslijAsync(s.Api, HttpMethod.Post, Jpk, zlecenie, token ?? s.Owner, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe(kod);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static List<string> Ostrzezenia(JsonElement wynik) => [.. wynik.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()!)];

    private async Task<Stan> SetupAsync(bool zNip = true)
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        var s = new Stan(api, tenantId, owner, viewer.AccessToken, other);
        await WyslijAsync(api, HttpMethod.Put, "/api/v1/firma", new
        {
            nip = zNip ? "5260250274" : null, nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-10-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner);
        await PostAsync(s, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-10-01", wartosc = "Ryczalt" });
        await PostAsync(s, "/api/v1/firma/ustawienia-podatkowe/stawka-ryczaltu", new { odDnia = "2026-10-01", wartosc = "12" });
        return s;
    }

    private static async Task<Guid> SzkicAsync(Stan s, string data, params (string Stawka, string Kwota)[] kwoty) => Id(await PostAsync(
        s, Ewidencja, new { dataPrzychodu = data, numerDowodu = $"D/{data}", kwoty = kwoty.ToDictionary(k => k.Stawka, k => k.Kwota) }, HttpStatusCode.Created));

    private static async Task<Guid> WpisAsync(Stan s, string data, params (string Stawka, string Kwota)[] kwoty)
    {
        var id = await SzkicAsync(s, data, kwoty);
        await PostAsync(s, $"{Ewidencja}/zaksieguj", new { ids = new[] { id } });
        return id;
    }

    private static async Task ZamknijAsync(Stan s, params int[] miesiace)
    {
        foreach (var m in miesiace)
        {
            await PostAsync(s, $"{Ewidencja}/okresy/2026/{m}/zamknij", null);
        }
    }

    private static Task<JsonElement> GenerujAsync(Stan s, object zlecenie) => PostAsync(s, Jpk, zlecenie, HttpStatusCode.Created);

    private static async Task<List<string?[]>> WierszeAsync(Stan s, JsonElement wynik, params string[] pola)
    {
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"{Pliki}/{Id(wynik.GetProperty("plik"))}/plik", null, s.Owner);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        return [.. XDocument.Parse(await plik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Descendants(Ns + "EWPWiersz")
            .Select(w => pola.Select(p => w.Element(Ns + p)?.Value).ToArray())];
    }

    [Fact]
    public async Task Autoryzacja_i_izolacja_firm()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", ("12", "100.00"));
        (await s.Api.StatusOfAsync(HttpMethod.Post, Jpk, string.Empty, Zlecenie(0))).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Get, Metadane, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Jpk, s.Viewer, Zlecenie(0))).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, Metadane, s.Viewer)).ShouldBe(HttpStatusCode.OK);

        // Obca firma widzi tylko własną (pustą) ewidencję i nie pobierze cudzego pliku.
        await WyslijAsync(s.Api, HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Inna", nip = "5261040828" }, s.Other);
        await BladAsync(s, Zlecenie(0), "ryczalt.jpk_pusta_ewidencja", s.Other);
        var plik = Id((await GenerujAsync(s, Zlecenie(0))).GetProperty("plik"));
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Pliki}/{plik}/plik", s.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Pliki}/{plik}/plik", s.Viewer)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Walidacja_zlecenia_i_stanu_ewidencji()
    {
        var bezNip = await SetupAsync(zNip: false);
        await BladAsync(bezNip, Zlecenie(0), "ryczalt.jpk_brak_nip");

        var s = await SetupAsync();
        foreach (var zle in new[] { Zlecenie(5), Zlecenie(1, null, "2026-01-01", "2026-12-31"), Zlecenie(0, null, "2025-12-01", "2026-01-31"), Zlecenie(0, null), Zlecenie(0, 2026, "2026-01-01", "2026-01-31") })
        {
            await PostAsync(s, Jpk, zle, HttpStatusCode.BadRequest);
        }

        await BladAsync(s, Zlecenie(0), "ryczalt.jpk_pusta_ewidencja");
        await BladAsync(s, Zlecenie(1, 2027), "ryczalt.jpk_rok_trwa");
        await WpisAsync(s, "2026-10-10", ("12", "100.00"));
        await BladAsync(s, Zlecenie(2), "ryczalt.jpk_brak_zlozenia");
        await ZamknijAsync(s, 10);
        var otwarte = await PostAsync(s, Jpk, Zlecenie(1), HttpStatusCode.UnprocessableEntity);
        (otwarte.GetProperty("code").GetString(), otwarte.ToString().Contains("11, 12", StringComparison.Ordinal)).ShouldBe(("ryczalt.jpk_okres_otwarty", true));
    }

    [Fact]
    public async Task Plik_na_zadanie_ostrzega_o_otwartych_miesiacach_i_szkicach()
    {
        var s = await SetupAsync();
        var bledny = await WpisAsync(s, "2026-10-10", ("12", "100.00"), ("3", "50.00"));
        await PostAsync(s, $"{Ewidencja}/{bledny}/storno", new { data = "2026-11-05", uzasadnienie = "Pomyłka" }, HttpStatusCode.Created);
        await SzkicAsync(s, "2026-11-10", ("12", "7.00"));

        var wynik = await GenerujAsync(s, Zlecenie(0, null, "2026-10-01", "2026-11-30"));
        var plik = wynik.GetProperty("plik");
        (plik.GetProperty("kodSystemowy").GetString(), plik.GetProperty("rodzaj").GetString(), plik.GetProperty("liczbaWierszy").GetInt32()).ShouldBe(("JPK_EWP (4)", "EWP", 4));
        var ostrzezenia = Ostrzezenia(wynik);
        ostrzezenia.Count.ShouldBe(2);
        ostrzezenia[0].ShouldContain("10, 11");
        ostrzezenia[1].ShouldContain("miesiącach 11 ");
        (await WierszeAsync(s, wynik, "K_1", "K_3", "K_8", "K_9")).Select(w => string.Join('|', w)).ShouldBe(
            ["1|2026-10-10|100.00|12", "1|2026-10-10|50.00|3", "2|2026-11-05|-100.00|12", "2|2026-11-05|-50.00|3"]);

        // Okres na żądanie ogranicza zapisy według daty przychodu.
        (await WierszeAsync(s, await GenerujAsync(s, Zlecenie(0, null, "2026-10-01", "2026-10-31")), "K_1")).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Zlozenie_roczne_potem_korekta_a_otwarty_miesiac_blokuje_zatwierdzenie()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", ("12", "100.00"));
        await ZamknijAsync(s, 10, 11, 12);

        var roczny = await GenerujAsync(s, Zlecenie(1));
        Ostrzezenia(roczny).ShouldBeEmpty();
        var plik = $"{Pliki}/{Id(roczny.GetProperty("plik"))}";
        (await s.Api.GetJsonAsync($"{plik}/walidacja", s.Owner)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();
        await PostAsync(s, $"{Ewidencja}/okresy/2026/12/otworz", new { uzasadnienie = "Brakujący przychód" });
        (await PostAsync(s, $"{plik}/zatwierdz", null, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("ryczalt.jpk_okres_otwarty");

        await ZamknijAsync(s, 12);
        await PostAsync(s, $"{plik}/zatwierdz", null);
        await PostAsync(s, $"{plik}/oznacz-wyslany", new { dataWyslania = "2027-01-20", numerReferencyjny = "ref-1" });
        await BladAsync(s, Zlecenie(1), "ryczalt.jpk_juz_zlozony");
        (await GenerujAsync(s, Zlecenie(2))).GetProperty("plik").GetProperty("celZlozenia").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Numer_KSeF_nadany_po_zaksiegowaniu_trafia_do_pliku()
    {
        var s = await SetupAsync();
        var kontrahent = Id(await PostAsync(s, "/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, HttpStatusCode.Created));
        await PostAsync(s, "/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, HttpStatusCode.Created);
        var faktura = Id(await PostAsync(s, "/api/v1/faktury", new
        {
            dataWystawienia = "2026-12-18", dataSprzedazy = "2026-12-15", kontrahentId = kontrahent,
            pozycje = new[] { new { nazwa = "Programowanie", jednostka = "h", ilosc = "2", cenaJednostkowa = "100.00", stawkaVat = "23" } },
        }, HttpStatusCode.Created));
        await PostAsync(s, $"/api/v1/faktury/{faktura}/wystaw", null);
        await factory.DrainOutboxAsync();
        var wpis = (await s.Api.GetJsonAsync($"{Ewidencja}?rok=2026", s.Owner)).GetProperty("items").EnumerateArray().Single();
        await PostAsync(s, $"{Ewidencja}/zaksieguj", new { ids = new[] { Id(wpis) } });
        await PostAsync(s, $"{Ewidencja}/{Id(wpis)}/storno", new { data = "2026-12-20", uzasadnienie = "Pomyłka" }, HttpStatusCode.Created);

        // Numer z środowiska testowego nie może trafić do pliku dla urzędu.
        await PrzyjmijWKsefAsync(s, faktura, SrodowiskoKsef.Test);
        (await WierszeAsync(s, await GenerujAsync(s, Zlecenie(0)), "K_5")).ShouldAllBe(w => w[0] == null);
        await PrzyjmijWKsefAsync(s, faktura, SrodowiskoKsef.Produkcja);
        (await WierszeAsync(s, await GenerujAsync(s, Zlecenie(0)), "K_4", "K_5", "K_6", "K_7", "K_8")).Select(w => string.Join('|', w.Skip(1))).ShouldBe(
            [$"{NumerKsef}|PL|1234563218|200.00", $"{NumerKsef}|PL|1234563218|-200.00"]);
    }

    private async Task PrzyjmijWKsefAsync(Stan s, Guid faktura, SrodowiskoKsef srodowisko)
    {
        var ct = TestContext.Current.CancellationToken;
        var teraz = factory.TimeProvider.GetUtcNow();
        using var scope = factory.Services.CreateScope();
        var tenant = new TenantId(s.Tenant);
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(tenant, ct);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var sesja = SesjaKsef.Otworz(new SesjaKsefId(Guid.CreateVersion7()), tenant, srodowisko, $"SESJA-{srodowisko}", teraz.AddHours(1), teraz);
        var numer = (await s.Api.GetJsonAsync($"/api/v1/faktury/{faktura}", s.Owner)).GetProperty("data").GetProperty("numer").GetString()!;
        var w = WysylkaKsef.Zlec(
            new WysylkaKsefId(Guid.CreateVersion7()), tenant,
            new ZlecenieKsef(faktura, numer, new DateOnly(2026, 12, 18), "5260250274", srodowisko, new FormularzKsef("FA (3)", "1-0E", "FA"), PlikKsef.SkrotPliku([1]), 1, null), teraz);
        w.RozpocznijPrzesylanie(sesja, teraz);
        w.PotwierdzOdbior("FAKTURA", teraz, teraz);
        w.Przyjmij(NumerKsef, teraz, false, teraz).IsSuccess.ShouldBeTrue();
        db.AddRange(sesja, w);
        await db.SaveChangesAsync(ct);
    }

    [Fact]
    public async Task Termin_w_kalendarzu_od_pierwszego_roku_obowiazku_i_metadane()
    {
        var s = await SetupAsync();
        var metadane = await s.Api.GetJsonAsync(Metadane, s.Owner);
        metadane.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("podatnik.kasowyPit");
        metadane.ToString().ShouldNotContain("\"kpir.jpk.pole");
        async Task<List<string>> TerminyAsync(int rok) => [.. (await s.Api.GetJsonAsync($"/api/v1/kalendarz?dataOd={rok}-01-01&dataDo={rok}-12-31", s.Owner)).EnumerateArray()
            .Where(t => t.GetProperty("zrodlo").GetString() == "ryczalt-jpk").Select(t => t.GetProperty("data").GetString()!)];

        // Bez miesięcznego JPK_V7M obowiązek zaczyna się od ewidencji za 2027 r., a przy nim od 2026 r.
        (await TerminyAsync(2027)).ShouldBeEmpty();
        await PostAsync(s, "/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-10-01", wartosc = "CzynnyPodatnik" });
        await PostAsync(s, "/api/v1/firma/ustawienia-podatkowe/okres-vat", new { odDnia = "2026-10-01", wartosc = "Miesieczny" });
        (await TerminyAsync(2027)).ShouldBe(["2027-04-30"]);
    }

    [Fact]
    public async Task JPK_ST_ryczaltowca_to_wykaz_bez_odpisow()
    {
        var s = await SetupAsync();
        await PostAsync(s, "/api/v1/srodki-trwale", new
        {
            rodzaj = "SrodekTrwaly", numerInwentarzowy = "ST/1", nazwa = "Laptop", symbolKst = "487", dataNabycia = "2026-10-01", dataPrzyjecia = "2026-10-10", dataWprowadzenia = "2026-10-15",
            wartoscPoczatkowa = "4000.00", dowodNabycia = "FV 1/2026", metoda = "jednorazowa_niskocenna", sposobNabycia = "FakturaVat",
        }, HttpStatusCode.Created);
        var wynik = await PostAsync(s, "/api/v1/jpk/st", Zlecenie(0), HttpStatusCode.Created);
        Ostrzezenia(wynik).ShouldBeEmpty();
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"{Pliki}/{Id(wynik.GetProperty("plik"))}/plik", null, s.Owner);
        var jpk = XDocument.Parse(await plik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Root!;
        var ns = jpk.Name.Namespace;
        (jpk.Element(ns + "PKPIR"), jpk.Element(ns + "EWP")?.Element(ns + "Wiersz")?.Element(ns + "F_7")?.Value).ShouldBe((null, "Laptop"));
    }
}
