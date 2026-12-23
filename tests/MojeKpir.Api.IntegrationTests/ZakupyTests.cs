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

/// <summary>Dokumenty zakupu (05c, ADR-078): authz, walidacja, koszt i VAT wg kategorii, duplikaty, bufor KPiR, anulowanie, kategorie firmy, kopia zapasowa.</summary>
public sealed class ZakupyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/zakupy";
    private const string Kategorie = "/api/v1/kategorie-kosztow";
    private const string Wpisy = "/api/v1/kpir/wpisy";
    private const string Rejestr = "/api/v1/kpir/autoksiegowanie";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static object Poz(string netto = "100.00", string kategoria = "uslugi_obce", string? stawka = "23", string? vat = null, string opis = "Hosting") =>
        new { opis, kategoria, netto, stawkaVat = stawka, vat };

    private static object Dane(string numer, string data = "2026-12-10", string nip = "1234563218", string? ksef = null, string? waluta = null, string? kurs = null, params object[] pozycje) => new
    {
        numerObcy = numer, dataWystawienia = data, numerKsef = ksef, waluta, kursReczny = kurs, kursUzasadnienie = kurs is null ? null : "Kurs z dokumentu",
        dostawca = new { nazwa = "Dostawca SA", nip, kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
        pozycje = pozycje.Length == 0 ? [Poz()] : pozycje,
    };

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) =>
        (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    private static async Task<Guid> SzkicAsync(AuthApi api, string token, object dane, string typ = "FZ") =>
        Id(await BodyAsync(await api.PostAsync($"{Url}?typ={typ}", dane, token), HttpStatusCode.Created));

    private static async Task<JsonElement> ZatwierdzAsync(AuthApi api, string token, Guid id) =>
        await BodyAsync(await api.PostAsync($"{Url}/{id}/zatwierdz", null, token), HttpStatusCode.OK);

    private static async Task<List<JsonElement>> ListaAsync(AuthApi api, string url, string token)
    {
        var e = await api.GetJsonAsync(url, token);
        return [.. (e.ValueKind == JsonValueKind.Array ? e : e.GetProperty("items")).EnumerateArray()];
    }

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync(string? statusVat = "CzynnyPodatnik")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var konto = await api.RegisterAndLoginAsync();
        var (tenantId, owner) = await api.CreateFirmAsync(konto.AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var obcy = await api.RegisterAndLoginAsync();
        var (_, other) = await api.CreateFirmAsync(obcy.AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        if (statusVat is not null)
        {
            (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", owner, new { odDnia = "2026-01-01", wartosc = statusVat }))
                .ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.NoContent);
        }

        return (api, owner, viewer.AccessToken, other);
    }

    [Fact]
    public async Task Authz_i_walidacja()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var id = await SzkicAsync(api, owner, Dane("A/1"));
        var bezFirmy = (await api.RegisterAndLoginAsync()).AccessToken;
        object dane = Dane("A/2");
        object kategoria = new { kod = "paliwo", nazwa = "Paliwo", poleKpir = "pozostale_wydatki", procentVat = "50", procentKup = "75" };
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt)[] trasy =
        [
            (HttpMethod.Get, Url, null, true), (HttpMethod.Post, Url, dane, false), (HttpMethod.Post, $"{Url}/przelicz", dane, true),
            (HttpMethod.Get, $"{Url}/{id}", null, true), (HttpMethod.Put, $"{Url}/{id}", dane, false), (HttpMethod.Delete, $"{Url}/{id}", null, false),
            (HttpMethod.Post, $"{Url}/{id}/zatwierdz", null, false), (HttpMethod.Post, $"{Url}/{id}/nie-duplikat", null, false),
            (HttpMethod.Post, $"{Url}/{id}/anuluj", new { powod = "x" }, false), (HttpMethod.Get, $"{Url}/{id}/historia", null, true),
            (HttpMethod.Get, $"{Url}/metadane-formularza", null, true), (HttpMethod.Get, $"{Url}/metadane-listy", null, true),
            (HttpMethod.Get, Kategorie, null, true), (HttpMethod.Post, Kategorie, kategoria, false), (HttpMethod.Get, $"{Kategorie}/metadane-formularza", null, true),
            (HttpMethod.Put, $"{Kategorie}/{Guid.CreateVersion7()}", kategoria, false), (HttpMethod.Delete, $"{Kategorie}/{Guid.CreateVersion7()}", null, false),
        ];
        foreach (var (m, sciezka, body, odczyt) in trasy)
        {
            (await api.StatusOfAsync(m, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {sciezka}");
            (await api.StatusOfAsync(m, sciezka, bezFirmy, body)).ShouldBe(HttpStatusCode.Forbidden, $"{m} {sciezka}");
            (await api.StatusOfAsync(m, sciezka, viewer, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, $"{m} {sciezka}");
            if (sciezka.Contains(id.ToString(), StringComparison.Ordinal))
            {
                (await api.StatusOfAsync(m, sciezka, other, body)).ShouldBe(HttpStatusCode.NotFound, $"{m} {sciezka}");
            }
        }

        await BodyAsync(await api.PostAsync(Url, Dane(" "), owner), HttpStatusCode.BadRequest);
        await KodAsync(await api.PostAsync($"{Url}?typ=FV", Dane("A/3"), owner), HttpStatusCode.BadRequest, "zakup.typ");
        var bledy = (await BodyAsync(await api.PostAsync($"{Url}?typ=RACH", Dane("A/3", pozycje: [Poz(), Poz(kategoria: "nieznana"), Poz(stawka: "99")]), owner), HttpStatusCode.BadRequest)).ToString();
        bledy.ShouldContain("pozycje[0].vat"); // rachunek nie wykazuje podatku
        bledy.ShouldContain("pozycje[1].kategoria");
        bledy.ShouldContain("pozycje[2].stawkaVat");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?status=Inny", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?sort=haslo", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?cursor=zly", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Zatwierdzony_zakup_trafia_do_bufora_ksiegi_wg_kategorii()
    {
        var (api, owner, _, other) = await SetupAsync();
        var id = await SzkicAsync(api, owner, Dane("FV 7/12/2026", ksef: "1234563218-20261210-AAA", pozycje:
            [Poz("1000", "towary_materialy", opis: "Towar"), Poz("100", "samochod_firmowy_mieszany", opis: "Paliwo"), Poz("500", "srodek_trwaly", opis: "Laptop")]));
        var szkic = (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("data");
        Dec(szkic, "vatOdliczony").ShouldBe(230m + 11.5m + 115m);
        Dec(szkic, "kosztRazem").ShouldBe(1000m + 83.63m); // (100 + 11,50) × 75 %, środek trwały bez kosztu
        await factory.DrainOutboxAsync();
        (await ListaAsync(api, Rejestr, owner)).ShouldBeEmpty(); // szkic nie jest księgowany

        (await ZatwierdzAsync(api, owner, id)).GetProperty("status").GetString().ShouldBe("Zatwierdzony");
        await factory.DrainOutboxAsync();
        var rekord = (await ListaAsync(api, Rejestr, owner)).ShouldHaveSingleItem();
        rekord.GetProperty("status").GetString().ShouldBe("WpisUtworzony", rekord.ToString());
        var wpis = (await ListaAsync(api, $"{Wpisy}?rok=2026&miesiac=12", owner)).ShouldHaveSingleItem();
        wpis.GetProperty("status").GetString().ShouldBe("Roboczy");
        wpis.GetProperty("dataZdarzenia").GetString().ShouldBe("2026-12-10"); // art. 22 ust. 6b: dzień wystawienia
        Dec(wpis.GetProperty("kwoty"), "zakup_towarow").ShouldBe(1000m);
        Dec(wpis.GetProperty("kwoty"), "pozostale_wydatki").ShouldBe(83.63m);
        wpis.GetProperty("teksty").GetProperty("numer_ksef").GetString().ShouldBe("1234563218-20261210-AAA"); // numer KSeF zastępuje numer dowodu (wzór 2026)
        wpis.GetProperty("teksty").GetProperty("opis_zdarzenia").GetString().ShouldBe("Towar; Paliwo; Laptop");
        wpis.GetProperty("teksty").GetProperty("identyfikator_podatkowy").GetString().ShouldBe("1234563218");
        (await ListaAsync(api, Wpisy + "?rok=2026", other)).ShouldBeEmpty();

        // Zatwierdzony dokument jest niezmienny w API i w bazie.
        await KodAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{id}", Dane("INNY"), owner), HttpStatusCode.UnprocessableEntity, "zakup.nie_szkic");
        await KodAsync(await api.SendAsync(HttpMethod.Delete, $"{Url}/{id}", null, owner), HttpStatusCode.UnprocessableEntity, "zakup.nie_szkic");
        await using var scope = factory.Services.CreateAsyncScope();
        var firma = (await api.GetJsonAsync("/api/v1/me/kontekst", owner)).GetProperty("activeFirm").GetProperty("id").GetGuid();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(firma), TestContext.Current.CancellationToken); // bez firmy RLS ukryłby wiersz
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var sql in new FormattableString[]
        {
            $"UPDATE dokumenty_zakupu SET numer_obcy = 'X' WHERE id = {id}", $"DELETE FROM dokumenty_zakupu WHERE id = {id}",
            $"UPDATE dokumenty_zakupu SET status = 'Szkic', zatwierdzono_o = NULL WHERE id = {id}",
        })
        {
            var ex = await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, TestContext.Current.CancellationToken));
            ex.SqlState.ShouldBe("42501");
        }
    }

    [Fact]
    public async Task Status_VAT_firmy_decyduje_o_odliczeniu()
    {
        var (api, owner, _, _) = await SetupAsync("ZwolnionyPodmiotowo");
        var zwolniony = await ZatwierdzAsync(api, owner, await SzkicAsync(api, owner, Dane("Z/1")));
        Dec(zwolniony, "vatOdliczony").ShouldBe(0m);
        Dec(zwolniony, "kosztRazem").ShouldBe(123m);

        var (api2, bezStatusu, _, _) = await SetupAsync(null);
        var id = await SzkicAsync(api2, bezStatusu, Dane("Z/2"));
        (await api2.GetJsonAsync($"{Url}/{id}", bezStatusu)).ToString().ShouldContain("zakup.ostrzezenie.brak_statusu_vat");
        await KodAsync(await api2.PostAsync($"{Url}/{id}/zatwierdz", null, bezStatusu), HttpStatusCode.UnprocessableEntity, "zakup.brak_statusu_vat");
        await ZatwierdzAsync(api2, bezStatusu, await SzkicAsync(api2, bezStatusu, Dane("Z/3", pozycje: [Poz(stawka: null)]), "RACH")); // bez podatku status nie ma znaczenia
    }

    [Fact]
    public async Task Duplikaty_twarde_blokuja_a_miekkie_wymagaja_potwierdzenia()
    {
        var (api, owner, _, other) = await SetupAsync();
        await ZatwierdzAsync(api, owner, await SzkicAsync(api, owner, Dane("FV 1/2026", ksef: "K-1")));

        var tenSamNumer = await SzkicAsync(api, owner, Dane("fv1/2026", nip: "PL1234563218", pozycje: [Poz("7")]));
        var d = (await api.GetJsonAsync($"{Url}/{tenSamNumer}", owner)).GetProperty("data").GetProperty("duplikaty").EnumerateArray().ShouldHaveSingleItem();
        d.GetProperty("twardy").GetBoolean().ShouldBeTrue();
        await KodAsync(await api.PostAsync($"{Url}/{tenSamNumer}/zatwierdz", null, owner), HttpStatusCode.Conflict, "zakup.duplikat");
        await KodAsync(await api.PostAsync($"{Url}/{await SzkicAsync(api, owner, Dane("Q", nip: "5260250274", ksef: "K-1", pozycje: [Poz("8")]))}/zatwierdz", null, owner), HttpStatusCode.Conflict, "zakup.duplikat");

        var taSamaKwota = await SzkicAsync(api, owner, Dane("FV 2/2026", "2026-12-12"));
        var odp = await api.GetJsonAsync($"{Url}/{taSamaKwota}", owner);
        odp.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("nie_duplikat");
        await KodAsync(await api.PostAsync($"{Url}/{taSamaKwota}/zatwierdz", null, owner), HttpStatusCode.UnprocessableEntity, "zakup.mozliwy_duplikat");
        await BodyAsync(await api.PostAsync($"{Url}/{taSamaKwota}/nie-duplikat", null, owner), HttpStatusCode.OK);
        await ZatwierdzAsync(api, owner, taSamaKwota);

        // Dokumenty innej firmy nie są ani blokadą, ani podpowiedzią.
        var obcy = await SzkicAsync(api, other, Dane("FV 1/2026", ksef: "K-1", pozycje: [Poz(stawka: null)]), "RACH");
        (await api.GetJsonAsync($"{Url}/{obcy}", other)).GetProperty("data").GetProperty("duplikaty").GetArrayLength().ShouldBe(0);
        await ZatwierdzAsync(api, other, obcy);
    }

    [Fact]
    public async Task Paragon_z_NIP_ma_prog_kwoty()
    {
        var (api, owner, _, _) = await SetupAsync();
        var id = await SzkicAsync(api, owner, Dane("PAR/1", pozycje: [Poz("400")]), "PAR"); // 492 zł
        (await api.GetJsonAsync($"{Url}/{id}", owner)).ToString().ShouldContain("zakup.ostrzezenie.paragon_powyzej_progu");
        await KodAsync(await api.PostAsync($"{Url}/{id}/zatwierdz", null, owner), HttpStatusCode.UnprocessableEntity, "zakup.paragon_powyzej_progu");
        await ZatwierdzAsync(api, owner, await SzkicAsync(api, owner, Dane("PAR/2", pozycje: [Poz("365.85", vat: "84.15")]), "PAR")); // dokładnie 450 zł
    }

    [Fact]
    public async Task Waluta_obca_z_kursem_recznym()
    {
        var (api, owner, _, _) = await SetupAsync();
        await BodyAsync(await api.PostAsync(Url, Dane("E/0", waluta: "EUR", kurs: "4.25"), owner), HttpStatusCode.BadRequest); // polski VAT tylko w złotych
        var d = await ZatwierdzAsync(api, owner, await SzkicAsync(api, owner, Dane("E/1", waluta: "EUR", kurs: "4.25", pozycje: [Poz(stawka: null)])));
        Dec(d, "kosztRazem").ShouldBe(425m);
        await factory.DrainOutboxAsync();
        Dec((await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).ShouldHaveSingleItem().GetProperty("kwoty"), "pozostale_wydatki").ShouldBe(425m);
    }

    [Fact]
    public async Task Anulowanie_usuwa_zapis_roboczy_i_zwalnia_numer()
    {
        var (api, owner, _, _) = await SetupAsync();
        var id = await SzkicAsync(api, owner, Dane("AN/1"));
        await KodAsync(await api.PostAsync($"{Url}/{id}/anuluj", new { powod = "x" }, owner), HttpStatusCode.UnprocessableEntity, "zakup.anulowanie_niedozwolone");
        await ZatwierdzAsync(api, owner, id);
        await factory.DrainOutboxAsync();
        (await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).Count.ShouldBe(1);
        await BodyAsync(await api.PostAsync($"{Url}/{id}/anuluj", new { powod = " " }, owner), HttpStatusCode.BadRequest);
        (await BodyAsync(await api.PostAsync($"{Url}/{id}/anuluj", new { powod = "Zła kwota" }, owner), HttpStatusCode.OK)).GetProperty("status").GetString().ShouldBe("Anulowany");
        (await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).ShouldBeEmpty();
        (await ListaAsync(api, Rejestr, owner)).ShouldHaveSingleItem().GetProperty("kodPowodu").GetString().ShouldBe("kpir.autoksiegowanie_anulowany");
        await ZatwierdzAsync(api, owner, await SzkicAsync(api, owner, Dane("AN/1"))); // ten sam numer można wprowadzić ponownie

        // Zatwierdzenie i anulowanie, zanim konsument zdarzenia ruszy: anulowany dokument nie może trafić do księgi.
        await factory.DrainOutboxAsync();
        var szybki = await SzkicAsync(api, owner, Dane("AN/2", "2026-11-02"));
        await ZatwierdzAsync(api, owner, szybki);
        await BodyAsync(await api.PostAsync($"{Url}/{szybki}/anuluj", new { powod = "Od razu" }, owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await ListaAsync(api, $"{Wpisy}?rok=2026&miesiac=11", owner)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Zaksiegowany_zakup_wymaga_storna_przed_anulowaniem()
    {
        var (api, owner, _, _) = await SetupAsync();
        var id = await SzkicAsync(api, owner, Dane("ST/1"));
        await ZatwierdzAsync(api, owner, id);
        await factory.DrainOutboxAsync();
        var wpis = Id((await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).ShouldHaveSingleItem());
        await BodyAsync(await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { wpis } }, owner), HttpStatusCode.OK);
        await KodAsync(await api.PostAsync($"{Url}/{id}/anuluj", new { powod = "x" }, owner), HttpStatusCode.UnprocessableEntity, "zakup.zaksiegowany");
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("data").GetProperty("status").GetString().ShouldBe("Zatwierdzony");
        using (var storno = await api.PostAsync($"{Wpisy}/{wpis}/storno", new { data = "2026-12-20", uzasadnienie = "Błędny dokument" }, owner))
        {
            storno.IsSuccessStatusCode.ShouldBeTrue(await storno.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        await BodyAsync(await api.PostAsync($"{Url}/{id}/anuluj", new { powod = "x" }, owner), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Kategorie_firmy_nadpisuja_wbudowane_i_mozna_je_przywrocic()
    {
        var (api, owner, _, other) = await SetupAsync();
        var wbudowane = await ListaAsync(api, Kategorie, owner);
        wbudowane.Count.ShouldBe(14);
        wbudowane.ShouldAllBe(k => k.GetProperty("wbudowana").GetBoolean() && k.GetProperty("id").ValueKind == JsonValueKind.Null);

        object Kat(string kod, string kup = "50", string pole = "pozostale_wydatki", bool aktywna = true) =>
            new { kod, nazwa = "Telefon 50/50", poleKpir = pole, procentVat = "50", procentKup = kup, aktywna };
        var id = Id(await BodyAsync(await api.PostAsync(Kategorie, Kat("telefon_internet"), owner), HttpStatusCode.Created));
        await KodAsync(await api.PostAsync(Kategorie, Kat("telefon_internet"), owner), HttpStatusCode.Conflict, "kategoria_kosztu.kod_zajety");
        await KodAsync(await api.PostAsync(Kategorie, Kat("inna", pole: "przychod_sprzedaz"), owner), HttpStatusCode.BadRequest, "kategoria_kosztu.pole");
        await KodAsync(await api.PostAsync(Kategorie, Kat("inna", pole: "wydatki_razem"), owner), HttpStatusCode.BadRequest, "kategoria_kosztu.pole"); // pole wyliczane

        var podglad = await BodyAsync(await api.PostAsync($"{Url}/przelicz", Dane("P/1", pozycje: [Poz(kategoria: "telefon_internet")]), owner), HttpStatusCode.OK);
        Dec(podglad, "kosztRazem").ShouldBe(55.75m); // (100 + 11,50) × 50 %
        podglad.GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);
        var rozbiezny = await BodyAsync(await api.PostAsync($"{Url}/przelicz", Dane("P/1", pozycje: [new { opis = "Kolacja", kategoria = "reprezentacja", netto = "200", stawkaVat = "23", vat = "23", procentVat = "100", procentKup = "100" }]), owner), HttpStatusCode.OK);
        rozbiezny.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString())
            .ShouldBe(["zakup.ostrzezenie.procent_inny_niz_kategoria", "zakup.ostrzezenie.vat_inny_niz_stawka"]);
        var obcy = await ListaAsync(api, Kategorie, other);
        obcy.Single(k => k.GetProperty("kod").GetString() == "telefon_internet").GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Null);

        var wlasna = Id(await BodyAsync(await api.PostAsync(Kategorie, Kat("szkolenia"), owner), HttpStatusCode.Created));
        await KodAsync(await api.SendAsync(HttpMethod.Delete, $"{Kategorie}/{wlasna}", null, owner), HttpStatusCode.UnprocessableEntity, "kategoria_kosztu.wlasna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Kategorie}/{wlasna}", Kat("szkolenia", aktywna: false), owner), HttpStatusCode.OK);
        (await BodyAsync(await api.PostAsync(Url, Dane("P/2", pozycje: [Poz(kategoria: "szkolenia")]), owner), HttpStatusCode.BadRequest)).ToString().ShouldContain("pozycje[0].kategoria");

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Kategorie}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await ListaAsync(api, Kategorie, owner)).Single(k => k.GetProperty("kod").GetString() == "telefon_internet").GetProperty("procentKup").GetString().ShouldStartWith("100");
    }

    [Fact]
    public async Task Metadane_i_lista_sa_przetlumaczone()
    {
        var (api, owner, _, _) = await SetupAsync();
        await SzkicAsync(api, owner, Dane("L/1", "2026-12-01"));
        await SzkicAsync(api, owner, Dane("L/2", "2026-12-02", pozycje: [Poz("5")]));
        var strona = await api.GetJsonAsync($"{Url}?limit=1&sort=-dataWystawienia", owner);
        strona.GetProperty("items")[0].GetProperty("numerObcy").GetString().ShouldBe("L/2");
        var kursor = Uri.EscapeDataString(strona.GetProperty("nextCursor").GetString()!);
        (await ListaAsync(api, $"{Url}?limit=1&sort=-dataWystawienia&cursor={kursor}", owner)).ShouldHaveSingleItem().GetProperty("numerObcy").GetString().ShouldBe("L/1");
        (await ListaAsync(api, $"{Url}?q=1234563218&dataOd=2026-12-02&typ=FZ&status=Szkic", owner)).Count.ShouldBe(1);

        foreach (var tekst in new[] { (await api.GetJsonAsync($"{Url}/metadane-formularza", owner)).ToString(), (await api.GetJsonAsync($"{Url}/metadane-listy", owner)).ToString(), (await api.GetJsonAsync($"{Kategorie}/metadane-formularza", owner)).ToString() })
        {
            tekst.ShouldNotContain("\"zakup."); // żadna etykieta nie jest surowym kluczem tłumaczenia
            tekst.ShouldNotContain("\"kpir.pole.");
        }
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_zakupy_i_kategorie()
    {
        var (api, owner, _, _) = await SetupAsync();
        await BodyAsync(await api.PostAsync(Kategorie, new { kod = "szkolenia", nazwa = "Szkolenia", poleKpir = "pozostale_wydatki", procentVat = "100", procentKup = "100" }, owner), HttpStatusCode.Created);
        var pierwotny = await SzkicAsync(api, owner, Dane("K/1", pozycje: [Poz(kategoria: "szkolenia")]));
        await ZatwierdzAsync(api, owner, pierwotny);
        await ZatwierdzAsync(api, owner, await SzkicAsync(api, owner, new
        {
            numerObcy = "KK/1", dataWystawienia = "2026-12-10", dataWplywu = "2026-12-10", korekta = new { korygowanyId = pierwotny, przyczynaKod = "opust" }, pozycje = new[] { Poz("-10", "szkolenia") },
        }, "FZK"));
        await factory.DrainOutboxAsync();

        var backup = Id(await BodyAsync(await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        var (_, docelowy) = await api.CreateFirmAsync(owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        stan.GetProperty("status").GetString().ShouldBe("Gotowy", stan.ToString());

        var zakupy = await ListaAsync(api, Url, docelowy);
        zakupy.Count.ShouldBe(2);
        var zakup = zakupy.Single(z => z.GetProperty("typDokumentu").GetString() == "FZ");
        Id(zakup).ShouldNotBe(pierwotny);
        zakupy.Single(z => z.GetProperty("typDokumentu").GetString() == "FZK").GetProperty("korekta").GetProperty("korygowanyId").GetGuid().ShouldBe(Id(zakup)); // odwołanie do odtworzonego dokumentu
        zakup.GetProperty("status").GetString().ShouldBe("Zatwierdzony");
        Dec(zakup, "kosztRazem").ShouldBe(100m);
        (await ListaAsync(api, Kategorie, docelowy)).Select(k => k.GetProperty("kod").GetString()).ShouldContain("szkolenia");
    }
}
