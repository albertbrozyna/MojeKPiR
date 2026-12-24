using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Application.Abstractions.Xml;
using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Infrastructure.Ksef;

public sealed record FakturaAtrapy(string Referencja, string Skrot, string Nip, string Numer, string Klucz)
{
    public int Kod { get; set; } = 200;

    public string? NumerKsef { get; set; }

    public DateTimeOffset? Nadano { get; set; }

    public string? PierwotnaSesja { get; set; }

    public string? PierwotnyNumer { get; set; }

    public bool Offline { get; set; }

    /// <summary>Skrót pliku zastąpionego korektą techniczną.</summary>
    public string? SkrotKorygowanej { get; set; }
}

public sealed class SesjaAtrapy(string nip, byte[] klucz, byte[] iv)
{
    public string Nip { get; } = nip;

    public byte[] Klucz { get; } = klucz;

    public byte[] Iv { get; } = iv;

    public bool Zamknieta { get; set; }

    public List<FakturaAtrapy> Faktury { get; } = [];
}

/// <summary>
/// Symulator serwera KSeF w pamięci programu: prawdziwe szyfrowanie, skróty, sesje i wykrywanie duplikatów, żadnego ruchu w sieci. Służy testom i demonstracji
/// (<c>Ksef:Atrapa</c>). Stan ginie z procesem.
/// </summary>
public sealed partial class SerwerAtrapyKsef : IDisposable
{
    private static readonly string[] Uzycia = ["KsefTokenEncryption", "SymmetricKeyEncryption"];

    private readonly Lock _blokada = new();
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly TimeProvider _time;
    private readonly byte[] _certyfikat;
    private readonly Dictionary<string, string> _wyzwania = [];
    private readonly Dictionary<string, string> _logowania = [];
    private readonly Dictionary<string, string> _tokeny = [];
    private int _licznik;

