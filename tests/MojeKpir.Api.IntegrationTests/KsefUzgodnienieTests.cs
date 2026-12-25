using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Ksef;
using MojeKpir.Infrastructure.Ksef;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

public sealed class KsefUzgodnienieFactory : KsefFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ksef:PobieranieWlaczone"] = "true", ["Ksef:Pobieranie:RozmiarStrony"] = "10", ["Ksef:Pobieranie:MaksPlikow"] = "40",
        }));
    }
}

/// <summary>Etap 06c-3 (ADR-101): uzgodnienie faktur z KSeF z programem. Wyłącznie symulator — nic nie wychodzi do sieci.</summary>
public sealed class KsefUzgodnienieTests(KsefUzgodnienieFactory factory) : KsefScenariusze(factory), IClassFixture<KsefUzgodnienieFactory>
{
    private const string Uzgodnienie = "/api/v1/ksef/uzgodnienie";
    private const string Zakupy = "/api/v1/ksef/zakupy";
    private const string Sprzedaz = "/api/v1/ksef/sprzedaz/import";
    private const string Okres = "od=2026-12-01&do=2026-12-31";
    private const string Dostawca = "5265877635";
    private const string Klient = "1234563218";

    private DateTimeOffset Teraz => Fabryka.TimeProvider.GetUtcNow();

    private string Dzis => Teraz.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Minimalna faktura w postaci, którą zna symulator listy KSeF.</summary>
    private static byte[] Xml(string sprzedawca, string? nabywca, string numer, string data, string netto = "100.00", string vat = "23.00", string brutto = "123.00") => Encoding.UTF8.GetBytes($"""
        <Faktura xmlns="http://crd.gov.pl/wzor/2025/06/25/13775/">
          <Naglowek><KodFormularza kodSystemowy="FA (3)" wersjaSchemy="1-0E">FA</KodFormularza><WariantFormularza>3</WariantFormularza><DataWytworzeniaFa>2026-12-20T10:00:00Z</DataWytworzeniaFa></Naglowek>
          <Podmiot1><DaneIdentyfikacyjne><NIP>{sprzedawca}</NIP><Nazwa>Sprzedawca</Nazwa></DaneIdentyfikacyjne><Adres><KodKraju>PL</KodKraju><AdresL1>Długa 5</AdresL1></Adres></Podmiot1>
          <Podmiot2><DaneIdentyfikacyjne>{(nabywca is null ? "<BrakID>1</BrakID>" : $"<NIP>{nabywca}</NIP>")}<Nazwa>Nabywca</Nazwa></DaneIdentyfikacyjne><JST>2</JST><GV>2</GV></Podmiot2>
          <Fa><KodWaluty>PLN</KodWaluty><P_1>{data}</P_1><P_2>{numer}</P_2><P_13_1>{netto}</P_13_1><P_14_1>{vat}</P_14_1><P_15>{brutto}</P_15>
            <Adnotacje><P_16>2</P_16><P_17>2</P_17><P_18>2</P_18><P_18A>2</P_18A><Zwolnienie><P_19N>1</P_19N></Zwolnienie><NoweSrodkiTransportu><P_22N>1</P_22N></NoweSrodkiTransportu>
              <P_23>2</P_23><PMarzy><P_PMarzyN>1</P_PMarzyN></PMarzy></Adnotacje>
            <RodzajFaktury>VAT</RodzajFaktury>
            <FaWiersz><NrWierszaFa>1</NrWierszaFa><P_7>Hosting</P_7><P_8A>szt.</P_8A><P_8B>1</P_8B><P_9A>{netto}</P_9A><P_11>{netto}</P_11><P_12>23</P_12></FaWiersz></Fa>
        </Faktura>
        """);

    private ZakupAtrapy DodajZakup(Firma s, string numer, string netto = "100.00", string vat = "23.00", string brutto = "123.00") =>
        Fabryka.Serwer.DodajZakup(Xml(Dostawca, s.Nip, numer, "2026-12-10", netto, vat, brutto), Teraz.AddHours(-1));

    private async Task ImportAsync(TimeSpan? po = null)
    {
        Fabryka.TimeProvider.Advance(po ?? TimeSpan.FromMinutes(4));
        await Fabryka.Services.CreateScope().ServiceProvider.GetRequiredService<KsefZakupyJobRunner>().RunOnceAsync(Ct);
    }

