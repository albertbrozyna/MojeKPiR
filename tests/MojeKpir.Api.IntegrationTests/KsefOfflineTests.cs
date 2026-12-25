using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;
using Npgsql;
using UglyToad.PdfPig;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Okno potwierdzenia tożsamości dłuższe niż scenariusze, które przesuwają zegar o dni; krótsze niż ważność tokenu.</summary>
public sealed class KsefOfflineFactory : KsefFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Security:StepUpWindow"] = "25.00:00:00" }));
    }
}

/// <summary>Etap 06c-2 (ADR-099): wystawienie offline, KOD II, dosłanie tych samych bajtów, komunikaty, terminy, korekta techniczna, certyfikat.</summary>
public sealed class KsefOfflineTests(KsefOfflineFactory factory) : KsefScenariusze(factory), IClassFixture<KsefOfflineFactory>
{
    private const string Offline = "/api/v1/ksef/offline";
    private const string Certyfikat = $"{Offline}/certyfikat";
    private const string Komunikaty = $"{Offline}/komunikaty";
    private const string HasloKlucza = "haslo-do-klucza-1";
    private static readonly string[] OdczytKsef = ["ksef.odczyt"];

    private DateOnly Dzis => DateOnly.FromDateTime(Fabryka.TimeProvider.GetUtcNow().UtcDateTime);

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private X509Certificate2 Cert(AsymmetricAlgorithm klucz, X509KeyUsageFlags? uzycie = X509KeyUsageFlags.NonRepudiation, int odDni = -1, int doDni = 700)
    {
        var teraz = Fabryka.TimeProvider.GetUtcNow();
        var zadanie = klucz is RSA rsa
            ? new CertificateRequest("CN=Jan Kowalski, C=PL", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) : new CertificateRequest("CN=Jan Kowalski, C=PL", (ECDsa)klucz, HashAlgorithmName.SHA256);
        if (uzycie is { } u)
        {
            zadanie.CertificateExtensions.Add(new X509KeyUsageExtension(u, critical: true));
        }

        return zadanie.CreateSelfSigned(teraz.AddDays(odDni), teraz.AddDays(doDni));
    }