    public SerwerAtrapyKsef(TimeProvider time)
    {
        _time = time;
        var teraz = time.GetUtcNow();
        using var cert = new CertificateRequest("CN=Atrapa KSeF", _rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(teraz.AddYears(-1), teraz.AddYears(5));
        _certyfikat = cert.RawData;
    }

    public Dictionary<string, SesjaAtrapy> Sesje { get; } = [];

    /// <summary>Żądania w kolejności: metoda i ścieżka.</summary>
    public List<string> Zadania { get; } = [];

    /// <summary>Kod przetwarzania faktury o danym numerze (<c>null</c> — zwykły przebieg).</summary>
    public Func<string, int?>? KodFaktury { get; set; }

    /// <summary>Token KSeF, który atrapa uznaje; <c>null</c> — każdy.</summary>
    public string? OczekiwanyToken { get; set; }

    public int LiczbaPrzyjetych
    {
        get
        {
            lock (_blokada)
            {
                return Sesje.Values.Sum(s => s.Faktury.Count(f => f.NumerKsef is not null));
            }
        }
    }

    public HttpResponseMessage Obsluz(HttpMethod metoda, string sciezka, byte[] tresc, string? bearer, string zapytanie = "")
    {
        lock (_blokada)
        {
            Zadania.Add($"{metoda} {sciezka}");
            var s = sciezka.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return s switch
            {
                ["security", "public-key-certificates"] => Json(Uzycia.Select(u => new
                {
                    certificate = Convert.ToBase64String(_certyfikat), certificateId = "ATRAPA", publicKeyId = "ATRAPA-KLUCZ", validFrom = _time.GetUtcNow().AddDays(-1), validTo = _time.GetUtcNow().AddYears(1),
                    usage = new[] { u },
                }).ToList()),
                ["auth", "challenge"] => Wyzwanie(),
                ["auth", "ksef-token"] => LogowanieTokenem(JsonNode.Parse(tresc)!),
                ["auth", "xades-signature"] => LogowaniePodpisem(tresc),
                ["auth", "rev2", _] => bearer is not null && _logowania.ContainsKey(bearer) ? Status(200, "Uwierzytelnianie zakończone sukcesem") : Pusta(HttpStatusCode.Unauthorized),
                ["auth", "token", "redeem"] => bearer is not null && _logowania.Remove(bearer, out var nip) ? Tokeny(nip) : Pusta(HttpStatusCode.Unauthorized),
                _ => bearer is not null && _tokeny.TryGetValue(bearer, out var kontekst) ? ZTokenem(s, kontekst, tresc, zapytanie) : Pusta(HttpStatusCode.Unauthorized),
            };
        }
    }

    public void Dispose() => _rsa.Dispose();

    private HttpResponseMessage ZTokenem(string[] s, string kontekst, byte[] tresc, string zapytanie) => s switch
    {
        ["auth", "token", "refresh"] => Json(new { accessToken = Token("dostep", kontekst, _time.GetUtcNow().AddMinutes(15)) }),
        ["sessions", "online"] => Otworz(kontekst, JsonNode.Parse(tresc)!),
        ["sessions", "online", var r, "invoices"] => Przyjmij(r, kontekst, JsonNode.Parse(tresc)!),
        ["sessions", "online", var r, "close"] => Zamknij(r, kontekst),
        ["sessions", var r] when Sesja(r, kontekst) is { } x => x.Zamknieta ? Status(200, "Sesja interaktywna przetworzona pomyślnie") : Status(100, "Sesja interaktywna otwarta"),
        ["sessions", var r, "invoices"] when Sesja(r, kontekst) is { } x => Json(new { invoices = x.Faktury.Select(Opis).ToList() }),
        ["sessions", var r, "invoices", var f] when Faktura(r, kontekst, f) is { } x => Json(Opis(x)),
        ["sessions", var r, "invoices", var f, "upo"] when Faktura(r, kontekst, f) is { NumerKsef: not null } x => Upo(x),
        ["invoices", "query", "metadata"] => ListaZakupow(kontekst, JsonNode.Parse(tresc)!, zapytanie),
        ["invoices", "ksef", var numer] => PlikZakupu(kontekst, Uri.UnescapeDataString(numer)),
        _ => Blad(21173, "Brak sesji o wskazanym numerze referencyjnym."),
    };

    private static HttpResponseMessage Json(object tresc, HttpStatusCode stan = HttpStatusCode.OK) => new(stan) { Content = JsonContent.Create(tresc, tresc.GetType()) };

    private static HttpResponseMessage Pusta(HttpStatusCode stan) => new(stan) { Content = new ByteArrayContent([]) };

    private static HttpResponseMessage Status(int kod, string opis) => Json(new { status = new { code = kod, description = opis } });

    private static HttpResponseMessage Blad(int kod, string opis) =>
        Json(new { title = "Bad Request", status = 400, errors = new[] { new { code = kod, description = opis, details = Array.Empty<string>() } } }, HttpStatusCode.BadRequest);

    private string Referencja(string rodzaj) => string.Create(CultureInfo.InvariantCulture, $"{_time.GetUtcNow():yyyyMMdd}-{rodzaj}-{++_licznik:X10}-ATRAPA0000-00");

    private object Token(string rodzaj, string nip, DateTimeOffset do_)
    {
        var token = $"{rodzaj}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
        (rodzaj == "logowanie" ? _logowania : _tokeny)[token] = nip;
        return new { token, validUntil = do_ };
    }

    private HttpResponseMessage Tokeny(string nip) =>
        Json(new { accessToken = Token("dostep", nip, _time.GetUtcNow().AddMinutes(15)), refreshToken = Token("odswiezanie", nip, _time.GetUtcNow().AddDays(7)) });

    private HttpResponseMessage Wyzwanie()
    {
        var kod = Referencja("CR");
        var teraz = _time.GetUtcNow();
        _wyzwania[kod] = teraz.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        return Json(new { challenge = kod, timestamp = teraz, timestampMs = teraz.ToUnixTimeMilliseconds() });
    }

    private HttpResponseMessage Zalogowany(string nip) =>
        Json(new { referenceNumber = Referencja("AU"), authenticationToken = Token("logowanie", nip, _time.GetUtcNow().AddMinutes(5)) }, HttpStatusCode.Accepted);

    private HttpResponseMessage LogowanieTokenem(JsonNode z)
    {
        var jawny = Encoding.UTF8.GetString(_rsa.Decrypt(Convert.FromBase64String(z["encryptedToken"]!.GetValue<string>()), RSAEncryptionPadding.OaepSHA256));
        var podzial = jawny.LastIndexOf('|');
        return !_wyzwania.Remove(z["challenge"]!.GetValue<string>(), out var czas) || jawny[(podzial + 1)..] != czas
            ? Blad(21111, "Nieprawidłowe wyzwanie autoryzacyjne.")
            : OczekiwanyToken is { } t && jawny[..podzial] != t
                ? Blad(21112, "Nieprawidłowy token.")
                : Zalogowany(z["contextIdentifier"]!["value"]!.GetValue<string>());
    }

    /// <summary>Sprawdza wyzwanie i podpis <c>SignedInfo</c>; pełną zgodność XAdES sprawdzają testy.</summary>
    private HttpResponseMessage LogowaniePodpisem(byte[] tresc)
    {
        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using (var strumien = new MemoryStream(tresc, writable: false))
        {
            doc.Load(strumien);
        }

        XmlElement E(string nazwa, string ns) => (XmlElement)doc.GetElementsByTagName(nazwa, ns)[0]!;
        using var cert = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(E("X509Certificate", PodpisXades.NsDs).InnerText));
        var dane = PodpisXades.Kanoniczny(E("SignedInfo", PodpisXades.NsDs));
        var podpis = Convert.FromBase64String(E("SignatureValue", PodpisXades.NsDs).InnerText);
        using var rsa = cert.GetRSAPublicKey();
        using var ec = cert.GetECDsaPublicKey();
        var poprawny = rsa?.VerifyData(dane, podpis, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            ?? ec!.VerifyData(dane, podpis, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return poprawny && _wyzwania.Remove(E("Challenge", PodpisXades.NsAuth).InnerText) ? Zalogowany(E("Nip", PodpisXades.NsAuth).InnerText) : Blad(9105, "Nieprawidłowy podpis.");
    }

    private SesjaAtrapy? Sesja(string referencja, string nip) => Sesje.TryGetValue(referencja, out var s) && s.Nip == nip ? s : null;

    private FakturaAtrapy? Faktura(string sesja, string nip, string referencja) => Sesja(sesja, nip)?.Faktury.FirstOrDefault(f => f.Referencja == referencja);

    private HttpResponseMessage Otworz(string nip, JsonNode z)
    {
        var e = z["encryption"]!;
        var referencja = Referencja("SO");
        Sesje[referencja] = new SesjaAtrapy(
            nip, _rsa.Decrypt(Convert.FromBase64String(e["encryptedSymmetricKey"]!.GetValue<string>()), RSAEncryptionPadding.OaepSHA256),
            Convert.FromBase64String(e["initializationVector"]!.GetValue<string>()));
        return Json(new { referenceNumber = referencja, validUntil = _time.GetUtcNow().AddHours(12) }, HttpStatusCode.Created);
    }

    private HttpResponseMessage Zamknij(string referencja, string nip)
    {
        if (Sesja(referencja, nip) is not { } s)
        {
            return Blad(21173, "Brak sesji o wskazanym numerze referencyjnym.");
        }

        s.Zamknieta = true;
        return Pusta(HttpStatusCode.NoContent);
    }

    private HttpResponseMessage Przyjmij(string referencja, string nip, JsonNode z)
    {
        if (Sesja(referencja, nip) is not { Zamknieta: false } s)
        {
            return Blad(21180, "Status sesji uniemożliwia wykonanie operacji.");
        }

        var szyfrogram = Convert.FromBase64String(z["encryptedInvoiceContent"]!.GetValue<string>());
        using var aes = Aes.Create();
        aes.Key = s.Klucz;
        var plik = aes.DecryptCbc(szyfrogram, s.Iv, PaddingMode.PKCS7);
        var skrot = Convert.ToBase64String(SHA256.HashData(plik));
        if (skrot != z["invoiceHash"]!.GetValue<string>() || plik.Length != z["invoiceSize"]!.GetValue<int>()
            || Convert.ToBase64String(SHA256.HashData(szyfrogram)) != z["encryptedInvoiceHash"]!.GetValue<string>())
        {
            return Blad(21403, "Nieprawidłowy skrót pliku.");
        }

        var offline = z["offlineMode"]?.GetValue<bool>() ?? false;
        var korygowana = z["hashOfCorrectedInvoice"]?.GetValue<string>();
        if (korygowana is not null)
        {
            var wszystkie = Sesje.Values.SelectMany(x => x.Faktury).ToList();
            if (!offline || wszystkie.Find(x => x.Skrot == korygowana) is not { NumerKsef: null })
            {
                return Blad(21167, "Status faktury nie pozwala na korektę techniczną.");
            }

            if (wszystkie.Exists(x => x.SkrotKorygowanej == korygowana && x.NumerKsef is not null))
            {
                return Blad(21166, "Korekta techniczna niedostępna.");
            }
        }

        using var strumien = new MemoryStream(plik, writable: false);
        var xml = BezpiecznyXml.Wczytaj(strumien, 5_000_000);
        string Pole(string nazwa) => xml.Descendants().First(x => x.Name.LocalName == nazwa).Value;
        var numer = Pole("P_2");
        var f = new FakturaAtrapy(Referencja("EE"), skrot, Pole("NIP"), numer, $"{Pole("NIP")}|{Pole("RodzajFaktury")}|{numer}")
        {
            // Jak KSeF: data wystawienia wcześniejsza niż dzień przesłania oznacza offline także bez deklaracji.
            Offline = offline || DateOnly.ParseExact(Pole("P_1"), "yyyy-MM-dd", CultureInfo.InvariantCulture) < DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime),
            SkrotKorygowanej = korygowana,
        };
        var pierwotna = Sesje.SelectMany(x => x.Value.Faktury.Select(y => (Sesja: x.Key, Faktura: y))).FirstOrDefault(x => x.Faktura.NumerKsef is not null && x.Faktura.Klucz == f.Klucz);
        if (KodFaktury?.Invoke(numer) is { } kod)
        {
            f.Kod = kod;
        }
        else if (pierwotna.Faktura is { } p)
        {
            (f.Kod, f.PierwotnaSesja, f.PierwotnyNumer) = (440, pierwotna.Sesja, p.NumerKsef);
        }

        if (f.Kod == 200)
        {
            var teraz = _time.GetUtcNow();
            var dane = string.Create(CultureInfo.InvariantCulture, $"{f.Nip}-{teraz:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}");
            (f.NumerKsef, f.Nadano) = ($"{dane}-{NumerKsef.Suma(dane)}", teraz);
            DodajZakup(plik, teraz, f.NumerKsef);
        }

        s.Faktury.Add(f);
        return Json(new { referenceNumber = f.Referencja }, HttpStatusCode.Accepted);
    }

    private static string Tryb(FakturaAtrapy f) => f.Offline ? "Offline" : "Online";

    private static object Opis(FakturaAtrapy f) => new
    {
        ordinalNumber = 1, invoiceNumber = f.Numer, ksefNumber = f.NumerKsef, referenceNumber = f.Referencja, invoiceHash = f.Skrot, acquisitionDate = f.Nadano, invoicingMode = Tryb(f),
        status = new
        {
            code = f.Kod,
            description = f.Kod switch { 200 => "Sukces", 100 or 150 => "Trwa przetwarzanie", 440 => "Duplikat faktury", 450 => "Błąd weryfikacji semantyki dokumentu faktury", _ => "Błąd" },
            details = Array.Empty<string>(),
            extensions = f.Kod == 440 ? new Dictionary<string, string?> { ["originalSessionReferenceNumber"] = f.PierwotnaSesja, ["originalKsefNumber"] = f.PierwotnyNumer } : null,
        },
    };

    private static HttpResponseMessage Upo(FakturaAtrapy f)
    {
        XNamespace ns = "http://upo.schematy.mf.gov.pl/KSeF/v4-3";
        var xml = new XElement(ns + "Potwierdzenie", new XElement(ns + "Dokument",
            new XElement(ns + "NipSprzedawcy", f.Nip), new XElement(ns + "NumerKSeFDokumentu", f.NumerKsef), new XElement(ns + "NumerFaktury", f.Numer),
            new XElement(ns + "DataNadaniaNumeruKSeF", f.Nadano), new XElement(ns + "SkrotDokumentu", f.Skrot), new XElement(ns + "TrybWysylki", Tryb(f))));
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml.ToString(), Encoding.UTF8, "application/xml") };
    }
}

/// <summary>Podstawia <see cref="SerwerAtrapyKsef"/> w miejsce sieci.</summary>
public sealed class AtrapaKsefHandler(SerwerAtrapyKsef serwer) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var tresc = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var sciezka = request.RequestUri!.AbsolutePath;
        var api = sciezka.IndexOf("/v2/", StringComparison.Ordinal);
        try
        {
            return serwer.Obsluz(request.Method, api < 0 ? sciezka : sciezka[(api + 4)..], tresc, request.Headers.Authorization?.Parameter, request.RequestUri.Query);
        }
        catch (Exception ex) when (ex is JsonException or CryptographicException or XmlException or FormatException)
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new ByteArrayContent([]) };
        }
    }
}