    private async Task<Firma> FirmaZListamiAsync(string srodowisko = "Test")
    {
        var s = await FirmaAsync(srodowisko);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Zakupy}/import", new { automatyczny = false, odDnia = "2026-12-01", interwalMinut = 60, domyslnaKategoria = "uslugi_obce" }, s.Token));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Sprzedaz, new { automatyczny = false, odDnia = "2026-12-01", interwalMinut = 60 }, s.Token));
        return s;
    }

    private async Task PobierzListyAsync(Firma s)
    {
        await BodyAsync(await s.Api.PostAsync($"{Zakupy}/import/uruchom", null, s.Token));
        await BodyAsync(await s.Api.PostAsync($"{Sprzedaz}/uruchom", null, s.Token));
        await ImportAsync();
    }

    private static async Task<List<JsonElement>> RozniceAsync(Firma s, string filtr = "", string okres = Okres, string? token = null) =>
        [.. (await s.Api.GetJsonAsync($"{Uzgodnienie}?{okres}&limit=100{filtr}", token ?? s.Token)).GetProperty("items").EnumerateArray()];

    private static async Task<List<string?>> RegulyAsync(Firma s, string filtr = "", string okres = Okres) => [.. (await RozniceAsync(s, filtr, okres)).Select(r => Tekst(r, "regula")).Order()];

    private static async Task<JsonElement> PodsumowanieAsync(Firma s, string okres = Okres) => await s.Api.GetJsonAsync($"{Uzgodnienie}/podsumowanie?{okres}", s.Token);

    private static async Task<Guid> ZakupAsync(Firma s, string numer, string netto = "100.00", string nip = Dostawca, string data = "2026-12-10", string? numerKsef = null) =>
        Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = numer, dataWystawienia = data, numerKsef, dostawca = new { nazwa = "Dostawca", nip, kodKraju = "PL", adresL1 = "Długa 5" },
            pozycje = new[] { new { opis = "Hosting", kategoria = "uslugi_obce", netto, stawkaVat = "23" } },
        }, s.Token), HttpStatusCode.Created));

    private static async Task<Guid> ImportujAsync(Firma s, string numer) =>
        (await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{await ZakupKsefAsync(s, numer)}/importuj", new { }, s.Token))).GetProperty("dokumentId").GetGuid();

    private static async Task<Guid> ZakupKsefAsync(Firma s, string numer) =>
        Id((await s.Api.GetJsonAsync($"{Zakupy}?fraza={Uri.EscapeDataString(numer)}", s.Token)).GetProperty("items").EnumerateArray().Single());

    private static async Task<string> NumerAsync(Firma s, Guid faktura) => Tekst((await s.Api.GetJsonAsync($"{Faktury}/{faktura}", s.Token)).GetProperty("data"), "numer")!;

    [Fact]
    public async Task Sprzedaz_od_nieprzeslanej_do_zgodnej_bez_i_z_lista_ksef()
    {
        var s = await FirmaZListamiAsync();
        var faktura = await FakturaAsync(s);
        var r = (await RozniceAsync(s)).ShouldHaveSingleItem();
        (Tekst(r, "regula"), Tekst(r, "waga"), Tekst(r, "stan"), Tekst(r, "strona"), Tekst(r, "kwota")).ShouldBe(("sprzedaz_nieprzeslana", "Ostrzezenie", "Otwarta", "Sprzedaz", "246.00"));
        Tekst(r, "id").ShouldBe($"sprzedaz_nieprzeslana~f-{faktura:N}");
        r.GetProperty("odnosniki").EnumerateArray().Select(o => Tekst(o, "link")).ShouldBe([$"/faktury/{faktura}"]);
        var p = await PodsumowanieAsync(s);
        (Tekst(p, "stan"), p.GetProperty("sprzedaz").GetProperty("kompletneDo").ValueKind).ShouldBe(("Roznice", JsonValueKind.Null));
        p.GetProperty("sprzedaz").GetProperty("uwagi")[0].GetString()!.ShouldContain("Nie pobrano jeszcze listy sprzedaży");

        await ZlecAsync(s, faktura);
        (await RegulyAsync(s)).ShouldBe(["sprzedaz_w_drodze"]);
        await PrzebiegAsync();
        await PrzebiegAsync();
        (await RozniceAsync(s)).ShouldBeEmpty();
        Tekst(await PodsumowanieAsync(s), "stan").ShouldBe("Niepelne", "bez listy z KSeF brak różnic nie znaczy, że wszystko się zgadza");

        await PobierzListyAsync(s);
        (await RozniceAsync(s)).ShouldBeEmpty();
        p = await PodsumowanieAsync(s);
        (Tekst(p, "stan"), p.GetProperty("sprzedaz").GetProperty("wProgramie").GetInt32(), p.GetProperty("sprzedaz").GetProperty("wKsef").GetInt32()).ShouldBe(("Zgodne", 1, 1));
        p.GetProperty("sprzedaz").GetProperty("kompletneDo").GetDateTimeOffset().ShouldBe(Teraz, TimeSpan.FromSeconds(1));

        // Koniec okresu za nami, a lista stara: uzgodnienie mówi, na kiedy jest aktualna.
        Fabryka.TimeProvider.Advance(TimeSpan.FromDays(3));
        Tekst(await PodsumowanieAsync(s), "stan").ShouldBe("Niepelne");
    }

    [Fact]
    public async Task Odrzucona_poza_programem_nieznana_i_roznice_danych()
    {
        var s = await FirmaZListamiAsync();
        var odrzucona = await FakturaAsync(s);
        var numer = await NumerAsync(s, odrzucona);
        Fabryka.Serwer.KodFaktury = n => n == numer ? 450 : null;
        try
        {
            await ZlecAsync(s, odrzucona);
            await PrzebiegAsync();
            await PrzebiegAsync();
        }
        finally
        {
            Fabryka.Serwer.KodFaktury = null;
        }

        (await RegulyAsync(s)).ShouldBe(["sprzedaz_odrzucona"]);

        // Ta sama faktura przesłana innym programem: nie wolno wysyłać jej drugi raz, a dane się różnią.
        Fabryka.Serwer.DodajZakup(Xml(s.Nip, Dostawca, numer, "2026-12-19", "200.00", "46.00", "250.00"), Teraz);
        Fabryka.Serwer.DodajZakup(Xml(s.Nip, null, "OBCA/1", "2026-12-15"), Teraz);
        await PobierzListyAsync(s);
        (await RegulyAsync(s)).ShouldBe(["sprzedaz_data", "sprzedaz_kwota", "sprzedaz_nabywca", "sprzedaz_nieznana", "sprzedaz_poza_programem"]);
        var kwota = (await RozniceAsync(s, "&regula=sprzedaz_kwota")).ShouldHaveSingleItem();
        var w = kwota.GetProperty("wartosci").EnumerateArray().ShouldHaveSingleItem();
        (Tekst(w, "pole"), Tekst(w, "typ"), Tekst(w, "program"), Tekst(w, "ksef")).ShouldBe(("brutto", "money", "246.00", "250.00"));
        Tekst(kwota, "opis")!.ShouldContain("Kwota brutto");
        var nieznana = (await RozniceAsync(s, "&regula=sprzedaz_nieznana")).ShouldHaveSingleItem();
        (Tekst(nieznana, "numer"), nieznana.GetProperty("odnosniki").GetArrayLength()).ShouldBe(("OBCA/1", 0));

        // Różnicę widać w okresie każdej ze stron, a szczegóły nie zależą od okresu.
        (await RegulyAsync(s, okres: "od=2026-12-19&do=2026-12-19")).ShouldContain("sprzedaz_data");
        var data = (await RozniceAsync(s, "&regula=sprzedaz_data")).Single();
        (await s.Api.GetJsonAsync($"{Uzgodnienie}/{Tekst(data, "id")}", s.Token)).GetProperty("data").GetProperty("odcisk").GetString().ShouldBe(Tekst(data, "odcisk"));
        (await RozniceAsync(s, "&strona=Zakupy")).ShouldBeEmpty();
        (await s.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/zakupy", s.Token)).ShouldBe(HttpStatusCode.OK);
        (await s.Api.GetJsonAsync("/api/v1/zakupy", s.Token)).GetProperty("items").GetArrayLength().ShouldBe(0, "lista sprzedaży nie tworzy dokumentów");
    }

    [Fact]
    public async Task Ten_sam_numer_ksef_a_inny_numer_faktury()
    {
        var s = await FirmaZListamiAsync();
        await ZlecAsync(s, await FakturaAsync(s));
        await PrzebiegAsync();
        await PrzebiegAsync();
        lock (Fabryka.Serwer.Zakupy)
        {
            var i = Fabryka.Serwer.Zakupy.FindIndex(z => z.Sprzedawca == s.Nip);
            Fabryka.Serwer.Zakupy[i] = Fabryka.Serwer.Zakupy[i] with { Numer = "INNY/1" };
        }

        await PobierzListyAsync(s);
        var r = (await RozniceAsync(s)).ShouldHaveSingleItem();
        (Tekst(r, "regula"), Tekst(r.GetProperty("wartosci")[0], "ksef")).ShouldBe(("sprzedaz_numer", "INNY/1"));
    }

    [Fact]
    public async Task Produkcja_przyjeta_bez_wpisu_na_liscie_i_bez_numeru_w_vat()
    {
        var s = await FirmaZListamiAsync("Produkcja");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, s.Token));
        var faktura = await FakturaAsync(s);
        await Fabryka.DrainOutboxAsync();
        await ZlecAsync(s, faktura);
        await PrzebiegAsync();
        await PrzebiegAsync();
        var bezNumeru = (await RozniceAsync(s, "&regula=sprzedaz_numer_w_vat")).ShouldHaveSingleItem();
        Tekst(bezNumeru, "waga").ShouldBe("Blad");
        await Fabryka.DrainOutboxAsync();
        (await RozniceAsync(s)).ShouldBeEmpty("numer trafił do ewidencji VAT");

        // KSeF „zgubił” fakturę: różnica dopiero, gdy lista z zapasem obejmuje dzień nadania numeru.
        lock (Fabryka.Serwer.Zakupy)
        {
            Fabryka.Serwer.Zakupy.RemoveAll(z => z.Sprzedawca == s.Nip);
        }

        await PobierzListyAsync(s);
        (await RozniceAsync(s)).ShouldBeEmpty();
        await BodyAsync(await s.Api.PostAsync($"{Sprzedaz}/uruchom", null, s.Token));
        await ImportAsync(TimeSpan.FromHours(30));
        (await RegulyAsync(s)).ShouldBe(["sprzedaz_brak_na_liscie"]);
    }

    [Fact]
    public async Task Wysylka_wstrzymana_nabywca_bez_nip_i_faktura_sprzed_obowiazku()
    {
        var s = await FirmaZListamiAsync();
        async Task<Guid> WystawAsync(object naglowek)
        {
            var id = Id(await BodyAsync(await s.Api.PostAsync(Faktury, naglowek, s.Token), HttpStatusCode.Created));
            await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wystaw", null, s.Token));
            return id;
        }

        var osoba = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Jan Kowalski", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, s.Token), HttpStatusCode.Created));
        object[] pozycje = [new { nazwa = "Usługa", jednostka = "szt", ilosc = "1", cenaJednostkowa = "100", stawkaVat = "23" }];
        await WystawAsync(new { dataWystawienia = "2026-01-15", dataSprzedazy = "2026-01-15", kontrahentId = s.Kontrahent, pozycje });
        await WystawAsync(new { dataWystawienia = Dzis, dataSprzedazy = Dzis, kontrahentId = osoba, pozycje });
        (await RozniceAsync(s, okres: "od=2026-01-01&do=2026-01-31")).ShouldBeEmpty("przed wejściem obowiązku w życie nic nie trzeba przesyłać");
        var bezNip = (await RozniceAsync(s)).ShouldHaveSingleItem();
        (Tekst(bezNip, "waga"), Tekst(bezNip, "coZrobic")!.Contains("nie ma NIP", StringComparison.Ordinal)).ShouldBe(("Informacja", true));

        await ZlecAsync(s, await FakturaAsync(s));
        Fabryka.Siec.Przed = r => r.RequestUri!.AbsolutePath.EndsWith("sessions/online", StringComparison.Ordinal) ? Stan(HttpStatusCode.InternalServerError) : null;
        try
        {
            for (var i = 0; i < 5; i++)
            {
                await PrzebiegAsync(TimeSpan.FromHours(2));
            }
        }
        finally
        {
            Fabryka.Siec.Przed = null;
        }

        (await RegulyAsync(s, "&waga=Blad")).ShouldBe(["sprzedaz_wstrzymana"]);
    }

    [Fact]
    public async Task Zakupy_od_wykrycia_do_zgodnosci_i_duplikat()
    {
        var s = await FirmaZListamiAsync("Produkcja");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, s.Token));
        var zKsef = DodajZakup(s, "FS/1");
        DodajZakup(s, "FS/PRYWATNA");
        await PobierzListyAsync(s);
        (await RegulyAsync(s)).ShouldBe(["zakup_niezaimportowany", "zakup_niezaimportowany"]);
        await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{await ZakupKsefAsync(s, "FS/PRYWATNA")}/pomin", new { powod = "Prywatne" }, s.Token));
        var pominieta = (await RozniceAsync(s, "&waga=Informacja")).ShouldHaveSingleItem();
        (Tekst(pominieta, "regula"), Tekst(pominieta, "opis")).ShouldBe(("zakup_pominiety", "Powód pominięcia: Prywatne"));

        var dokument = await ImportujAsync(s, "FS/1");
        (await RegulyAsync(s, "&waga=Blad")).ShouldBe(["zakup_szkic"]);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{dokument}/zatwierdz", new { }, s.Token));
        (await RozniceAsync(s, "&waga=Blad")).ShouldBeEmpty();

        // Ta sama faktura wprowadzona jeszcze raz ręcznie.
        var drugi = await ZakupAsync(s, "fs / 1");
        var duplikat = (await RozniceAsync(s, "&waga=Blad")).ShouldHaveSingleItem();
        Tekst(duplikat, "regula").ShouldBe("zakup_duplikat");
        duplikat.GetProperty("odnosniki").EnumerateArray().Select(o => Tekst(o, "link")).ShouldBe([$"/ksef/zakupy/{await ZakupKsefAsync(s, "FS/1")}", $"/zakupy/{dokument}", $"/zakupy/{drugi}"]);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/zakupy/{drugi}", s.Token)).ShouldBe(HttpStatusCode.NoContent);
        (await RozniceAsync(s, "&waga=Blad")).ShouldBeEmpty();
        Tekst((await s.Api.GetJsonAsync($"/api/v1/zakupy/{dokument}", s.Token)).GetProperty("data"), "numerKsef").ShouldBe(zKsef.NumerKsef);

        // Numer przepisany z błędem: zgłaszamy tylko dokument z dni, które lista na pewno obejmuje.
        await ZakupAsync(s, "FS/INNA", nip: Klient, numerKsef: "5265877635-20250826-0100001AF629-AF");
        await ZakupAsync(s, "FS/SWIEZA", nip: Klient, data: Dzis, numerKsef: "9999999999-20250826-0100001AF629-AF");
        Tekst((await RozniceAsync(s, "&regula=zakup_numer_nieznany")).ShouldHaveSingleItem(), "numer").ShouldBe("FS/INNA");
    }

    [Fact]
    public async Task Zakup_ktorego_nie_udalo_sie_zaksiegowac()
    {
        var s = await FirmaZListamiAsync("Produkcja");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, s.Token));
        DodajZakup(s, "FS/60");
        await PobierzListyAsync(s);
        var dokument = await ImportujAsync(s, "FS/60");
        await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/okresy/2026/12/zamknij", null, s.Token));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{dokument}/zatwierdz", new { }, s.Token));
        await Fabryka.DrainOutboxAsync();
        var r = (await RozniceAsync(s, "&waga=Blad")).ShouldHaveSingleItem();
        (Tekst(r, "regula"), Tekst(r, "opis")!.StartsWith("Kod przyczyny: ", StringComparison.Ordinal)).ShouldBe(("zakup_niezaksiegowany", true));
    }

    [Fact]
    public async Task Propozycja_powiazania_nigdy_automatycznie_i_reczne_powiazanie()
    {
        var s = await FirmaZListamiAsync("Produkcja");
        var pewny = await ZakupAsync(s, "fs 9 / 2026", netto: "90.00");
        var niepewny = await ZakupAsync(s, "FS-10-2026", data: "2026-12-11");
        DodajZakup(s, "FS 9 / 2026");
        DodajZakup(s, "FS/10/2026");
        await PobierzListyAsync(s);
        var propozycje = await RozniceAsync(s);
        propozycje.ShouldAllBe(p => Tekst(p, "regula") == "zakup_do_powiazania");
        propozycje.Select(p => p.GetProperty("dokumentId").GetGuid()).ShouldBe([pewny, niepewny], ignoreOrder: true);
        var p10 = propozycje.Single(p => Tekst(p, "numer") == "FS/10/2026");
        Tekst(p10, "coZrobic")!.ShouldContain("może być ta sama");
        Tekst(await FakturaKsefAsync(s, "FS/10/2026"), "status").ShouldBe("Wykryta", "samo uzgodnienie niczego nie wiąże");

        var ksef = await ZakupKsefAsync(s, "FS/10/2026");
        await KodAsync(await s.Api.PostAsync($"{Zakupy}/{ksef}/powiaz", new { dokumentId = Guid.CreateVersion7() }, s.Token), HttpStatusCode.BadRequest, "ksef.powiazanie_dokument");
        var akcje = (await s.Api.GetJsonAsync($"{Uzgodnienie}/{Tekst(p10, "id")}", s.Token)).GetProperty("_actions").EnumerateArray().Select(a => Tekst(a, "id")).ToList();
        akcje.ShouldBe(["powiaz", "wyjasnij", "cofnij"], ignoreOrder: true);
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{ksef}/powiaz", new { dokumentId = niepewny }, s.Token)), "status").ShouldBe("Zaimportowana");
        await KodAsync(await s.Api.PostAsync($"{Zakupy}/{ksef}/powiaz", new { dokumentId = niepewny }, s.Token), HttpStatusCode.Conflict, "ksef.zakup_zaimportowany");
        await KodAsync(await s.Api.PostAsync($"{Zakupy}/{await ZakupKsefAsync(s, "FS 9 / 2026")}/powiaz", new { dokumentId = niepewny }, s.Token), HttpStatusCode.Conflict, "ksef.powiazanie_zajete");
        await ImportujAsync(s, "FS 9 / 2026");

        // Po powiązaniu różnice danych zostają widoczne, a dokumenty są nietknięte.
        (await RegulyAsync(s)).ShouldBe(["zakup_bez_numeru_ksef", "zakup_bez_numeru_ksef", "zakup_data", "zakup_kwota", "zakup_sprzedawca", "zakup_szkic", "zakup_szkic"]);
        var kwota = (await RozniceAsync(s, "&regula=zakup_kwota")).Single().GetProperty("wartosci").EnumerateArray().Select(w => (Tekst(w, "pole"), Tekst(w, "program"), Tekst(w, "ksef")));
        kwota.ShouldBe([("brutto", "110.70", "123.00"), ("vat_pln", "20.70", "23.00")]);
        (await s.Api.GetJsonAsync($"/api/v1/zakupy/{niepewny}", s.Token)).GetProperty("data").GetProperty("numerKsef").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static async Task<JsonElement> FakturaKsefAsync(Firma s, string numer) => (await s.Api.GetJsonAsync($"{Zakupy}/{await ZakupKsefAsync(s, numer)}", s.Token)).GetProperty("data");

    [Fact]
    public async Task Wyjasnienie_cofniecie_zmiana_danych_historia_i_kopia()
    {
        var s = await FirmaZListamiAsync();
        var dokument = await ZakupAsync(s, "FS/20", netto: "99.00");
        DodajZakup(s, "FS/20");
        await PobierzListyAsync(s);
        await ImportujAsync(s, "FS/20");
        var r = (await RozniceAsync(s, "&regula=zakup_kwota")).Single();
        var url = $"{Uzgodnienie}/{Tekst(r, "id")}";
        await KodAsync(await s.Api.PostAsync($"{url}/wyjasnij", new { uzasadnienie = " " }, s.Token), HttpStatusCode.BadRequest, "ksef.roznica_uzasadnienie");
        await KodAsync(await s.Api.PostAsync($"{url}/wyjasnij", new { uzasadnienie = "Rabat", odcisk = "stary" }, s.Token), HttpStatusCode.Conflict, "ksef.roznica_zmieniona");
        await KodAsync(await s.Api.PostAsync($"{url}/cofnij", null, s.Token), HttpStatusCode.Conflict, "ksef.roznica_nie_wyjasniona");
        var wyjasniona = await BodyAsync(await s.Api.PostAsync($"{url}/wyjasnij", new { uzasadnienie = "Rabat po fakturze", odcisk = Tekst(r, "odcisk") }, s.Token));
        Tekst(wyjasniona, "stan").ShouldBe("Wyjasniona");
        await KodAsync(await s.Api.PostAsync($"{url}/wyjasnij", new { uzasadnienie = "Drugi raz" }, s.Token), HttpStatusCode.Conflict, "ksef.roznica_wyjasniona");
        (await RegulyAsync(s, "&stan=Otwarta")).ShouldBe(["zakup_szkic"]);
        (await PodsumowanieAsync(s)).GetProperty("zakupy").GetProperty("wyjasnione").GetInt32().ShouldBe(1);

        await BodyAsync(await s.Api.PostAsync($"{url}/cofnij", null, s.Token));
        await BodyAsync(await s.Api.PostAsync($"{url}/wyjasnij", new { uzasadnienie = "Jednak rabat" }, s.Token));

        // Zmiana kwoty na dokumencie unieważnia wyjaśnienie, bo dotyczyło innych wartości.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/zakupy/{dokument}", new
        {
            numerObcy = "FS/20", dataWystawienia = "2026-12-10", dostawca = new { nazwa = "Dostawca", nip = Dostawca, kodKraju = "PL", adresL1 = "Długa 5" },
            pozycje = new[] { new { opis = "Hosting", kategoria = "uslugi_obce", netto = "98.00", stawkaVat = "23" } },
        }, s.Token));
        var zmieniona = (await s.Api.GetJsonAsync(url, s.Token)).GetProperty("data");
        (Tekst(zmieniona, "stan"), zmieniona.GetProperty("zmieniona").GetBoolean(), zmieniona.GetProperty("historia").GetArrayLength()).ShouldBe(("Otwarta", true, 2));
        var ponownie = await BodyAsync(await s.Api.PostAsync($"{url}/wyjasnij", new { uzasadnienie = "Nowa kwota też jest dobra" }, s.Token));
        (Tekst(ponownie, "stan"), ponownie.GetProperty("historia").GetArrayLength()).ShouldBe(("Wyjasniona", 3));

        await using (var db = await BazaAsync(s))
        {
            foreach (var sql in new[] { "UPDATE ksef_wyjasnienia SET uzasadnienie = 'x'", "DELETE FROM ksef_wyjasnienia", "UPDATE ksef_wyjasnienia SET cofnieto_o = NULL WHERE cofnieto_o IS NOT NULL" })
            {
                await using var cmd = new NpgsqlCommand(sql, db);
                (await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(Ct))).SqlState.ShouldBe("42501", sql);
            }

            await using var audyt = new NpgsqlCommand("SELECT count(*) FROM audit_entries WHERE resource_type = 'ksef-roznica'", db);
            ((long)(await audyt.ExecuteScalarAsync(Ct))!).ShouldBeGreaterThanOrEqualTo(4);
        }

        const string haslo = "bardzo-dlugie-haslo-testowe-1";
        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo }, s.Token), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Token, "Docelowa");
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Token);
        using var form = new MultipartFormDataContent { { new StringContent(haslo), "haslo" }, { new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(Ct)), "plik", "kopia.mkbk" } };
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());

        // Odtworzona firma nie ma połączenia, a uzgodnienie bez połączenia dotyczy produkcji — dopiero połączenie z tym samym środowiskiem pokazuje te dane.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Polaczenie, new { srodowisko = "Test", metoda = "Token", token = Token }, docelowy));
        var odtworzona = (await RozniceAsync(s, "&regula=zakup_kwota", token: docelowy)).ShouldHaveSingleItem();
        (Tekst(odtworzona, "stan"), odtworzona.GetProperty("historia").GetArrayLength()).ShouldBe(("Wyjasniona", 3));
    }

    [Fact]
    public async Task Lista_sprzedazy_domyslnie_wylaczona_limit_wspolny_i_ta_sama_zapora()
    {
        var s = await FirmaAsync();
        var stan = await s.Api.GetJsonAsync(Sprzedaz, s.Token);
        (stan.GetProperty("data").GetProperty("automatyczny").GetBoolean(), stan.GetProperty("data").GetProperty("nastepnyO").ValueKind, Tekst(stan.GetProperty("data"), "zakres"))
            .ShouldBe((false, JsonValueKind.Null, "Sprzedaz"));
        stan.GetProperty("_actions").EnumerateArray().Select(a => Tekst(a, "href")).ShouldBe([$"{Sprzedaz}/uruchom", Sprzedaz], ignoreOrder: true);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Put, Sprzedaz, new { automatyczny = true, odDnia = "2026-12-01", interwalMinut = 5 }, s.Token), HttpStatusCode.BadRequest, "ksef.import_interwal");
        await BodyAsync(await s.Api.PostAsync($"{Sprzedaz}/uruchom", null, s.Token));
        await BodyAsync(await s.Api.PostAsync($"{Zakupy}/import/uruchom", null, s.Token));

        // Odmowa przy pierwszej liście: druga w tym przebiegu nie wysyła już żadnego żądania.
        var zapytania = 0;
        Fabryka.Siec.Przed = r =>
        {
            if (!r.RequestUri!.AbsolutePath.EndsWith("/invoices/query/metadata", StringComparison.Ordinal))
            {
                return null;
            }

            zapytania++;
            var odp = Stan(HttpStatusCode.TooManyRequests, """{"title":"Too Many Requests"}""");
            odp.Headers.RetryAfter = new(TimeSpan.FromMinutes(30));
            return odp;
        };
        try
        {
            await ImportAsync();
            await ImportAsync();
            zapytania.ShouldBe(1);
        }
        finally
        {
            Fabryka.Siec.Przed = null;
        }

        await ImportAsync(TimeSpan.FromMinutes(31));
        await ImportAsync();
        (await s.Api.GetJsonAsync(Sprzedaz, s.Token)).GetProperty("data").GetProperty("kompletnyO").ValueKind.ShouldBe(JsonValueKind.String);
        (await s.Api.GetJsonAsync($"{Zakupy}/import", s.Token)).GetProperty("data").GetProperty("kompletnyO").ValueKind.ShouldBe(JsonValueKind.String);
        (await s.Api.GetJsonAsync("/api/v1/powiadomienia", s.Token)).GetRawText().ShouldNotContain("/ksef/zakupy");
    }

    [Fact]
    public async Task Raport_i_pozycja_w_kalendarzu_przed_terminem_jpk()
    {
        var s = await FirmaZListamiAsync();
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, s.Token));
        await FakturaAsync(s);
        DodajZakup(s, "FS/30");
        await PobierzListyAsync(s);
        var parametry = new { od = "2026-12-01", @do = "2026-12-31", strona = "Zakupy" };
        var raport = await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/ksef.uzgodnienie/wykonaj", new { parametry }, s.Token));
        raport.ToString().ShouldContain("FS/30");
        raport.ToString().ShouldContain("Faktura z KSeF bez dokumentu zakupu");
        raport.ToString().ShouldNotContain("Faktura nieprzesłana");
        (await s.Api.PostAsync("/api/v1/raporty/ksef.uzgodnienie/wykonaj", new { parametry = new { od = "2024-01-01", @do = "2026-12-31" } }, s.Token)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Termin JPK za grudzień to 25 stycznia 2027 (poniedziałek); pięć dni roboczych wcześniej — 18 stycznia.
        var wpis = (await s.Api.GetJsonAsync("/api/v1/kalendarz?dataOd=2027-01-01&dataDo=2027-01-31", s.Token)).ToString();
        wpis.ShouldContain("Uzgodnij z KSeF faktury za 2026-12");
        wpis.ShouldContain("/ksef/uzgodnienie/miesiac/2026-12");
        wpis.ShouldContain("2027-01-18");
        (await s.Api.GetJsonAsync("/api/v1/kalendarz?dataOd=2027-01-01&dataDo=2027-01-31", s.Obcy)).ToString().ShouldNotContain("Uzgodnij z KSeF");
    }

    [Fact]
    public async Task Authz_obca_firma_walidacja_i_stronicowanie()
    {
        var s = await FirmaZListamiAsync();
        DodajZakup(s, "FS/40");
        DodajZakup(s, "FS/41");
        await PobierzListyAsync(s);
        var id = Tekst((await RozniceAsync(s))[0], "id");
        var ksef = await ZakupKsefAsync(s, "FS/40");
        string[] odczyty = [$"{Uzgodnienie}?{Okres}", $"{Uzgodnienie}/podsumowanie?{Okres}", $"{Uzgodnienie}/metadane", $"{Uzgodnienie}/metadane-listy", $"{Uzgodnienie}/{id}", Sprzedaz];
        (HttpMethod, string, object?)[] zapisy =
        [
            (HttpMethod.Post, $"{Uzgodnienie}/{id}/wyjasnij", new { uzasadnienie = "x" }), (HttpMethod.Post, $"{Uzgodnienie}/{id}/cofnij", null),
            (HttpMethod.Post, $"{Zakupy}/{ksef}/powiaz", new { dokumentId = Guid.CreateVersion7() }), (HttpMethod.Put, Sprzedaz, new { automatyczny = false, odDnia = "2026-12-01", interwalMinut = 60 }),
            (HttpMethod.Post, $"{Sprzedaz}/uruchom", null),
        ];
        foreach (var url in odczyty)
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Podglad)).ShouldBe(HttpStatusCode.OK, url);
        }

        foreach (var (metoda, url, tresc) in zapisy)
        {
            (await s.Api.StatusOfAsync(metoda, url, string.Empty, tresc)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Podglad, tresc)).ShouldBe(HttpStatusCode.Forbidden, url);
            if (url.Contains(id!, StringComparison.Ordinal) || url.Contains(ksef.ToString(), StringComparison.Ordinal))
            {
                (await s.Api.StatusOfAsync(metoda, url, s.Obcy, tresc)).ShouldBe(HttpStatusCode.NotFound, url);
            }
        }

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Uzgodnienie}/{id}", s.Obcy)).ShouldBe(HttpStatusCode.NotFound);
        (await RozniceAsync(s, token: s.Obcy)).ShouldBeEmpty();
        foreach (var zly in new[] { "x", "zakup_niezaimportowany~k-1", "nie_ma~k-00000000000000000000000000000001", $"{id}-x", "zakup_niezaimportowany~q-00000000000000000000000000000001" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Uzgodnienie}/{zly}", s.Token)).ShouldBe(HttpStatusCode.NotFound, zly);
        }

        foreach (var zly in new[] { "od=2026-12-31&do=2026-12-01", "od=2024-01-01&do=2026-12-01", "od=2026-12-01", $"{Okres}&strona=x", $"{Okres}&stan=x", $"{Okres}&waga=x", $"{Okres}&cursor=x" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Uzgodnienie}?{zly}", s.Token)).ShouldBe(HttpStatusCode.BadRequest, zly);
        }

        var pierwsza = await s.Api.GetJsonAsync($"{Uzgodnienie}?{Okres}&limit=1", s.Token);
        var druga = await s.Api.GetJsonAsync($"{Uzgodnienie}?{Okres}&limit=1&cursor={Uri.EscapeDataString(Tekst(pierwsza, "nextCursor")!)}", s.Token);
        Tekst(druga.GetProperty("items")[0], "id").ShouldNotBe(Tekst(pierwsza.GetProperty("items")[0], "id"));
        druga.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Strony_wymagaja_wlasnych_uprawnien()
    {
        var s = await FirmaZListamiAsync();
        await FakturaAsync(s);
        DodajZakup(s, "FS/50");
        await PobierzListyAsync(s);
        async Task<string> RolaAsync(params string[] uprawnienia)
        {
            var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(Fabryka, s.Token, s.TenantId);
            var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "KSeF " + Guid.CreateVersion7(), uprawnienia }, s.Token), HttpStatusCode.Created));
            (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Token)).ShouldBe(HttpStatusCode.NoContent);
            return czlonek.AccessToken;
        }

        var zakupy = await RolaAsync("ksef.odczyt", "zakupy.odczyt");
        (await RozniceAsync(s, token: zakupy)).ShouldAllBe(r => Tekst(r, "strona") == "Zakupy");
        (await s.Api.GetJsonAsync($"{Uzgodnienie}/podsumowanie?{Okres}", zakupy)).GetProperty("sprzedaz").ValueKind.ShouldBe(JsonValueKind.Null);
        var sprzedaz = Tekst((await RozniceAsync(s, "&strona=Sprzedaz")).Single(), "id");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Uzgodnienie}/{sprzedaz}", zakupy)).ShouldBe(HttpStatusCode.NotFound);
        var nic = await RolaAsync("ksef.odczyt");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Uzgodnienie}?{Okres}", nic)).ShouldBe(HttpStatusCode.Forbidden);
    }
}
