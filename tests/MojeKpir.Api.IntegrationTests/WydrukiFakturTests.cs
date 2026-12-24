using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Wydruki;
using MojeKpir.Testing;
using UglyToad.PdfPig;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Wydruk PDF, ustawienia wydruków i wysyłka faktury e-mailem (05d, ADR-028/088).</summary>
public sealed class WydrukiFakturTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Faktury = "/api/v1/faktury";
    private const string Ustawienia = "/api/v1/firma/wydruki";
    private const string Iban = "PL61109010140000071219812874";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] TypyKorekt = ["FVK"];
    private static readonly string[] BezPozycji = ["naglowek", "strony"];
    private static readonly string[] BezPlatnosci = ["strony", "naglowek", "korekta", "pozycje", "zaliczki", "podsumowanie", "adnotacje", "ksef"];

    // 1×1 PNG.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private sealed record Stan(AuthApi Api, string Owner, string Viewer, string Other, Guid TenantId, Guid Kontrahent);

    private static Task<HttpResponseMessage> GetAsync(AuthApi api, string url, string? token = null) => api.SendAsync(HttpMethod.Get, url, null, token);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task<byte[]> PdfAsync(HttpResponseMessage r)
    {
        using (r)
        {
            r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            r.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
            r.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
            return await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Tekst bez odstępów — położenie spacji zależy od składu, a nie od treści.</summary>
    private static string Tekst(byte[] pdf)
    {
        using var dokument = PdfDocument.Open(pdf);
        return string.Concat(dokument.GetPages().SelectMany(p => p.Letters).Select(l => l.Value).Where(v => !string.IsNullOrWhiteSpace(v)));
    }

    private async Task<Stan> SetupAsync()
    {
        // Zegar jest wspólny dla testów klasy i nie cofa się; wszystkie mieszczą się w jednym dniu.
        var poczatek = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        if (factory.TimeProvider.GetUtcNow() < poczatek)
        {
            factory.TimeProvider.SetUtcNow(poczatek);
        }

        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var (_, viewer, _) = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Zażółć Gęślą Jaźń", dataRozpoczeciaEwidencji = "2026-01-01", email = "firma@example.com",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true, email = "klient@example.com",
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        (await api.PostAsync("/api/v1/firma/rachunki", new { iban = Iban, nazwaBanku = "Bank Testowy", waluta = "PLN", domyslny = true, rachunekVat = false }, owner)).IsSuccessStatusCode.ShouldBeTrue();
        return new Stan(api, owner, viewer, other, tenantId, kontrahent);
    }

    private static async Task<Guid> FakturaAsync(Stan s, bool wystaw = true)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync(Faktury, new
        {
            dataWystawienia = "2026-12-20", dataSprzedazy = "2026-12-18", kontrahentId = s.Kontrahent, terminPlatnosci = "2027-01-03", mechanizmPodzielonejPlatnosci = true,
            pozycje = new object[] { new { nazwa = "Usługa żółta", jednostka = "szt", ilosc = "2", cenaJednostkowa = "617.28", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        if (wystaw)
        {
            await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wystaw", new { }, s.Owner), HttpStatusCode.OK);
        }

        return id;
    }

    [Fact]
    public async Task Pdf_ZawieraElementyFaktury_IJestPowtarzalny()
    {
        var s = await SetupAsync();
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/kasowy-vat", new { odDnia = "2026-01-01", wartosc = "tak" }, s.Owner)).IsSuccessStatusCode.ShouldBeTrue();
        var id = await FakturaAsync(s);

        var pdf = await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Viewer));
        var tekst = Tekst(pdf);
        foreach (var fragment in new[]
                 {
                     "FakturaVATFV/1/2026", "2026-12-20", "2026-12-18", "ZażółćGęśląJaźń", "NIP5260250274", "KlientSA", "NIP1234563218", "Usługażółta", "617,28", "1234,56", "283,95",
                     "1518,51PLN", "metodakasowa,mechanizmpodzielonejpłatności", "PL6110901014", "BankTestowy", "2027-01-03", "Strona1z1",
                 })
        {
            tekst.ShouldContain(fragment);
        }

        tekst.ShouldNotContain("SZKIC");
        tekst.ShouldNotContain("PKWiU");
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(2));
        (await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Owner))).ShouldBe(pdf);

        Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf?duplikat=true", s.Owner))).ShouldContain("DUPLIKATzdnia2026-12-20");
        var angielski = Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf?jezyk=en", s.Owner)));
        angielski.ShouldContain("Seller");
        angielski.ShouldContain("1,518.51PLN");
        angielski.ShouldContain("mechanizmpodzielonejpłatności");
        await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf?jezyk=xx", s.Owner), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Szkic_MaOznaczenie_ANieMaDuplikatuAniWysylki()
    {
        var s = await SetupAsync();
        var id = await FakturaAsync(s, wystaw: false);
        Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Owner))).ShouldContain("SZKIC—dokumentniejestfakturą");
        await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf?duplikat=true", s.Owner), HttpStatusCode.UnprocessableEntity);
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wyslij-email", new { adresy = "a@example.com", temat = "T", tresc = "T" }, s.Owner), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Korekta_PokazujeStanPrzedIPo()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = TypyKorekt, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, s.Owner), HttpStatusCode.Created);
        var id = await FakturaAsync(s);
        var korekta = Id(await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/korekty", new { przyczyna = "opust", opis = "Rabat" }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{korekta}", new
        {
            dataWystawienia = "2026-12-20", kontrahentId = s.Kontrahent, przyczynaKorektyKod = "opust", przyczynaKorektyOpis = "Rabat",
            pozycje = new object[] { new { nazwa = "Usługa żółta", jednostka = "szt", ilosc = "2", cenaJednostkowa = "500", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{korekta}/wystaw", new { }, s.Owner), HttpStatusCode.OK);

        var tekst = Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{korekta}/pdf", s.Owner)));
        foreach (var fragment in new[] { "FakturakorygującaKOR/1/2026", "FV/1/2026", "Przedkorektą", "617,28", "Pokorekcie", "500,00", "Kwotakorekty(PLN)", "-234,56", "Dozwrotu288,51PLN", "Rabat" })
        {
            tekst.ShouldContain(fragment);
        }
    }

    [Fact]
    public async Task Ustawienia_ZmieniajaWydruk_SaWersjonowaneIPrzywracalne()
    {
        var s = await SetupAsync();
        var id = await FakturaAsync(s);
        var domyslne = await BodyAsync(await GetAsync(s.Api, Ustawienia, s.Viewer), HttpStatusCode.OK);
        domyslne.GetProperty("wersja").GetInt32().ShouldBe(0);
        domyslne.GetProperty("sekcje").GetArrayLength().ShouldBe(domyslne.GetProperty("dostepneSekcje").GetArrayLength());

        // Sekcji wymaganych przepisami nie da się wyłączyć.
        var blad = await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { sekcje = BezPozycji }, s.Owner), HttpStatusCode.BadRequest);
        blad.GetProperty("errors").GetProperty("sekcje").GetArrayLength().ShouldBeGreaterThan(0);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { kolor = "red" }, s.Owner), HttpStatusCode.BadRequest);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { jezyk = "xx" }, s.Owner), HttpStatusCode.BadRequest);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { logoZalacznikId = Guid.CreateVersion7() }, s.Owner), HttpStatusCode.BadRequest);

        var zapisane = await BodyAsync(await s.Api.SendAsync(
            HttpMethod.Put, Ustawienia, new { sekcje = BezPlatnosci, stopka = "{\"pl\":\"Stopka firmowa\",\"en\":\"Company footer\"}", kolor = "#AA0000", wersja = 0 }, s.Owner), HttpStatusCode.OK);
        zapisane.GetProperty("wersja").GetInt32().ShouldBe(1);
        var tekst = Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Owner)));
        tekst.ShouldContain("Stopkafirmowa");
        tekst.ShouldNotContain("BankTestowy");
        Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf?jezyk=en", s.Owner))).ShouldContain("Companyfooter");

        // Zapis na podstawie nieaktualnej wersji.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { kolor = "#00AA00", wersja = 0 }, s.Owner), HttpStatusCode.Conflict);

        (await BodyAsync(await s.Api.PostAsync($"{Ustawienia}/wersje/0/przywroc", new { }, s.Owner), HttpStatusCode.OK)).GetProperty("wersja").GetInt32().ShouldBe(2);
        Tekst(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Owner))).ShouldContain("BankTestowy");
        (await BodyAsync(await GetAsync(s.Api, $"{Ustawienia}/wersje", s.Owner), HttpStatusCode.OK)).GetArrayLength().ShouldBe(2);
        await BodyAsync(await s.Api.PostAsync($"{Ustawienia}/wersje/9/przywroc", new { }, s.Owner), HttpStatusCode.NotFound);

        var podglad = Tekst(await PdfAsync(await s.Api.PostAsync($"{Ustawienia}/podglad", new { stopka = "Tylko podgląd" }, s.Viewer)));
        podglad.ShouldContain("Tylkopodgląd");
        podglad.ShouldContain("SZKIC");
    }

    [Fact]
    public async Task Logo_TrafiaNaWydruk()
    {
        var s = await SetupAsync();
        var id = await FakturaAsync(s);
        using var form = ZalacznikiTestData.Form("firma", s.TenantId, Png, "logo.png", "image/png");
        var logo = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/zalaczniki", form, s.Owner), HttpStatusCode.Created));

        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { logoZalacznikId = logo }, s.Owner), HttpStatusCode.OK);
        using var dokument = PdfDocument.Open(await PdfAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Owner)));
        dokument.GetPage(1).GetImages().Count().ShouldBe(1);
    }

    [Fact]
    public async Task Wysylka_ProponujeTresc_WysylaPdf_IZapisujeHistorie()
    {
        var s = await SetupAsync();
        var id = await FakturaAsync(s);
        var propozycja = await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/wysylki/propozycja", s.Owner), HttpStatusCode.OK);
        propozycja.GetProperty("adresy").GetString().ShouldBe("klient@example.com");
        propozycja.GetProperty("temat").GetString().ShouldBe("FV/1/2026 — Zażółć Gęślą Jaźń");
        propozycja.GetProperty("tresc").GetString()!.ShouldContain("Termin płatności: 2027-01-03.");

        var klucz = Guid.CreateVersion7().ToString();
        var dane = new { adresy = "wysylka1@example.com; wysylka2@example.com", temat = "Faktura za grudzień", tresc = "W załączniku." };
        async Task<HttpResponseMessage> WyslijAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Faktury}/{id}/wyslij-email", UriKind.Relative)) { Content = JsonContent.Create(dane) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Owner);
            request.Headers.Add("Idempotency-Key", klucz);
            return await s.Api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        (await BodyAsync(await WyslijAsync(), HttpStatusCode.OK)).GetArrayLength().ShouldBe(2);
        (await BodyAsync(await WyslijAsync(), HttpStatusCode.OK)).GetArrayLength().ShouldBe(2);
        await factory.DrainOutboxAsync();

        factory.Emails.Messages.Count(m => m.To == "wysylka1@example.com").ShouldBe(1);
        var mail = factory.Emails.Last("wysylka2@example.com").ShouldNotBeNull();
        mail.Subject.ShouldBe("Faktura za grudzień");
        mail.ReplyTo.ShouldBe("firma@example.com");
        var zalacznik = mail.Attachments.ShouldHaveSingleItem();
        zalacznik.FileName.ShouldBe("FV-1-2026.pdf");
        Tekst(zalacznik.Content).ShouldContain("FV/1/2026");

        var historia = await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/wysylki", s.Viewer), HttpStatusCode.OK);
        historia.EnumerateArray().Select(w => w.GetProperty("status").GetString()).ShouldBe(["Wyslana", "Wyslana"]);
    }

    [Fact]
    public async Task Wysylka_AwariaSerweraPoczty_JestPonawiana_ANaKoniecWidocznaJakoNieudana()
    {
        var s = await SetupAsync();
        var id = await FakturaAsync(s);
        async Task<JsonElement> OstatniaAsync() => (await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/wysylki", s.Owner), HttpStatusCode.OK))[0];
        factory.Emails.Failure = m => m.To == "awaria@example.com";
        try
        {
            await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wyslij-email", new { adresy = "awaria@example.com", temat = "T", tresc = "T" }, s.Owner), HttpStatusCode.OK);
            await factory.DrainOutboxAsync();
            (await OstatniaAsync()).GetProperty("status").GetString().ShouldBe("Oczekuje");

            factory.TimeProvider.Advance(TimeSpan.FromMinutes(6));
            await factory.DrainOutboxAsync();
            var w = await OstatniaAsync();
            w.GetProperty("status").GetString().ShouldBe("Nieudana");
            w.GetProperty("blad").GetString().ShouldBe("Serwer poczty nie przyjął wiadomości.");
        }
        finally
        {
            factory.Emails.Failure = null;
        }
    }

    [Fact]
    public async Task Authz_IWalidacja()
    {
        var s = await SetupAsync();
        var id = await FakturaAsync(s);
        await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf"), HttpStatusCode.Unauthorized);
        await BodyAsync(await GetAsync(s.Api, $"{Faktury}/{id}/pdf", s.Other), HttpStatusCode.NotFound);
        await BodyAsync(await GetAsync(s.Api, Ustawienia), HttpStatusCode.Unauthorized);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Ustawienia, new { }, s.Viewer), HttpStatusCode.Forbidden);
        await BodyAsync(await s.Api.PostAsync($"{Ustawienia}/wersje/0/przywroc", new { }, s.Viewer), HttpStatusCode.Forbidden);
        var dobre = new { adresy = "a@example.com", temat = "T", tresc = "T" };
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wyslij-email", dobre), HttpStatusCode.Unauthorized);
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wyslij-email", dobre, s.Viewer), HttpStatusCode.Forbidden);
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wyslij-email", dobre, s.Other), HttpStatusCode.NotFound);
        foreach (var (adresy, temat) in new[] { ("", "T"), ("nie-adres", "T"), ("a@x.pl,b@x.pl,c@x.pl,d@x.pl,e@x.pl,f@x.pl", "T"), ("Jan <a@x.pl>", "T"), ("a@x.pl", ""), ("a@x.pl", "T\r\nBcc: b@x.pl") })
        {
            await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wyslij-email", new { adresy, temat, tresc = "T" }, s.Owner), HttpStatusCode.BadRequest);
        }

        foreach (var url in new[] { $"{Ustawienia}/metadane-formularza", $"{Faktury}/wysylka/metadane-formularza" })
        {
            (await BodyAsync(await GetAsync(s.Api, url, s.Owner), HttpStatusCode.OK)).GetProperty("pola").GetArrayLength().ShouldBeGreaterThan(3);
        }
    }

    [Fact]
    public void Renderer_DzieliDlugaTabeleNaStrony_IOdrzucaUszkodzonyObraz()
    {
        var renderer = factory.Services.GetRequiredService<IPdfRenderer>();
        var wydruk = new Wydruk(
            "Długi", "pl", Wydruk.KolorDomyslny, DateTimeOffset.UnixEpoch,
            [new BlokTabeli("Tabela", [new("Nagłówek", 2f), new("Kwota", 1f, true)], [.. Enumerable.Range(1, 200).Select(i => (IReadOnlyList<string>)[$"Wiersz {i}", "1,00"])], ["Razem", "200,00"])],
            null, "Strona {0} z {1}", Poziomo: true);
        using var dokument = PdfDocument.Open(renderer.Renderuj(wydruk));
        dokument.NumberOfPages.ShouldBeGreaterThan(3);
        dokument.GetPages().ShouldAllBe(p => p.Text.Contains("wek", StringComparison.Ordinal) && p.Width > p.Height);
        renderer.ObrazPoprawny([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]).ShouldBeFalse();
        renderer.ObrazPoprawny(Png).ShouldBeTrue();
    }
}