    private static object Para(X509Certificate2 cert, AsymmetricAlgorithm klucz) => new
    {
        certyfikat = Convert.ToBase64String(Encoding.ASCII.GetBytes(cert.ExportCertificatePem())), haslo = HasloKlucza,
        klucz = Convert.ToBase64String(Encoding.ASCII.GetBytes(klucz.ExportEncryptedPkcs8PrivateKeyPem(HasloKlucza, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000)))),
    };

    private static Task<HttpResponseMessage> CertyfikatAsync(Firma s, object dane) => s.Api.SendAsync(HttpMethod.Put, Certyfikat, dane, s.Token);

    private async Task<Firma> FirmaOfflineAsync(string srodowisko = "Test")
    {
        var s = await FirmaAsync(srodowisko);
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var cert = Cert(ec);
        await BodyAsync(await CertyfikatAsync(s, Para(cert, ec)));
        return s;
    }

    private static Task<HttpResponseMessage> WystawOfflineAsync(Firma s, Guid faktura, string tryb = "Offline24", string? uzasadnienie = "Brak internetu") =>
        s.Api.PostAsync($"{Faktury}/{faktura}/ksef/wystaw-offline", new { tryb, uzasadnienie }, s.Token);

    private static async Task<JsonElement> OfflineAsync(Firma s, Guid id) => (await s.Api.GetJsonAsync($"{Offline}/{id}", s.Token)).GetProperty("data");

    private static Task<HttpResponseMessage> KomunikatAsync(Firma s, string rodzaj, DateOnly od, DateOnly? doDnia = null) =>
        s.Api.PostAsync(Komunikaty, new { rodzaj, od, @do = doDnia, podstawa = "BIP MF, komunikat 1/2026" }, s.Token);

    private static async Task<byte[]> PlikAsync(Firma s, string url)
    {
        using var r = await s.Api.SendAsync(HttpMethod.Get, url, null, s.Token);
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync(Ct));
        return await r.Content.ReadAsByteArrayAsync(Ct);
    }

    private static async Task<string> PdfAsync(Firma s, string url)
    {
        using var pdf = PdfDocument.Open(await PlikAsync(s, url));
        return string.Join(' ', pdf.GetPages().Select(p => p.Text));
    }

    private Task PilnujAsync() => Fabryka.Services.CreateScope().ServiceProvider.GetRequiredService<OfflineJobRunner>().RunOnceAsync(Ct);

    private int Przeslane(Firma s) => Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).Sum(x => x.Faktury.Count);

    /// <summary>KSeF nie otwiera sesji — jak podczas awarii.</summary>
    private void Awaria(bool trwa) => Fabryka.Siec.Przed = trwa ? r => r.RequestUri!.AbsolutePath.EndsWith("sessions/online", StringComparison.Ordinal) ? Stan(HttpStatusCode.ServiceUnavailable) : null : null;

    [Theory]
    [InlineData("rsa")]
    [InlineData("ec")]
    public async Task Pelny_przeplyw_te_same_bajty_podpis_kodu_ii_i_wydruk(string rodzaj)
    {
        var s = await FirmaAsync();
        var id = await FakturaAsync(s);
        var propozycja = await s.Api.GetJsonAsync($"{Faktury}/{id}/ksef/offline", s.Token);
        Tekst(propozycja, "kodPrzeszkody").ShouldBe("ksef.offline_brak_certyfikatu");
        await KodAsync(await WystawOfflineAsync(s, id), HttpStatusCode.UnprocessableEntity, "ksef.offline_brak_certyfikatu");

        using var klucz = rodzaj == "rsa" ? (AsymmetricAlgorithm)RSA.Create(2048) : ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var cert = Cert(klucz);
        var stan = await BodyAsync(await CertyfikatAsync(s, rodzaj == "rsa" ? new { certyfikat = Convert.ToBase64String(cert.Export(X509ContentType.Pkcs12, HasloKlucza)), haslo = HasloKlucza } : Para(cert, klucz)));
        Tekst(stan.GetProperty("certyfikat"), "numerSeryjny").ShouldBe(cert.SerialNumber);
        propozycja = await s.Api.GetJsonAsync($"{Faktury}/{id}/ksef/offline", s.Token);
        (propozycja.GetProperty("przeszkoda").ValueKind, Tekst(propozycja, "zalecany")).ShouldBe((JsonValueKind.Null, "Offline24"));

        var wystawiona = await BodyAsync(await WystawOfflineAsync(s, id));
        (Tekst(wystawiona, "status"), Tekst(wystawiona, "termin")).ShouldBe(("Wystawiona", Tekst(propozycja.GetProperty("tryby")[0], "termin")));
        await KodAsync(await WystawOfflineAsync(s, id), HttpStatusCode.Conflict, "ksef.juz_offline");
        await KodAsync(await s.Api.PostAsync($"{Faktury}/{id}/ksef/wyslij", null, s.Token), HttpStatusCode.Conflict, "ksef.wystawiona_offline");

        // KOD I: skrót zamrożonego pliku. KOD II: podpis całego adresu bez https:// sprawdzony kluczem publicznym.
        var xml = await PlikAsync(s, $"{Wysylki}/{wystawiona.GetProperty("wysylkaId").GetGuid()}/xml");
        var skrot = Base64Url.EncodeToString(SHA256.HashData(xml));
        Tekst(wystawiona, "adresFaktury").ShouldBe($"https://qr-test.ksef.mf.gov.pl/invoice/{s.Nip}/{Fabryka.TimeProvider.GetUtcNow().ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}/{skrot}");
        var adres = Tekst(wystawiona, "adresCertyfikatu")!;
        var podzial = adres.LastIndexOf('/');
        adres[..podzial].ShouldBe($"https://qr-test.ksef.mf.gov.pl/certificate/Nip/{s.Nip}/{s.Nip}/{cert.SerialNumber}/{skrot}");
        var dane = Encoding.UTF8.GetBytes(adres[8..podzial]);
        var podpis = Base64Url.DecodeFromChars(adres.AsSpan(podzial + 1));
        if (rodzaj == "rsa")
        {
            // Sól 32 bajty: z inną długością weryfikacja PSS w .NET się nie powiedzie.
            cert.GetRSAPublicKey()!.VerifyData(dane, podpis, HashAlgorithmName.SHA256, RSASignaturePadding.Pss).ShouldBeTrue();
        }
        else
        {
            podpis.Length.ShouldBe(64);
            cert.GetECDsaPublicKey()!.VerifyData(dane, podpis, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation).ShouldBeTrue();
        }

        var przed = await PdfAsync(s, $"{Faktury}/{id}/wizualizacja-ksef");
        przed.ShouldContain("OFFLINE");
        przed.ShouldContain("CERTYFIKAT");

        // Późniejsza zmiana danych firmy nie zmienia pliku.
        (await s.Api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874", nazwaBanku = "Bank", waluta = "PLN", domyslny = true, rachunekVat = false }, s.Token)).Dispose();
        await PrzebiegAsync();
        await PrzebiegAsync();
        var przyjeta = await OfflineAsync(s, Id(wystawiona));
        (Tekst(przyjeta, "status"), przyjeta.GetProperty("poTerminie").GetBoolean(), Tekst(przyjeta, "adresCertyfikatu")).ShouldBe(("Przyjeta", false, adres));
        var wKsef = Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).SelectMany(x => x.Faktury).ShouldHaveSingleItem();
        (wKsef.Skrot, wKsef.Offline).ShouldBe((Convert.ToBase64String(SHA256.HashData(xml)), true));
        var po = await PdfAsync(s, $"{Faktury}/{id}/wizualizacja-ksef");
        po.ShouldContain(Tekst(przyjeta, "numerKsef")!);
        po.ShouldNotContain("OFFLINE");
        po.ShouldNotContain("CERTYFIKAT");

        // Klucz i hasło nie wychodzą poza szyfrogram.
        var tajne = Convert.ToBase64String(klucz.ExportPkcs8PrivateKey())[60..120];
        await using var db = await BazaAsync(s);
        await using var cmd = new NpgsqlCommand("SELECT (SELECT string_agg(c::text, ' ') FROM ksef_certyfikaty_offline c) || (SELECT string_agg(a::text, ' ') FROM audit_entries a)", db);
        var zapisane = (string)(await cmd.ExecuteScalarAsync(Ct))!;
        zapisane.ShouldContain("UstawCertyfikatOffline");
        zapisane.ShouldContain("WystawFaktureOffline");
        foreach (var tekst in new[] { zapisane, (await s.Api.GetJsonAsync($"{Offline}/stan", s.Token)).ToString(), string.Join('\n', Fabryka.LogSink.Texts) })
        {
            tekst.ShouldNotContain(tajne);
            tekst.ShouldNotContain(HasloKlucza);
        }
    }

    [Fact]
    public async Task Zly_certyfikat_jest_odrzucany_z_podaniem_przyczyny()
    {
        var s = await FirmaAsync();
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var inny = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var rsa1024 = RSA.Create(1024);
        using var rsa = RSA.Create(2048);
        async Task OdrzuconyAsync(object dane, string kod)
        {
            await KodAsync(await CertyfikatAsync(s, dane), HttpStatusCode.BadRequest, kod);
        }

        async Task ZlyAsync(X509Certificate2 cert, AsymmetricAlgorithm klucz, string kod)
        {
            using (cert)
            {
                await OdrzuconyAsync(Para(cert, klucz), kod);
            }
        }

        await ZlyAsync(Cert(ec, X509KeyUsageFlags.DigitalSignature), ec, "ksef.certyfikat_rodzaj");
        await ZlyAsync(Cert(ec, X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation), ec, "ksef.certyfikat_rodzaj");
        await ZlyAsync(Cert(ec, null), ec, "ksef.certyfikat_rodzaj");
        await ZlyAsync(Cert(ec, odDni: -10, doDni: -1), ec, "ksef.certyfikat_wygasl");
        await ZlyAsync(Cert(ec, odDni: 1), ec, "ksef.certyfikat_jeszcze_niewazny");
        await ZlyAsync(Cert(ec), inny, "ksef.certyfikat_klucz_niezgodny");
        await ZlyAsync(Cert(p384), p384, "ksef.certyfikat_klucz_offline");
        await ZlyAsync(Cert(rsa1024), rsa1024, "ksef.certyfikat_klucz_offline");
        using var bezKlucza = Cert(rsa);
        await OdrzuconyAsync(new { certyfikat = Convert.ToBase64String(new X509Certificate2Collection(X509CertificateLoader.LoadCertificate(bezKlucza.RawData)).Export(X509ContentType.Pkcs12)!) }, "ksef.certyfikat_bez_klucza");
        await OdrzuconyAsync(new { certyfikat = "AAAA" }, "ksef.certyfikat_nieczytelny");
        foreach (var zle in new object[] { new { }, new { certyfikat = "%%%" }, new { certyfikat = "AAAA", klucz = "%" } })
        {
            using var r = await CertyfikatAsync(s, zle);
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest, zle.ToString());
        }

        (await s.Api.GetJsonAsync($"{Offline}/stan", s.Token)).GetProperty("data").GetProperty("certyfikat").ValueKind.ShouldBe(JsonValueKind.Null);

        // Certyfikat, który wygasł po dodaniu, nie podpisze kolejnej faktury.
        using var krotki = Cert(ec, doDni: 2);
        await BodyAsync(await CertyfikatAsync(s, Para(krotki, ec)));
        Fabryka.TimeProvider.Advance(TimeSpan.FromDays(3));
        var id = await FakturaAsync(s);
        await KodAsync(await WystawOfflineAsync(s, id), HttpStatusCode.UnprocessableEntity, "ksef.certyfikat_wygasl");
        (await s.Api.GetJsonAsync($"{Offline}/stan", s.Token)).GetProperty("data").GetProperty("certyfikat").GetProperty("wazny").GetBoolean().ShouldBeFalse();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, Certyfikat, null, s.Token), HttpStatusCode.NoContent);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, Certyfikat, null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.offline_brak_certyfikatu");
    }

    [Fact]
    public async Task Dluga_awaria_nie_wstrzymuje_doslania_a_zgubiona_odpowiedz_nie_dubluje()
    {
        var s = await FirmaOfflineAsync();
        await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token));
        var f = await BodyAsync(await WystawOfflineAsync(s, await FakturaAsync(s)));
        var wysylka = f.GetProperty("wysylkaId").GetGuid();
        var raz = true;
        try
        {
            Awaria(true);
            for (var i = 0; i < 8; i++)
            {
                await PrzebiegAsync(TimeSpan.FromHours(2));
            }

            Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Oczekuje");
            Przeslane(s).ShouldBe(0);
            Awaria(false);
            Fabryka.Siec.Po = r =>
            {
                if (raz && FakturaFirmy(r, s))
                {
                    raz = false;
                    throw new HttpRequestException("zerwane połączenie");
                }
            };
            await PrzebiegAsync(TimeSpan.FromHours(2));
            Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przesylana");
            Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Oczekuje");
            for (var i = 0; i < 4; i++)
            {
                await PrzebiegAsync(TimeSpan.FromMinutes(3));
            }
        }
        finally
        {
            (Fabryka.Siec.Przed, Fabryka.Siec.Po) = (null, null);
        }

        raz.ShouldBeFalse();
        Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Przyjeta");
        Przeslane(s).ShouldBe(1);
    }

    [Fact]
    public async Task Faktura_z_kolejki_staje_sie_offline_bez_nowego_pliku()
    {
        var s = await FirmaOfflineAsync();
        var id = await FakturaAsync(s);
        var wysylka = await ZlecAsync(s, id);
        var f = await BodyAsync(await WystawOfflineAsync(s, id));
        f.GetProperty("wysylkaId").GetGuid().ShouldBe(wysylka);
        await PrzebiegAsync();
        await PrzebiegAsync();
        Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Przyjeta");
        Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).SelectMany(x => x.Faktury).ShouldHaveSingleItem().Offline.ShouldBeTrue();

        // Faktura, która mogła już trafić do KSeF, nie przechodzi w tryb offline.
        var druga = await FakturaAsync(s);
        await ZlecAsync(s, druga);
        await PrzebiegAsync();
        await KodAsync(await WystawOfflineAsync(s, druga), HttpStatusCode.Conflict, "ksef.offline_w_drodze");
        await PrzebiegAsync();
        await KodAsync(await WystawOfflineAsync(s, druga), HttpStatusCode.Conflict, "ksef.juz_przyjeta");
    }

    [Fact]
    public async Task Tryb_awaryjny_od_komunikatu_do_terminu()
    {
        var s = await FirmaOfflineAsync();
        var poczatek = Dzis.AddDays(-1);
        var k = Id(await BodyAsync(await KomunikatAsync(s, "Awaria", poczatek)));
        Tekst((await s.Api.GetJsonAsync($"{Offline}/stan", s.Podglad)).GetProperty("data"), "zdarzenie").ShouldBe("Awaria");
        var id = await FakturaAsync(s);
        var propozycja = await s.Api.GetJsonAsync($"{Faktury}/{id}/ksef/offline", s.Token);
        propozycja.GetProperty("tryby").EnumerateArray().Select(t => (Tekst(t, "tryb"), t.GetProperty("termin").ValueKind)).ShouldBe([("Awaria", JsonValueKind.Null)]);
        await KodAsync(await WystawOfflineAsync(s, id), HttpStatusCode.UnprocessableEntity, "ksef.offline_tryb");
        var f = await BodyAsync(await WystawOfflineAsync(s, id, "Awaria"));
        (Tekst(f, "status"), Tekst(f, "termin")).ShouldBe(("Wystawiona", null));

        // Faktury powołują się na komunikat, więc nie da się go cofnąć — można tylko zapisać koniec.
        await KodAsync(await s.Api.PostAsync($"{Komunikaty}/{k}/uniewaznij", null, s.Token), HttpStatusCode.Conflict, "ksef.komunikat_uzyty");
        await KodAsync(await s.Api.PostAsync($"{Komunikaty}/{k}/zakoncz", new { @do = Dzis.AddDays(1) }, s.Token), HttpStatusCode.BadRequest, "ksef.komunikat_koniec");
        var koniec = Dzis;
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Komunikaty}/{k}/zakoncz", new { @do = koniec }, s.Token)), "do").ShouldBe(Iso(koniec));
        var termin = DateOnly.ParseExact(Tekst(await OfflineAsync(s, Id(f)), "termin")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        (termin.DayNumber - koniec.DayNumber).ShouldBeInRange(9, 15);

        // Awaria całkowita w terminie: program nie przesyła faktury; cofnięcie komunikatu przywraca dosłanie.
        var calkowita = Id(await BodyAsync(await KomunikatAsync(s, "AwariaCalkowita", koniec)));
        Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Zwolniona");
        await PrzebiegAsync(TimeSpan.FromMinutes(5));
        Przeslane(s).ShouldBe(0);
        await KodAsync(await s.Api.PostAsync($"{Wysylki}/{f.GetProperty("wysylkaId").GetGuid()}/ponow", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.offline_zwolniona");
        await KodAsync(await WystawOfflineAsync(s, await FakturaAsync(s), "Awaria"), HttpStatusCode.UnprocessableEntity, "ksef.offline_awaria_calkowita");
        await BodyAsync(await s.Api.PostAsync($"{Komunikaty}/{calkowita}/uniewaznij", null, s.Token));
        await PrzebiegAsync(TimeSpan.FromMinutes(5));
        await PrzebiegAsync();
        Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Przyjeta");
        (await s.Api.GetJsonAsync(Komunikaty, s.Podglad)).EnumerateArray().Count(x => x.GetProperty("uniewazniony").GetBoolean()).ShouldBe(1);
    }

    [Fact]
    public async Task Alarmy_przed_terminem_i_po_nim_kalendarz_i_przeterminowanie()
    {
        var s = await FirmaOfflineAsync();
        JsonElement f;
        try
        {
            Awaria(true);
            f = await BodyAsync(await WystawOfflineAsync(s, await FakturaAsync(s)));
            var termin = DateOnly.ParseExact(Tekst(f, "termin")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            async Task<int> AlarmyAsync(string tytul) =>
                (await s.Api.GetJsonAsync("/api/v1/powiadomienia", s.Token)).EnumerateArray().Count(p => Tekst(p, "tytul")!.Contains(tytul, StringComparison.Ordinal));

            async Task WDniuAsync(DateOnly dzien)
            {
                var cel = new DateTimeOffset(dzien.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
                if (Fabryka.TimeProvider.GetUtcNow() < cel)
                {
                    Fabryka.TimeProvider.SetUtcNow(cel);
                }

                await PilnujAsync();
                await PilnujAsync();
            }

            await PilnujAsync();
            (await AlarmyAsync("Zbliża się termin")).ShouldBe(0);
            Fabryka.TimeProvider.Advance(TimeSpan.FromHours(3));
            await WDniuAsync(termin.AddDays(-1));
            (await AlarmyAsync("Zbliża się termin")).ShouldBe(1);
            await WDniuAsync(termin);
            (await AlarmyAsync("Dziś mija termin")).ShouldBe(1);
            (await s.Api.GetJsonAsync($"/api/v1/kalendarz?dataOd={Iso(termin)}&dataDo={Iso(termin)}", s.Token)).ToString().ShouldContain("Przesłanie faktur offline do KSeF");
            Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Wystawiona");
            await WDniuAsync(termin.AddDays(1));
            (await AlarmyAsync("Minął termin")).ShouldBe(1);
            var dzien = DateOnly.ParseExact(Tekst(f, "termin")!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            (await s.Api.GetJsonAsync($"/api/v1/ksef/uzgodnienie?od={Iso(dzien.AddDays(-14))}&do={Iso(dzien)}", s.Token)).GetProperty("items").EnumerateArray()
                .Select(r => Tekst(r, "regula")).ShouldBe(["sprzedaz_offline_po_terminie"]);
            var po = await OfflineAsync(s, Id(f));
            (Tekst(po, "status"), po.GetProperty("poTerminie").GetBoolean()).ShouldBe(("Przeterminowana", true));
            (await s.Api.GetJsonAsync($"{Offline}?status=Przeterminowana", s.Podglad)).GetProperty("items").EnumerateArray().Select(Id).ShouldBe([Id(f)]);
        }
        finally
        {
            Awaria(false);
        }

        // Spóźnioną fakturę program i tak dosyła, a spóźnienie zostaje w historii.
        await PrzebiegAsync(TimeSpan.FromHours(2));
        await PrzebiegAsync();
        var przyjeta = await OfflineAsync(s, Id(f));
        (Tekst(przyjeta, "status"), przyjeta.GetProperty("poTerminie").GetBoolean()).ShouldBe(("Przyjeta", true));
    }

    [Fact]
    public async Task Korekta_techniczna_i_ponowne_doslanie()
    {
        var s = await FirmaOfflineAsync();
        var rachunek = Id(await BodyAsync(
            await s.Api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874", nazwaBanku = "Bank", waluta = "PLN", domyslny = true, rachunekVat = false }, s.Token),
            HttpStatusCode.Created));
        var f = await BodyAsync(await WystawOfflineAsync(s, await FakturaAsync(s)));
        var url = $"{Offline}/{Id(f)}";
        await KodAsync(await s.Api.PostAsync($"{url}/korekta-techniczna", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.offline_stan");

        async Task OdrzucAsync(int kod)
        {
            Fabryka.Serwer.KodFaktury = _ => kod;
            await PrzebiegAsync(TimeSpan.FromMinutes(1));
            Fabryka.Serwer.KodFaktury = null;
            await PrzebiegAsync();
            Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Odrzucona");
        }

        // Brak uprawnień: ten sam plik, bez korekty technicznej.
        await OdrzucAsync(410);
        await KodAsync(await s.Api.PostAsync($"{url}/korekta-techniczna", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.offline_stan");
        var ponowna = await BodyAsync(await s.Api.PostAsync($"{url}/doslij-ponownie", null, s.Token));
        (Tekst(ponowna, "status"), Tekst(ponowna, "adresFaktury"), Tekst(ponowna, "adresCertyfikatu")).ShouldBe(("Wystawiona", Tekst(f, "adresFaktury"), Tekst(f, "adresCertyfikatu")));

        // Błąd pliku: korekta wskazuje skrót pliku, który dostał nabywca.
        await OdrzucAsync(450);
        await KodAsync(await s.Api.PostAsync($"{url}/doslij-ponownie", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.offline_stan");
        await KodAsync(await s.Api.PostAsync($"{url}/korekta-techniczna", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.korekta_bez_zmian");
        (await s.Api.SendAsync(HttpMethod.Delete, $"/api/v1/firma/rachunki/{rachunek}", null, s.Token)).IsSuccessStatusCode.ShouldBeTrue();
        await KodAsync(await s.Api.PostAsync($"{url}/korekta-techniczna", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.korekta_inna_tresc");
        (await s.Api.PostAsync(
            "/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874", nazwaBanku = "Bank po zmianie nazwy", waluta = "PLN", domyslny = true, rachunekVat = false }, s.Token))
            .IsSuccessStatusCode.ShouldBeTrue();
        var korekta = await BodyAsync(await s.Api.PostAsync($"{url}/korekta-techniczna", null, s.Token));
        Tekst(korekta, "adresFaktury").ShouldNotBe(Tekst(f, "adresFaktury"));
        Tekst(korekta, "adresCertyfikatu").ShouldNotBe(Tekst(f, "adresCertyfikatu"));
        await PrzebiegAsync(TimeSpan.FromMinutes(1));
        await PrzebiegAsync();
        Tekst(await OfflineAsync(s, Id(f)), "status").ShouldBe("Przyjeta");
        var wKsef = Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).SelectMany(x => x.Faktury).ToList();
        wKsef.Count.ShouldBe(3);
        wKsef[2].SkrotKorygowanej.ShouldBe(wKsef[0].Skrot);
        wKsef.Count(x => x.NumerKsef is not null).ShouldBe(1);
    }

    [Fact]
    public async Task Produkcja_oznacza_dowod_w_vat_az_do_numeru()
    {
        var s = await FirmaOfflineAsync("Produkcja");
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, s.Token)).IsSuccessStatusCode.ShouldBeTrue();
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/okres-vat", new { odDnia = "2026-01-01", wartosc = "Miesieczny" }, s.Token)).IsSuccessStatusCode.ShouldBeTrue();
        var id = await FakturaAsync(s);
        await Fabryka.DrainOutboxAsync();
        async Task<JsonElement> ZapisAsync() => (await s.Api.GetJsonAsync("/api/v1/vat/zapisy?limit=50", s.Token)).GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        Tekst((await ZapisAsync()).GetProperty("oznaczenia"), "dowod").ShouldBeNull();
        await BodyAsync(await WystawOfflineAsync(s, id));
        await Fabryka.DrainOutboxAsync();
        Tekst((await ZapisAsync()).GetProperty("oznaczenia"), "dowod").ShouldBe("DI");

        // Zwykły wydruk faktury ma już oba kody.
        (await PdfAsync(s, $"{Faktury}/{id}/pdf")).ShouldContain("CERTYFIKAT");
        await PrzebiegAsync();
        await PrzebiegAsync();
        await Fabryka.DrainOutboxAsync();
        Tekst(await ZapisAsync(), "numerKsef")!.ShouldStartWith(s.Nip);
    }

    [Fact]
    public async Task Authz_obca_firma_klucz_api_walidacja_i_potwierdzenie_tozsamosci()
    {
        var s = await FirmaOfflineAsync();
        var id = await FakturaAsync(s);
        var f = Id(await BodyAsync(await WystawOfflineAsync(s, id)));
        var k = Id(await BodyAsync(await KomunikatAsync(s, "Niedostepnosc", Dzis)));
        (HttpMethod Metoda, string Url, object? Tresc)[] zapisy =
        [
            (HttpMethod.Post, $"{Faktury}/{id}/ksef/wystaw-offline", new { tryb = "Offline24", uzasadnienie = "x" }), (HttpMethod.Post, $"{Offline}/{f}/korekta-techniczna", null),
            (HttpMethod.Post, $"{Offline}/{f}/doslij-ponownie", null), (HttpMethod.Put, Certyfikat, new { certyfikat = "AAAA" }), (HttpMethod.Delete, Certyfikat, null),
            (HttpMethod.Post, Komunikaty, new { rodzaj = "Awaria", od = Dzis, podstawa = "x" }), (HttpMethod.Post, $"{Komunikaty}/{k}/zakoncz", new { @do = Dzis }),
            (HttpMethod.Post, $"{Komunikaty}/{k}/uniewaznij", null),
        ];
        string[] odczyty = [Offline, $"{Offline}/{f}", $"{Offline}/stan", $"{Offline}/metadane", $"{Offline}/metadane-listy", Komunikaty, $"{Komunikaty}/{k}", $"{Faktury}/{id}/ksef/offline"];
        using var utworz = await s.Api.PostAsync("/api/v1/klucze-api", new { nazwa = "Agent", uprawnienia = OdczytKsef, dniWaznosci = 30 }, s.Token);
        var klucz = Tekst(await BodyAsync(utworz, HttpStatusCode.Created), "sekret")!;
        async Task<HttpStatusCode> KluczemAsync(HttpMethod metoda, string url)
        {
            using var r = new HttpRequestMessage(metoda, new Uri(url, UriKind.Relative)) { Content = metoda == HttpMethod.Get ? null : new StringContent("{}", Encoding.UTF8, "application/json") };
            r.Headers.Authorization = new AuthenticationHeaderValue("ApiKey", klucz);
            using var odp = await s.Api.Client.SendAsync(r, Ct);
            return odp.StatusCode;
        }

        foreach (var (metoda, url, tresc) in zapisy)
        {
            (await s.Api.StatusOfAsync(metoda, url, string.Empty, tresc)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Podglad, tresc)).ShouldBe(HttpStatusCode.Forbidden, url);
            (await KluczemAsync(metoda, url)).ShouldBe(HttpStatusCode.Forbidden, url);
        }

        foreach (var url in odczyty)
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Podglad)).ShouldBe(HttpStatusCode.OK, url);
        }

        foreach (var url in new[] { $"{Offline}/stan", Komunikaty, $"{Komunikaty}/{k}", $"{Faktury}/{id}/ksef/offline" })
        {
            (await KluczemAsync(HttpMethod.Get, url)).ShouldBe(HttpStatusCode.Forbidden, url);
        }

        (await KluczemAsync(HttpMethod.Get, Offline)).ShouldBe(HttpStatusCode.OK);

        // Obca firma nie widzi niczego i niczego nie zmieni.
        foreach (var url in new[] { $"{Offline}/{f}", $"{Komunikaty}/{k}", $"{Faktury}/{id}/ksef/offline" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Obcy)).ShouldBe(HttpStatusCode.NotFound, url);
        }

        (await s.Api.GetJsonAsync(Offline, s.Obcy)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await s.Api.GetJsonAsync(Komunikaty, s.Obcy)).GetArrayLength().ShouldBe(0);
        foreach (var (metoda, url, tresc) in zapisy.Where(z => z.Url.Contains(id.ToString(), StringComparison.Ordinal) || z.Url.Contains(f.ToString(), StringComparison.Ordinal) || z.Url.Contains(k.ToString(), StringComparison.Ordinal)))
        {
            (await s.Api.StatusOfAsync(metoda, url, s.Obcy, tresc)).ShouldBe(HttpStatusCode.NotFound, url);
        }

        foreach (var (url, tresc) in new (string, object)[]
        {
            ($"{Faktury}/{id}/ksef/wystaw-offline", new { tryb = "Inny", uzasadnienie = "x" }), ($"{Faktury}/{id}/ksef/wystaw-offline", new { tryb = "Offline24", uzasadnienie = " " }),
            ($"{Faktury}/{id}/ksef/wystaw-offline", new { tryb = "Offline24", uzasadnienie = new string('x', 501) }), (Komunikaty, new { rodzaj = "Inny", od = Dzis, podstawa = "x" }),
            (Komunikaty, new { rodzaj = "Awaria", podstawa = "x" }), (Komunikaty, new { rodzaj = "Awaria", od = Dzis }), (Komunikaty, new { rodzaj = "Awaria", od = Dzis.AddDays(2), podstawa = "x" }),
            ($"{Komunikaty}/{k}/zakoncz", new { }),
        })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Token, tresc)).ShouldBe(HttpStatusCode.BadRequest, tresc.ToString());
        }

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Offline}?status=xyz", s.Token)).ShouldBe(HttpStatusCode.BadRequest);
        await KodAsync(await WystawOfflineAsync(s, await SzkicAsync(s)), HttpStatusCode.UnprocessableEntity, "ksef.szkic");

        // Ustawienia wymagają świeżego potwierdzenia tożsamości; wystawienie faktury — nie.
        Fabryka.TimeProvider.Advance(TimeSpan.FromDays(26));
        foreach (var (metoda, url, tresc) in zapisy.Skip(3))
        {
            await KodAsync(await s.Api.SendAsync(metoda, url, tresc, s.Token), HttpStatusCode.Forbidden, "auth.step_up_wymagany");
        }
    }

    private async Task<Guid> SzkicAsync(Firma s) => Id(await BodyAsync(await s.Api.PostAsync(Faktury, new
    {
        dataWystawienia = Iso(Dzis), dataSprzedazy = Iso(Dzis), kontrahentId = s.Kontrahent,
        pozycje = new object[] { new { nazwa = "Usługa", jednostka = "szt", ilosc = "1", cenaJednostkowa = "10", stawkaVat = "23" } },
    }, s.Token), HttpStatusCode.Created));

    [Fact]
    public async Task Baza_chroni_historie_kopia_jest_bez_klucza_a_rotacja_go_przeszyfrowuje()
    {
        var s = await FirmaOfflineAsync();
        await BodyAsync(await KomunikatAsync(s, "Niedostepnosc", Dzis.AddDays(-3), Dzis));
        var id = await FakturaAsync(s);
        var f = await BodyAsync(await WystawOfflineAsync(s, id, "Niedostepnosc"));
        await using (var db = await BazaAsync(s))
        {
            foreach (var sql in new[]
            {
                "DELETE FROM ksef_offline WHERE tenant_id = $1", "DELETE FROM ksef_komunikaty WHERE tenant_id = $1", "UPDATE ksef_offline SET tryb = 'Offline24', komunikat_id = NULL WHERE tenant_id = $1",
                "UPDATE ksef_offline SET adres_certyfikatu = 'https://x' WHERE tenant_id = $1", "UPDATE ksef_offline SET skrot_pierwotny = repeat('x', 44) WHERE tenant_id = $1",
                "UPDATE ksef_komunikaty SET od_dnia = od_dnia - 1 WHERE tenant_id = $1", "UPDATE ksef_wysylki SET zadeklarowana_offline = false WHERE tenant_id = $1",
                "UPDATE ksef_wysylki SET skrot_korygowanej = repeat('x', 44) WHERE tenant_id = $1",
            })
            {
                await using var cmd = new NpgsqlCommand(sql, db) { Parameters = { new() { Value = s.TenantId } } };
                (await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(Ct))).SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
            }
        }

        async Task<string> SzyfrogramAsync()
        {
            await using var db = await BazaAsync(s);
            await using var cmd = new NpgsqlCommand("SELECT poswiadczenie_zaszyfrowane FROM ksef_certyfikaty_offline", db);
            return (string)(await cmd.ExecuteScalarAsync(Ct))!;
        }

        var stary = await SzyfrogramAsync();
        using (var scope = Fabryka.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDekRotation>().RotateAsync(new TenantId(s.TenantId), Ct);
            await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunAsync(new TenantId(s.TenantId), 50, Ct);
        }

        (await SzyfrogramAsync()).ShouldNotBe(stary);
        await BodyAsync(await WystawOfflineAsync(s, await FakturaAsync(s)));

        const string haslo = "bardzo-dlugie-haslo-testowe-1";
        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo }, s.Token), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Token, "Docelowa");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(haslo), "haslo" }, { new ByteArrayContent(await PlikAsync(s, $"/api/v1/kopie-zapasowe/{backup}/plik")), "plik", "kopia.mkbk" },
        };
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var odtworzone = (await s.Api.GetJsonAsync(Offline, docelowy)).GetProperty("items").EnumerateArray().ToList();
        odtworzone.Count.ShouldBe(2);
        odtworzone.Select(x => Tekst(x, "adresCertyfikatu")).ShouldContain(Tekst(f, "adresCertyfikatu"));
        (await s.Api.GetJsonAsync(Komunikaty, docelowy)).GetArrayLength().ShouldBe(1);
        (await s.Api.GetJsonAsync($"{Offline}/stan", docelowy)).GetProperty("data").GetProperty("certyfikat").ValueKind.ShouldBe(JsonValueKind.Null);
        await PrzebiegAsync();
        await PrzebiegAsync();
    }

    [Fact]
    public async Task Rownoczesne_wystawienia_daja_jedna_fakture_offline()
    {
        var s = await FirmaOfflineAsync();
        var id = await FakturaAsync(s);
        var wyniki = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Api.StatusOfAsync(
            HttpMethod.Post, $"{Faktury}/{id}/ksef/wystaw-offline", s.Token, new { tryb = "Offline24", uzasadnienie = "Brak internetu" })));
        wyniki.Count(w => w == HttpStatusCode.OK).ShouldBe(1);
        wyniki.Count(w => w == HttpStatusCode.Conflict).ShouldBe(4);
        await PrzebiegAsync();
        await PrzebiegAsync();
        Przeslane(s).ShouldBe(1);
    }
}

/// <summary>Domyślna konfiguracja: zapora wysyłki obejmuje też tryb offline.</summary>
public sealed class KsefOfflineWylaczonyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Zapora_wysylki_blokuje_wystawienie_offline()
    {
        var api = new AuthApi(factory);
        var (_, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        (await api.GetJsonAsync("/api/v1/ksef/offline/stan", token)).GetProperty("data").GetProperty("wlaczona").GetBoolean().ShouldBeFalse();
        var kontrahent = await api.PostAsync("/api/v1/kontrahenci", new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Klient", kraj = "PL", dostawca = false, odbiorca = true, adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" } }, token);
        var kontrahentId = JsonDocument.Parse(await kontrahent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
        var dzis = DateOnly.FromDateTime(factory.TimeProvider.GetUtcNow().UtcDateTime);
        using var faktura = await api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = dzis, dataSprzedazy = dzis, kontrahentId,
            pozycje = new object[] { new { nazwa = "Usługa", jednostka = "szt", ilosc = "1", cenaJednostkowa = "10", stawkaVat = "23" } },
        }, token);
        faktura.StatusCode.ShouldBe(HttpStatusCode.Created, await faktura.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = JsonDocument.Parse(await faktura.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
        using var r = await api.PostAsync($"/api/v1/faktury/{id}/ksef/wystaw-offline", new { tryb = "Offline24", uzasadnienie = "x" }, token);
        r.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("ksef.wysylka_wylaczona");
        await factory.Services.CreateScope().ServiceProvider.GetRequiredService<OfflineJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
    }
}
